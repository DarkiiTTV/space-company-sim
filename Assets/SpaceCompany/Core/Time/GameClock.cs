using System;

namespace SpaceCompany.Core.Time
{
    /// <summary>
    /// The campaign clock. Simulation time advances by real time multiplied by the current speed.
    /// There are four speeds (an hour, half a day, a day or a week of game time per real second) and pause.
    /// While a launch is being watched, time slows down so the climb is visible.
    /// </summary>
    public sealed class GameClock
    {
        /// <summary>Game seconds per real second for each speed. Index 0 is paused.</summary>
        public static readonly double[] WarpLevels = { 0, 3_600, 43_200, 86_400, 604_800 };

        /// <summary>Names of the speeds, matching <see cref="WarpLevels"/>.</summary>
        public static readonly string[] SpeedNames = { "Paused", "1 hour/s", "12 hours/s", "1 day/s", "1 week/s" };

        /// <summary>Speed while a launch is being watched: a ten-minute climb takes about ten seconds.</summary>
        public const double LaunchWatchWarp = 60;

        private int _warpIndex = 1;
        private int _resumeIndex = 1;

        public GameClock(DateTime startUtc)
        {
            StartUtc = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        }

        public DateTime StartUtc { get; }

        /// <summary>Seconds of simulation time since <see cref="StartUtc"/>.</summary>
        public double ElapsedSeconds { get; private set; }

        public DateTime NowUtc => StartUtc.AddSeconds(ElapsedSeconds);

        public int WarpIndex
        {
            get => _warpIndex;
            set => _warpIndex = System.Math.Max(0, System.Math.Min(WarpLevels.Length - 1, value));
        }

        /// <summary>The chosen speed, in game seconds per real second.</summary>
        public double Warp => WarpLevels[_warpIndex];

        public bool IsPaused => _warpIndex == 0;

        /// <summary>True while a launch is being watched: time runs at <see cref="LaunchWatchWarp"/> instead.</summary>
        public bool WatchingLaunch { get; set; }

        /// <summary>The speed time actually runs at right now.</summary>
        public double EffectiveWarp => IsPaused ? 0 : WatchingLaunch ? System.Math.Min(LaunchWatchWarp, Warp) : Warp;

        public string SpeedName => WatchingLaunch && !IsPaused ? "Launch" : SpeedNames[_warpIndex];

        public void Advance(double realSeconds)
        {
            if (realSeconds < 0) throw new ArgumentOutOfRangeException(nameof(realSeconds));
            ElapsedSeconds += realSeconds * EffectiveWarp;
        }

        /// <summary>Moves time forward to a moment (used when loading a saved game).</summary>
        public void SetNow(DateTime nowUtc) => ElapsedSeconds = (nowUtc - StartUtc).TotalSeconds;

        public void FasterWarp()
        {
            if (IsPaused) WarpIndex = _resumeIndex;
            WarpIndex++;
        }

        public void SlowerWarp()
        {
            if (_warpIndex > 1) WarpIndex--;
        }

        public void TogglePause()
        {
            if (IsPaused)
            {
                WarpIndex = _resumeIndex;
            }
            else
            {
                _resumeIndex = _warpIndex;
                WarpIndex = 0;
            }
        }
    }
}
