using System;
using SpaceCompany.Core.Math;
using SpaceCompany.Core.Time;

namespace SpaceCompany.Core.Sky
{
    using Math = System.Math;

    /// <summary>
    /// How far the stars have turned around the globe. The globe view is fixed to the Earth, so the sky turns once a
    /// sidereal day. At fast game speeds that would be a blur, so the sky follows the real angle only while it can do so
    /// at a calm on-screen rate; otherwise it drifts at that rate and catches up when the game slows down or pauses.
    /// </summary>
    public sealed class SkyTurn
    {
        /// <summary>Earth's rotation relative to the stars, radians per second.</summary>
        public const double SiderealRadPerSecond = 7.2921159e-5;

        private readonly double _maxRadPerSecond;
        private DateTime _lastUtc;
        private bool _started;

        public SkyTurn(double maxDegreesPerSecond = 2.0) => _maxRadPerSecond = maxDegreesPerSecond * Angles.Deg2Rad;

        /// <summary>The angle the sky is drawn at, like Greenwich sidereal time (radians, 0 to 2π).</summary>
        public double AngleRad { get; private set; }

        /// <summary>The true angle at the last update.</summary>
        public double TrueAngleRad { get; private set; }

        /// <summary>Moves the sky on to <paramref name="gameUtc"/>, given the real time since the last call.</summary>
        public void Update(DateTime gameUtc, double realSeconds)
        {
            TrueAngleRad = Astronomy.GreenwichSiderealAngle(gameUtc);
            double gameSeconds = _started ? (gameUtc - _lastUtc).TotalSeconds : 0;
            _lastUtc = gameUtc;

            // First call, or a jump such as loading a save: snap.
            if (!_started || Math.Abs(gameSeconds) > 30 * 86400)
            {
                _started = true;
                AngleRad = TrueAngleRad;
                return;
            }

            double advance = gameSeconds * SiderealRadPerSecond;
            double cap = _maxRadPerSecond * Math.Max(0, realSeconds);
            double step;
            if (Math.Abs(advance) <= cap)
            {
                // Keep pace, and close any gap left from a fast spell with what's left of the allowance.
                double residual = WrapPi(TrueAngleRad - (AngleRad + advance));
                double room = cap - Math.Abs(advance);
                step = advance + Math.Max(-room, Math.Min(room, residual));
            }
            else
            {
                step = Math.Sign(advance) * cap;
            }
            AngleRad = Angles.WrapTwoPi(AngleRad + step);
        }

        private static double WrapPi(double a)
        {
            a = Angles.WrapTwoPi(a);
            return a > Math.PI ? a - 2 * Math.PI : a;
        }
    }
}
