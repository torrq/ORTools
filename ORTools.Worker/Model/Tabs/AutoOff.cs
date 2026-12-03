

using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ORTools.Worker
{
    public class AutoOff : IDisposable
    {
        #region Constants
        private const int MIN_MINUTES = 1; // 1 minute minimum
        private const int ONE_HOUR = 60; // 1 hour in minutes
        private const int TWO_HOURS = 2 * 60; // 2 hours in minutes
        private const int THREE_HOURS = 3 * 60; // 3 hours in minutes
        private const int FOUR_HOURS = 4 * 60; // 4 hours in minutes
        private const int FIVE_HOURS = 5 * 60; // 5 hours in minutes
        private const int SIX_HOURS = 6 * 60; // 6 hours in minutes
        private const int EIGHT_HOURS = 8 * 60; // 8 hours in minutes
        #endregion

        #region Events
        public event EventHandler<AutoOffEventArgs> TimerTick;
        public event EventHandler<AutoOffEventArgs> TimerStarted;
        public event EventHandler<AutoOffEventArgs> TimerStopped;
        public event EventHandler<AutoOffEventArgs> TimerCompleted;
        public event EventHandler<AutoOffEventArgs> TimerPaused;
        public event EventHandler<AutoOffEventArgs> TimerResumed;
        #endregion

        #region Private Fields
        private readonly System.Timers.Timer autoOffTimer;
        private int selectedMinutes;
        private int runningMinutes;
        private int remainingSeconds;
        private bool isTimerRunning;
        private bool isPaused;
        private bool isInitializing;
        private CancellationTokenSource? _overweightMonitorCts;

        /// <summary>
        /// Predicate supplied by WorkerCore indicating whether automation is currently active.
        /// When false, the timer and overweight monitor do not run or trigger actions.
        /// </summary>
        public Func<bool>? IsAppOn { get; set; }
        #endregion

        #region Public Properties
        public int SelectedMinutes
        {
            get => selectedMinutes;
            set
            {
                selectedMinutes = Math.Max(MIN_MINUTES, Math.Min(value, MaxMinutes));
                SaveToProfile();
            }
        }

        public int RemainingSeconds => remainingSeconds;

        /// <summary>
        /// The duration of the run currently in progress (snapshotted at StartTimer), in minutes.
        /// Stays fixed even if SelectedMinutes changes mid-run — use this for countdown/progress math,
        /// not SelectedMinutes, which represents the next timer's target and can change anytime.
        /// </summary>
        public int RunningMinutes => runningMinutes;

        public bool IsTimerRunning => isTimerRunning;

        public bool IsPaused => isPaused;

        private const int BUFFER_MINUTES = 30;
        public int MaxMinutes =>
            (AppConfig.ServerMode == 1 ? EIGHT_HOURS : SIX_HOURS) + BUFFER_MINUTES;

        public int MinMinutes => MIN_MINUTES;

        public string SelectedTimeText
        {
            get
            {
                int hours = selectedMinutes / 60;
                int minutes = selectedMinutes % 60;
                return hours > 0 ? $"{hours}h {minutes}m" : $"{minutes}m";
            }
        }

        public string RemainingTimeText
        {
            get
            {
                if (!isTimerRunning) return string.Empty;

                int remainingMinutes = (remainingSeconds + 59) / 60; // Ceiling for accurate display
                int hours = remainingMinutes / 60;
                int minutes = remainingMinutes % 60;
                return hours > 0 ? $"{hours}h {minutes}m" : $"{minutes}m";
            }
        }
        #endregion

        #region Constructor
        public AutoOff()
        {
            autoOffTimer = new System.Timers.Timer();
            autoOffTimer.Interval = 1000; // 1-second interval
            autoOffTimer.Elapsed += AutoOffTimer_Tick;

            isInitializing = true;
            LoadFromProfile();
            isInitializing = false;
        }
        #endregion

        #region Public Methods
        public bool StartTimer()
        {
            if (IsAppOn != null && !IsAppOn())
                return false;

            if (selectedMinutes < MIN_MINUTES || selectedMinutes > MaxMinutes)
                return false;

            remainingSeconds = selectedMinutes * 60;
            runningMinutes = selectedMinutes;
            autoOffTimer.Start();
            isTimerRunning = true;
            isPaused = false;

            DebugLogger.Debug($"Auto-off timer started at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Set duration: {SelectedTimeText} ({selectedMinutes} minutes). Timer running: {isTimerRunning}.");

            TimerStarted?.Invoke(this, new AutoOffEventArgs(selectedMinutes, remainingSeconds, isTimerRunning, isPaused: false, runningMinutes: runningMinutes));
            return true;
        }

        public void StopTimer()
        {
            autoOffTimer.Stop();
            isTimerRunning = false;
            isPaused = false;
            remainingSeconds = 0;
            runningMinutes = 0;

            TimerStopped?.Invoke(this, new AutoOffEventArgs(selectedMinutes, remainingSeconds, isTimerRunning, isPaused: false, runningMinutes: runningMinutes));
        }

        /// <summary>Suspends the countdown without losing the remaining time. No-op if not running or already paused.</summary>
        public bool PauseTimer()
        {
            if (!isTimerRunning || isPaused)
                return false;

            autoOffTimer.Stop();
            isPaused = true;

            DebugLogger.Debug($"Auto-off timer paused at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Remaining: {remainingSeconds}s.");

            TimerPaused?.Invoke(this, new AutoOffEventArgs(selectedMinutes, remainingSeconds, isTimerRunning, isPaused: true, runningMinutes: runningMinutes));
            return true;
        }

        /// <summary>Resumes a paused countdown from where it left off. No-op if not running or not paused.</summary>
        public bool ResumeTimer()
        {
            if (IsAppOn != null && !IsAppOn())
                return false;

            if (!isTimerRunning || !isPaused)
                return false;

            autoOffTimer.Start();
            isPaused = false;

            DebugLogger.Debug($"Auto-off timer resumed at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Remaining: {remainingSeconds}s.");

            TimerResumed?.Invoke(this, new AutoOffEventArgs(selectedMinutes, remainingSeconds, isTimerRunning, isPaused: false, runningMinutes: runningMinutes));
            return true;
        }

        public void StartOverweightMonitor()
        {
            StopOverweightMonitor();
            _overweightMonitorCts = new CancellationTokenSource();
            _ = Task.Run(() => OverweightMonitorLoop(_overweightMonitorCts.Token), _overweightMonitorCts.Token);
        }

        public void StopOverweightMonitor()
        {
            try
            {
                var cts = _overweightMonitorCts;
                _overweightMonitorCts = null;
                cts?.Cancel();
                cts?.Dispose();
            }
            catch { }
        }

        private async Task OverweightMonitorLoop(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                if (IsAppOn != null && !IsAppOn()) break;

                try
                {
                    var prefs = ProfileSingleton.GetCurrent().UserPreferences;
                    if (prefs.AutoOffOverweight)
                    {
                        var client = ClientSingleton.GetClient();
                        if (client?.Process != null && !client.Process.HasExited && client.IsLoggedIn)
                        {
                            var (currentWeight, maxWeight) = client.ReadWeight();
                            if (maxWeight > 0)
                            {
                                int threshold = Math.Clamp(prefs.AutoOffOverweightMode, 50, 90);
                                if ((ulong)currentWeight * 100 >= (ulong)threshold * maxWeight)
                                {
                                    var statusBuffer = client.ReadStatusBuffer();
                                    bool hasWeight50 = false;
                                    bool hasWeight90 = false;
                                    if (statusBuffer != null)
                                    {
                                        for (int i = 1; i < Constants.MAX_BUFF_LIST_INDEX_SIZE; i++)
                                        {
                                            uint val = statusBuffer[i];
                                            if (val == uint.MaxValue) continue;
                                            var status = (EffectStatusIDs)val;
                                            if (status == EffectStatusIDs.WEIGHT50) hasWeight50 = true;
                                            else if (status == EffectStatusIDs.WEIGHT90) hasWeight90 = true;
                                        }
                                    }

                                    bool statusConfirmed = threshold >= 90
                                        ? hasWeight90
                                        : (hasWeight50 || hasWeight90);

                                    if (statusConfirmed)
                                    {
                                        if (ct.IsCancellationRequested || (IsAppOn != null && !IsAppOn())) return;

                                        double pct = (double)currentWeight / maxWeight * 100.0;
                                        DebugLogger.Info($"Overweight {pct:0.0}% (threshold {threshold}%), disable now");
                                        WorkerNotifier.RequestTurnOff("AutoOff_Overweight");
                                        WeightLimitMacro.SendOverweightMacro();
                                        return; // Stop monitoring after triggering
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) { DebugLogger.Debug($"[AutoOff] OverweightMonitor exception: {ex.Message}"); }

                try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { break; }
            }
        }

        public void LoadFromProfile()
        {
            int profileAutoOffTime = ProfileSingleton.GetCurrent().UserPreferences.AutoOffTime;
            selectedMinutes = Math.Max(MIN_MINUTES, Math.Min(profileAutoOffTime, MaxMinutes));
            StopTimer(); // Ensure timer is stopped to avoid conflicts
        }

        /// <summary>
        /// Sets the target duration for the NEXT run. Never touches a currently active
        /// countdown (remainingSeconds/runningMinutes) — that keeps ticking on its own
        /// schedule regardless of how many times this is called while running.
        /// </summary>
        public void SetTime(int minutes)
        {
            selectedMinutes = Math.Max(MIN_MINUTES, Math.Min(minutes, MaxMinutes));
            SaveToProfile();
        }

        public void SetTimeTo1Hours() => SetTime(ONE_HOUR);
        public void SetTimeTo2Hours() => SetTime(TWO_HOURS);
        public void SetTimeTo3Hours() => SetTime(THREE_HOURS);
        public void SetTimeTo4Hours() => SetTime(FOUR_HOURS);
        public void SetTimeTo5Hours() => SetTime(FIVE_HOURS);
        public void SetTimeTo6Hours() => SetTime(SIX_HOURS);
        public void SetTimeTo8Hours() => SetTime(EIGHT_HOURS);
        #endregion

        #region Private Methods
        private void AutoOffTimer_Tick(object sender, EventArgs e)
        {
            if (IsAppOn != null && !IsAppOn())
            {
                PauseTimer();
                return;
            }

            remainingSeconds--;
            TimerTick?.Invoke(this, new AutoOffEventArgs(selectedMinutes, remainingSeconds, isTimerRunning, isPaused: false, runningMinutes: runningMinutes));

            if (remainingSeconds <= 0)
            {
                DebugLogger.Debug($"Auto-off timer completed at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Set duration: {SelectedTimeText} ({selectedMinutes} minutes).");

                int completedRunningMinutes = runningMinutes;
                StopTimer();
                TimerCompleted?.Invoke(this, new AutoOffEventArgs(selectedMinutes, remainingSeconds, isTimerRunning, isPaused: false, runningMinutes: completedRunningMinutes));
            }
        }

        private void SaveToProfile()
        {
            if (!isInitializing && selectedMinutes > 0)
            {
                ProfileSingleton.GetCurrent().UserPreferences.AutoOffTime = selectedMinutes;
                ProfileSingleton.SetConfiguration(ProfileSingleton.GetCurrent().UserPreferences);
            }
        }
        #endregion

        #region IDisposable
        public void Dispose()
        {
            autoOffTimer?.Dispose();
        }
        #endregion
    }

    #region Event Args
    public class AutoOffEventArgs : EventArgs
    {
        public int SelectedMinutes { get; }
        public int RemainingSeconds { get; }
        public bool IsTimerRunning { get; }
        public bool IsPaused { get; }
        public int RunningMinutes { get; }

        public AutoOffEventArgs(int selectedMinutes, int remainingSeconds, bool isTimerRunning, bool isPaused = false, int runningMinutes = 0)
        {
            SelectedMinutes = selectedMinutes;
            RemainingSeconds = remainingSeconds;
            IsTimerRunning = isTimerRunning;
            IsPaused = isPaused;
            RunningMinutes = runningMinutes;
        }
    }
    #endregion
}