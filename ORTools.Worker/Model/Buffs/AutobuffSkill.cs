

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ORTools.Worker.IPC;

namespace ORTools.Worker
{
    public class AutoBuffSkill : IAction
    {
        public static string ACTION_NAME_AUTOBUFFSKILL = "AutobuffSkill";
        public string ActionName { get; set; }
        private ThreadRunner thread;
        private int _delay = AppConfig.AutoBuffSkillsDefaultDelay;
        public int Delay
        {
            get => _delay < 0 ? AppConfig.AutoBuffSkillsDefaultDelay : _delay;
            set => _delay = value;
        }

        public ConcurrentDictionary<EffectStatusIDs, Keys> buffMapping = new ConcurrentDictionary<EffectStatusIDs, Keys>();
        private readonly ConcurrentDictionary<EffectStatusIDs, byte> _disabledBuffs = new ConcurrentDictionary<EffectStatusIDs, byte>();

        [JsonProperty("DisabledBuffs")]
        public List<EffectStatusIDs> DisabledBuffs
        {
            get => new List<EffectStatusIDs>(_disabledBuffs.Keys);
            set
            {
                _disabledBuffs.Clear();
                if (value != null)
                    foreach (var id in value) _disabledBuffs[id] = 1;
            }
        }

        // Per-buff cast cooldown: prevents re-casting a buff before the server has had time
        // to reflect the new status in memory (avoids toggling-off skills like Force Projection)
        private readonly ConcurrentDictionary<EffectStatusIDs, DateTime> _lastCastTime = new ConcurrentDictionary<EffectStatusIDs, DateTime>();
        private static readonly TimeSpan CastCooldown = TimeSpan.FromMilliseconds(300);

        // Set false by Stop() so an in-flight iteration stops sending keys immediately
        private volatile bool _active = false;

        // Add error tracking
        private int consecutiveErrors = 0;
        private const int maxConsecutiveErrors = 5;
        private DateTime lastSuccessfulRead = DateTime.Now;

        // Map cache
        private string _cachedMap = string.Empty;
        public AutoBuffSkill() : this(ACTION_NAME_AUTOBUFFSKILL) { }

        public AutoBuffSkill(string actionName)
        {
            this.ActionName = string.IsNullOrEmpty(actionName) ? ACTION_NAME_AUTOBUFFSKILL : actionName;
        }

        public void Start()
        {
            Stop();
            Client roClient = ClientSingleton.GetClient();
            if (roClient != null)
            {
                // Reset error tracking
                consecutiveErrors = 0;
                lastSuccessfulRead = DateTime.Now;
                _active = true;

                this.thread = AutoBuffThread(roClient);
                ThreadRunner.Start(this.thread);
            }
        }



        public ThreadRunner AutoBuffThread(Client c)
        {
            ThreadRunner autobuffItemThread = new ThreadRunner(_ =>
            {
                try
                {
                    // Check if client is still valid before proceeding
                    if (c?.Process == null || c.Process.HasExited)
                    {
                        DebugLogger.Debug("AutoBuffSkill: Client process is null or has exited, stopping thread.");
                        WorkerNotifier.RequestTurnOff("AutobuffSkill");
                        return -1; // Signal thread to stop
                    }

                    // Check if we've had too many consecutive errors
                    if (consecutiveErrors >= maxConsecutiveErrors)
                    {
                        var timeSinceLastSuccess = DateTime.Now - lastSuccessfulRead;
                        if (timeSinceLastSuccess.TotalSeconds > 10) // Wait 10 seconds before retrying
                        {
                            DebugLogger.Debug($"AutoBuffSkill: Too many consecutive errors ({consecutiveErrors}), waiting before retry...");
                            Thread.Sleep(5000); // Wait 5 seconds
                            consecutiveErrors = 0; // Reset error count
                            c.RefreshLoginStatus(); // Force refresh process status
                        }
                        else
                        {
                            Thread.Sleep(300);
                            return 0;
                        }
                    }

                    bool hadError = false;
                    bool foundQuag = false;
                    bool foundDecreaseAgi = false;
                    string currentMap = string.Empty;
                    ConfigProfile prefs = null;

                    try
                    {
                        currentMap = c.ReadCurrentMapCached();
                        prefs = ProfileSingleton.GetCurrent().UserPreferences;
                    }
                    catch (Exception ex)
                    {
                        DebugLogger.Debug($"AutoBuffSkill: Error reading map or preferences: {ex.Message}");
                        hadError = true;
                    }

                    if (!hadError && prefs != null)
                    {
                        if (!prefs.StopBuffsCity || !Server.GetCityList().Contains(currentMap))
                        {
                            // Read entire status buffer in one RPM call instead of 99 individual reads
                            var statusBuffer = c.ReadStatusBuffer();
                            List<EffectStatusIDs> currentBuffs = new List<EffectStatusIDs>();
                            ConcurrentDictionary<EffectStatusIDs, Keys> buffsToApply = new ConcurrentDictionary<EffectStatusIDs, Keys>(this.buffMapping);
                            bool statusReadError = statusBuffer == null;

                            if (!statusReadError)
                            {
                                for (int i = 1; i < Constants.MAX_BUFF_LIST_INDEX_SIZE; i++)
                                {
                                    uint currentStatusValue = statusBuffer[i];

                                    if (currentStatusValue == uint.MaxValue) { continue; }

                                    EffectStatusIDs status = (EffectStatusIDs)currentStatusValue;
                                    currentBuffs.Add(status);

                                    if (status == EffectStatusIDs.WS_OVERTHRUSTMAX && buffsToApply.ContainsKey(EffectStatusIDs.BS_OVERTHRUST))
                                    {
                                        buffsToApply.TryRemove(EffectStatusIDs.BS_OVERTHRUST, out var _);
                                    }

                                    if (buffMapping.ContainsKey(status)) //CHECK IF STATUS EXISTS IN STATUS LIST AND DO ACTION
                                    {
                                        buffsToApply.TryRemove(status, out var _);
                                    }

                                    if (status == EffectStatusIDs.WZ_QUAGMIRE) foundQuag = true;
                                    if (status == EffectStatusIDs.AL_DECAGI) foundDecreaseAgi = true;
                                }
                            }

                            // Log all statuses when debug mode is on — regardless of which buffs are mapped
                            if (!statusReadError)
                            {
                                var statusList = new List<(int index, uint statusId)>();
                                for (int i = 1; i < Constants.MAX_BUFF_LIST_INDEX_SIZE; i++)
                                    if (StatusUtils.IsValidStatus(statusBuffer[i]))
                                        statusList.Add((i, statusBuffer[i]));
                                StatusEffectLogger.LogAllStatuses(statusList);
                            }

                            if (!statusReadError && !currentBuffs.Contains(EffectStatusIDs.RIDDING))
                            {
                                // Read HP once before applying buffs — reused for all buff checks below
                                uint currentHp = c.ReadCurrentHp();

                                foreach (var buffToApply in buffsToApply)
                                {
                                    try
                                    {
                                        if (!IsBuffEnabled(buffToApply.Key))
                                        {
                                            continue;
                                        }

                                        if (ShouldSkipBuffDueToQuag(foundQuag, buffToApply.Key))
                                        {
                                            continue; // Use continue instead of break to check other buffs
                                        }

                                        if (ShouldSkipBuffDueToDecreaseAgi(foundDecreaseAgi, buffToApply.Key))
                                        {
                                            continue; // Use continue instead of break to check other buffs
                                        }

                                        if (currentHp >= Constants.MINIMUM_HP_TO_RECOVER)
                                        {
                                            if (!_active) break;
                                            if (c.IsTextInputActive() || c.IsDead()) break;

                                            // Skip if we cast this buff recently — server may not have reflected it yet
                                            if (_lastCastTime.TryGetValue(buffToApply.Key, out DateTime lastCast) &&
                                                (DateTime.UtcNow - lastCast) < CastCooldown)
                                            {
                                                continue;
                                            }

                                            this.UseAutobuff(buffToApply.Value);
                                            SessionStats.RecordBuffCast(buffToApply.Key);
                                            _lastCastTime[buffToApply.Key] = DateTime.UtcNow;
                                            Thread.Sleep(Math.Max(1, Delay));
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        DebugLogger.Debug($"AutoBuffSkill: Error applying buff {buffToApply.Key}: {ex.Message}");
                                        hadError = true;
                                        break;
                                    }
                                }
                            }
                            else if (statusReadError)
                            {
                                hadError = true;
                            }

                            currentBuffs.Clear();
                        }
                    }

                    // Update error tracking
                    if (hadError)
                    {
                        consecutiveErrors++;
                        DebugLogger.Debug($"AutoBuffSkill: Consecutive errors: {consecutiveErrors}");
                    }
                    else
                    {
                        consecutiveErrors = 0;
                        lastSuccessfulRead = DateTime.Now;
                    }
                }
                catch (Exception ex)
                {
                    consecutiveErrors++;
                    DebugLogger.Debug($"AutoBuffSkill: Thread exception: {ex.Message}");
                }

                Thread.Sleep(this.Delay);
                return 0;
            }, "AutobuffSkill");

            return autobuffItemThread;
        }


        private bool ShouldSkipBuffDueToQuag(bool foundQuag, EffectStatusIDs buffKey)
        {
            return foundQuag && (buffKey == EffectStatusIDs.AC_CONCENTRATION ||
                                buffKey == EffectStatusIDs.AL_INCAGI ||
                                buffKey == EffectStatusIDs.SN_SIGHT ||
                                buffKey == EffectStatusIDs.BS_ADRENALINE ||
                                buffKey == EffectStatusIDs.CR_SPEARQUICKEN ||
                                buffKey == EffectStatusIDs.KN_ONEHAND ||
                                buffKey == EffectStatusIDs.SN_WINDWALK ||
                                buffKey == EffectStatusIDs.KN_TWOHANDQUICKEN);
        }

        private bool ShouldSkipBuffDueToDecreaseAgi(bool foundDecreaseAgi, EffectStatusIDs buffKey)
        {
            return foundDecreaseAgi && (buffKey == EffectStatusIDs.KN_TWOHANDQUICKEN ||
                                       buffKey == EffectStatusIDs.BS_ADRENALINE ||
                                       buffKey == EffectStatusIDs.BS_ADRENALINE2 ||
                                       buffKey == EffectStatusIDs.KN_ONEHAND ||
                                       buffKey == EffectStatusIDs.CR_SPEARQUICKEN);
        }

        public void AddKeyToBuff(EffectStatusIDs status, Keys key)
        {
            if (buffMapping.ContainsKey(status))
            {
                buffMapping.TryRemove(status, out var _);
            }

            if (WorkerNotifier.IsValidKey(key))
            {
                buffMapping.TryAdd(status, key);
            }
        }

        public bool IsBuffEnabled(EffectStatusIDs status) => !_disabledBuffs.ContainsKey(status);

        public void SetBuffEnabled(EffectStatusIDs status, bool enabled)
        {
            if (enabled) _disabledBuffs.TryRemove(status, out _);
            else _disabledBuffs[status] = 1;
        }

        public void RemoveKeyFromBuff(EffectStatusIDs status)
        {
            _disabledBuffs.TryRemove(status, out _);
            if (buffMapping.ContainsKey(status))
            {
                buffMapping.TryRemove(status, out _);
                DebugLogger.Debug($"AutoBuffSkill: Removed mapping for status {status}");
            }
        }

        public void SetBuffMapping(Dictionary<EffectStatusIDs, Keys> buffs)
        {
            this.buffMapping = new ConcurrentDictionary<EffectStatusIDs, Keys>(buffs);
        }

        public void ClearKeyMapping()
        {
            buffMapping.Clear();
            _disabledBuffs.Clear();
            //DebugLogger.Debug("AutoBuffSkill: Cleared all key mappings");
        }

        public bool HasMappingForStatus(EffectStatusIDs status)
        {
            return buffMapping.ContainsKey(status);
        }

        public Keys GetKeyForStatus(EffectStatusIDs status)
        {
            return buffMapping.ContainsKey(status) ? buffMapping[status] : Keys.None;
        }

        public Dictionary<EffectStatusIDs, Keys> GetAllMappings()
        {
            return new Dictionary<EffectStatusIDs, Keys>(buffMapping);
        }

        public int GetMappingCount()
        {
            return buffMapping.Count;
        }

        public void Stop()
        {
            _active = false;
            if (this.thread != null)
            {
                ThreadRunner.Stop(this.thread);
                this.thread.Terminate();
                this.thread = null;
            }
        }

        public string GetConfiguration()
        {
            // Create a configuration object that includes both mapping and delay
            var configData = new Dictionary<string, object>
            {
                ["ActionName"] = this.ActionName,
                ["BuffMapping"] = this.buffMapping,
                ["DisabledBuffs"] = this.DisabledBuffs,
                ["Delay"] = this._delay
            };
            return JsonConvert.SerializeObject(configData);
        }

        public void LoadConfiguration(string config)
        {
            try
            {
                var jObj = JsonConvert.DeserializeObject<JObject>(config);
                if (jObj != null)
                {
                    // Load action name
                    var actionNameToken = jObj.GetValue("ActionName", StringComparison.OrdinalIgnoreCase);
                    if (actionNameToken != null)
                    {
                        this.ActionName = actionNameToken.ToString();
                    }

                    // Load buff mapping
                    var mappingToken = jObj.GetValue("BuffMapping", StringComparison.OrdinalIgnoreCase);
                    if (mappingToken != null)
                    {
                        var mappingData = mappingToken.ToObject<Dictionary<EffectStatusIDs, Keys>>();
                        if (mappingData != null)
                        {
                            this.buffMapping = new ConcurrentDictionary<EffectStatusIDs, Keys>(mappingData);
                        }
                    }

                    // Load disabled buffs (optional — absent in older profiles, defaults to all enabled)
                    this._disabledBuffs.Clear();
                    var disabledToken = jObj.GetValue("DisabledBuffs", StringComparison.OrdinalIgnoreCase);
                    if (disabledToken != null)
                    {
                        var disabledList = disabledToken.ToObject<List<EffectStatusIDs>>();
                        if (disabledList != null)
                        {
                            this.DisabledBuffs = disabledList;
                        }
                    }

                    // Load delay
                    var delayToken = jObj.GetValue("Delay", StringComparison.OrdinalIgnoreCase);
                    if (delayToken != null)
                    {
                        if (int.TryParse(delayToken.ToString(), out int delay))
                        {
                            if (delay == 50) delay = AppConfig.AutoBuffSkillsDefaultDelay; // Migrate old 50ms default
                            this._delay = delay;
                        }
                    }
                    return;
                }
            }
            catch
            {
                // Fall back to old format
            }

            try
            {
                // Try to deserialize as the old format (full AutoBuffSkill object)
                var oldAutoBuffSkill = JsonConvert.DeserializeObject<AutoBuffSkill>(config);
                if (oldAutoBuffSkill != null)
                {
                    if (!string.IsNullOrEmpty(oldAutoBuffSkill.ActionName))
                    {
                        this.ActionName = oldAutoBuffSkill.ActionName;
                    }

                    if (oldAutoBuffSkill.buffMapping != null)
                    {
                        this.buffMapping = oldAutoBuffSkill.buffMapping;
                    }

                    this.DisabledBuffs = oldAutoBuffSkill.DisabledBuffs;
                    this._delay = oldAutoBuffSkill._delay;
                }
            }
            catch (Exception ex)
            {
                DebugLogger.Debug($"Error loading AutoBuffSkill configuration: {ex.Message}");
            }
        }

        public string GetActionName()
        {
            return string.IsNullOrEmpty(this.ActionName) ? ACTION_NAME_AUTOBUFFSKILL : this.ActionName;
        }

        private void UseAutobuff(Keys key)
        {
            try
            {
                ClientInput.SendKey(key);
            }
            catch (Exception ex)
            {
                DebugLogger.Debug($"AutoBuffSkill: Error using autobuff key {key}: {ex.Message}");
            }
        }

        // Properties for monitoring and diagnostics
        public int ConsecutiveErrorCount => consecutiveErrors;
        public DateTime LastSuccessfulRead => lastSuccessfulRead;

        // Method to manually reset error tracking
        public void ResetErrorTracking()
        {
            consecutiveErrors = 0;
            lastSuccessfulRead = DateTime.Now;
        }
    }
}

