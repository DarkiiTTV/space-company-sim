using System;

namespace SpaceCompany.Core.Time
{
    /// <summary>
    /// The campaign clock. Simulation time advances by real time multiplied by the current warp.
    /// </summary>
    public sealed class GameClock
    {
        /// <summary>Available time-warp multipliers. Index 0 is paused.</summary>
        public static readonly double[] WarpLevels = { 0, 1, 10, 100, 1_000, 10_000, 100_000 };

        private int _warpIndex = 1;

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

        public double Warp => WarpLevels[_warpIndex];
        public bool IsPaused => _warpIndex == 0;

        public void Advance(double realSeconds)
        {
            if (realSeconds < 0) throw new ArgumentOutOfRangeException(nameof(realSeconds));
            ElapsedSeconds += realSeconds * Warp;
        }

        public void FasterWarp() => WarpIndex++;
        public void SlowerWarp() => WarpIndex--;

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

        private int _resumeIndex = 1;
    }
}
