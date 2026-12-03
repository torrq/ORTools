using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

using Newtonsoft.Json;

namespace ORTools.Worker
{
    public class AutopotSP : IAction
    {
        public class SPSlot
        {
            public int Id { get; set; }
            public Keys Key { get; set; } = Keys.None;
            public int SPPercent { get; set; } = 0;
            public bool Enabled { get; set; } = false;
        }

        public static string ACTION_NAME_AUTOPOT_SP = "AutopotSP";
        private static readonly int MIN_CYCLE_DELAY = 1; // Minimum 1ms between cycles

        public List<SPSlot> SPSlots { get; set; } = new List<SPSlot>();

        private int _delay = AppConfig.AutoPotDefaultDelay;
        public int Delay
        {
            get => _delay < 0 ? AppConfig.AutoPotDefaultDelay : _delay;
            set => _delay = value;
        }

        public string ActionName { get; set; }
        private ThreadRunner thread;

        // Track last used slot globally for proper cycling across all available slots
        private int _lastUsedSlotIndex = -1;

        // Map cache — avoids a full RPM read every 1ms idle cycle
        private string _cachedMap = string.Empty;
        public AutopotSP() { }

        public AutopotSP(string actionName)
        {
            this.ActionName = actionName;
            InitializeSlots();
        }

        private void InitializeSlots()
        {
            if (this.SPSlots == null)
            {
                this.SPSlots = new List<SPSlot>();
            }
            while (this.SPSlots.Count < AppConfig.AutoPotRows)
            {
                this.SPSlots.Add(new SPSlot { Id = this.SPSlots.Count + 1 });
            }
        }

        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            InitializeSlots();
        }

        public void Start()
        {
            Client roClient = ClientSingleton.GetClient();
            if (roClient != null)
            {
                if (this.thread != null)
                {
                    ThreadRunner.Stop(this.thread);
                    this.thread.Terminate();
                    this.thread = null;
                }
                this.thread = new ThreadRunner(_ => AutopotSPThread(roClient), "AutopotSP") { IterationDelay = 1 };
                ThreadRunner.Start(this.thread);
            }
        }

        private int AutopotSPThread(Client roClient)
        {
            if (!roClient.IsProcessRunning())
            {
                DebugLogger.Debug(
                    "AutopotSP: Client process is null or has exited, stopping thread."
                );
                WorkerNotifier.RequestTurnOff("AutopotSP");
                return -1;
            }

            bool potUsed = false;

            try
            {
                string currentMap = roClient.ReadCurrentMapCached();
                bool isInCity =
                    ProfileSingleton.GetCurrent().UserPreferences.StopBuffsCity
                    && Server.GetCityList().Contains(currentMap);

                if (!isInCity)
                {
                    potUsed = ProcessSPHealing(roClient, roClient.MainWindowHandle);
                }
            }
            catch (Exception ex)
            {
                // Log exception if needed, but don't crash the thread
                System.Diagnostics.Debug.WriteLine($"Autopot SP error: {ex.Message}");
            }

            // Use minimal delay for fast response, user-configured delay if pot was used
            int sleepTime = potUsed ? this.Delay : MIN_CYCLE_DELAY;
            Thread.Sleep(sleepTime);

            return 0;
        }

        private bool ProcessSPHealing(Client roClient, IntPtr handle)
        {
            // Check the global pot cooldown before attempting to use a pot
            if (!PotionManager.CanUsePot())
                return false;

            if (roClient.IsTextInputActive() || roClient.IsDead())
                return false;

            // Read HP/SP in one bulk call so every slot comparison below costs zero extra RPM calls
            Client.HpSpSnapshot hpSp = roClient.ReadHpSp();

            // Find all enabled slots that meet the SP threshold, grouped by SP percentage
            var slotsBySPPercent = new Dictionary<int, List<int>>();
            for (int i = 0; i < SPSlots.Count; i++)
            {
                var slot = SPSlots[i];
                if (slot.Enabled && slot.SPPercent > 0 && hpSp.IsSpBelow(slot.SPPercent))
                {
                    if (!slotsBySPPercent.ContainsKey(slot.SPPercent))
                        slotsBySPPercent[slot.SPPercent] = new List<int>();

                    slotsBySPPercent[slot.SPPercent].Add(i);
                }
            }

            if (slotsBySPPercent.Count == 0)
                return false;

            var priorityMode = ConfigGlobal.GetConfig().AutopotPriorityMode;
            List<int> allAvailableSlots;

            if (priorityMode == ORTools.Shared.Protocol.AutopotPriorityMode.LowestThresholdFirst)
            {
                // Emergency priority: only consider slots at the lowest triggered SP% threshold
                int lowestSPPercent = slotsBySPPercent.Keys.Min();
                allAvailableSlots = new List<int>(slotsBySPPercent[lowestSPPercent]);
                allAvailableSlots.Sort();
            }
            else
            {
                // Classic slot order across all triggered thresholds
                allAvailableSlots = new List<int>();
                foreach (var list in slotsBySPPercent.Values)
                {
                    allAvailableSlots.AddRange(list);
                }
                allAvailableSlots.Sort();
            }

            // Use the next slot in the cycling order across all available slots
            int nextSlotIndex = GetNextSlotIndex(allAvailableSlots);
            if (nextSlotIndex != -1 && UsePot(SPSlots[nextSlotIndex].Key, handle))
            {
                _lastUsedSlotIndex = nextSlotIndex;
                SessionStats.RecordSpPot(SPSlots[nextSlotIndex].Key);
                PotionManager.RecordPotUsage();
                return true;
            }

            return false; // No pot was used
        }

        /// <summary>
        /// Gets the next slot index to use based on global cycling logic.
        /// </summary>
        private int GetNextSlotIndex(List<int> availableSlots)
        {
            // If no previous slot was used or it's not in the current available slots, start with the first available
            if (_lastUsedSlotIndex == -1 || !availableSlots.Contains(_lastUsedSlotIndex))
            {
                return availableSlots[0];
            }

            // Find the current slot in the available list and get the next one
            int currentPosition = availableSlots.IndexOf(_lastUsedSlotIndex);
            int nextPosition = (currentPosition + 1) % availableSlots.Count;

            return availableSlots[nextPosition];
        }

        private bool UsePot(Keys key, IntPtr handle)
        {
            try
            {
                return ClientInput.SendKeyFast(handle, key, blockOnAlt: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to use pot key {key}: {ex.Message}");
                return false;
            }
        }

        public void Stop()
        {
            if (this.thread != null)
            {
                ThreadRunner.Stop(this.thread);
                this.thread.Terminate();
                this.thread = null;
            }
        }

        public string GetConfiguration()
        {
            return JsonConvert.SerializeObject(this);
        }

        public string GetActionName() => ActionName ?? ACTION_NAME_AUTOPOT_SP;
    }
}
