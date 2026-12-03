using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

using Newtonsoft.Json;

namespace ORTools.Worker
{
    public class AutopotHP : IAction
    {
        public class HPSlot
        {
            public int Id { get; set; }
            public Keys Key { get; set; } = Keys.None;
            public int HPPercent { get; set; } = 0;
            public bool Enabled { get; set; } = false;
        }

        public static string ACTION_NAME_AUTOPOT_HP = "AutopotHP";
        private static readonly int MIN_CYCLE_DELAY = 1; // Minimum 1ms between cycles

        public List<HPSlot> HPSlots { get; set; } = new List<HPSlot>();

        private int _delay = AppConfig.AutoPotDefaultDelay;
        public int Delay
        {
            get => _delay < 0 ? AppConfig.AutoPotDefaultDelay : _delay;
            set => _delay = value;
        }

        public bool StopOnCriticalInjury { get; set; } = false;
        public string ActionName { get; set; }
        private ThreadRunner thread;
        private volatile bool _hasCriticalWound = false;
        private long _lastCriticalWoundCheck = 0;
        private readonly long _criticalWoundCheckInterval = TimeSpan.FromMilliseconds(200).Ticks; // Check every 200ms

        private int _lastUsedSlotIndex = -1;

        // Map cache — avoids a full RPM read every 1ms idle cycle
        private string _cachedMap = string.Empty;
        public AutopotHP() { }

        public AutopotHP(string actionName)
        {
            this.ActionName = actionName;
            InitializeSlots();
        }

        [System.Runtime.Serialization.OnDeserialized]
        private void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            InitializeSlots();
        }

        private void InitializeSlots()
        {
            if (this.HPSlots == null)
            {
                this.HPSlots = new List<HPSlot>();
            }
            while (this.HPSlots.Count < AppConfig.AutoPotRows)
            {
                this.HPSlots.Add(new HPSlot { Id = this.HPSlots.Count + 1 });
            }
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
                this.thread = new ThreadRunner(_ => AutopotHPThread(roClient), "AutopotHP") { IterationDelay = 1 };
                ThreadRunner.Start(this.thread);
            }
        }

        private int AutopotHPThread(Client roClient)
        {
            if (!roClient.IsProcessRunning())
            {
                DebugLogger.Debug(
                    "AutopotHP: Client process is null or has exited, stopping thread."
                );
                WorkerNotifier.RequestTurnOff("AutopotHP");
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
                    // Only check critical wound if the setting is enabled and enough time has passed
                    if (StopOnCriticalInjury)
                    {
                        long currentTicks = DateTime.UtcNow.Ticks;
                        if (currentTicks - _lastCriticalWoundCheck >= _criticalWoundCheckInterval)
                        {
                            _hasCriticalWound = HasCriticalWound(roClient);
                            _lastCriticalWoundCheck = currentTicks;
                        }
                    }

                    potUsed = ProcessHPHealing(roClient, roClient.MainWindowHandle);
                }
            }
            catch (Exception ex)
            {
                // Log exception if needed, but don't crash the thread
                System.Diagnostics.Debug.WriteLine($"Autopot HP error: {ex.Message}");
            }

            // Use minimal delay for fast response, user-configured delay if pot was used
            int sleepTime = potUsed ? this.Delay : MIN_CYCLE_DELAY;
            Thread.Sleep(sleepTime);

            return 0;
        }

        private bool ProcessHPHealing(Client roClient, IntPtr handle)
        {
            // Early exit if we should stop on critical injury and have one
            if (StopOnCriticalInjury && _hasCriticalWound)
                return false;

            // Check the global pot cooldown before attempting to use a pot
            if (!PotionManager.CanUsePot())
                return false;

            if (roClient.IsTextInputActive() || roClient.IsDead())
                return false;

            // Read HP/SP in one bulk call so every slot comparison below costs zero extra RPM calls
            Client.HpSpSnapshot hpSp = roClient.ReadHpSp();

            // Find all enabled slots that meet the HP threshold, grouped by HP percentage
            var slotsByHPPercent = new Dictionary<int, List<int>>();
            for (int i = 0; i < HPSlots.Count; i++)
            {
                var slot = HPSlots[i];
                if (slot.Enabled && slot.HPPercent > 0 && hpSp.IsHpBelow(slot.HPPercent))
                {
                    if (!slotsByHPPercent.ContainsKey(slot.HPPercent))
                        slotsByHPPercent[slot.HPPercent] = new List<int>();

                    slotsByHPPercent[slot.HPPercent].Add(i);
                }
            }

            if (slotsByHPPercent.Count == 0)
                return false;

            var priorityMode = ConfigGlobal.GetConfig().AutopotPriorityMode;
            List<int> allAvailableSlots;

            if (priorityMode == ORTools.Shared.Protocol.AutopotPriorityMode.LowestThresholdFirst)
            {
                // Emergency priority: only consider slots at the lowest triggered HP% threshold
                int lowestHPPercent = slotsByHPPercent.Keys.Min();
                allAvailableSlots = new List<int>(slotsByHPPercent[lowestHPPercent]);
                allAvailableSlots.Sort();
            }
            else
            {
                // Classic slot order across all triggered thresholds
                allAvailableSlots = new List<int>();
                foreach (var list in slotsByHPPercent.Values)
                {
                    allAvailableSlots.AddRange(list);
                }
                allAvailableSlots.Sort();
            }

            // Use the next slot in the cycling order across all available slots
            int nextSlotIndex = GetNextSlotIndex(allAvailableSlots);
            if (nextSlotIndex != -1 && UsePot(HPSlots[nextSlotIndex].Key, handle))
            {
                _lastUsedSlotIndex = nextSlotIndex;
                SessionStats.RecordHpPot(HPSlots[nextSlotIndex].Key);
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

        public string GetActionName() => ActionName ?? ACTION_NAME_AUTOPOT_HP;

        // Optimized critical wound check - reads the entire status buffer in one call
        private bool HasCriticalWound(Client c)
        {
            uint[] statusBuffer = c.ReadStatusBuffer();
            if (statusBuffer == null) return false;

            for (int i = 1; i < Constants.MAX_BUFF_LIST_INDEX_SIZE; i++)
            {
                uint currentStatus = statusBuffer[i];
                if (currentStatus == uint.MaxValue)
                    continue;

                if ((EffectStatusIDs)currentStatus == EffectStatusIDs.NPC_CRITICALWOUND)
                    return true;
            }
            return false;
        }
    }
}
