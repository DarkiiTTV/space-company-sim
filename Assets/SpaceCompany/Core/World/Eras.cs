using System;

namespace SpaceCompany.Core.World
{
    using Math = System.Math;

    /// <summary>When the game starts.</summary>
    public enum GameEra
    {
        /// <summary>2027: reusable rockets, constellations, commercial stations.</summary>
        Modern,
        /// <summary>1961: the space race between governments, early rockets, everything still to invent.</summary>
        SpaceRace,
    }

    /// <summary>What each start era means: its first day, and how the world changes over the years.</summary>
    public static class Eras
    {
        public static readonly DateTime ModernStartUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static readonly DateTime SpaceRaceStartUtc = new DateTime(1961, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>The modern game's first year: by then everything in the science tree has been invented.</summary>
        public const int ModernYear = 2027;

        public static DateTime StartUtc(GameEra era) => era == GameEra.SpaceRace ? SpaceRaceStartUtc : ModernStartUtc;

        public static string Name(GameEra era) => era == GameEra.SpaceRace ? "The space race (1961)" : "Modern day (2027)";

        public static string Describe(GameEra era) => era == GameEra.SpaceRace
            ? "Start in 1961 with early rockets and everything still to invent. Governments race each other to orbit and the Moon, " +
              "technology arrives as history did, and there's no internet to sell yet."
            : "Start in 2027 with today's technology: reusable rockets, satellite internet, commercial stations and space tourism.";

        public static string Id(GameEra era) => era == GameEra.SpaceRace ? "spacerace" : "modern";

        public static GameEra Parse(string id) => id == "spacerace" ? GameEra.SpaceRace : GameEra.Modern;

        /// <summary>
        /// How much of today's demand for satellite internet there is in a year: almost none before the 1990s, growing with the
        /// internet, all of it by the modern start.
        /// </summary>
        public static double BroadbandDemand(int year)
        {
            if (year >= ModernYear) return 1;
            if (year < 1985) return 0;
            // A slow start, then the steep climb of the 2000s and 2010s.
            double t = (year - 1985) / (double)(ModernYear - 1985);
            return Math.Round(Math.Pow(t, 2.2), 4);
        }

        /// <summary>How much of today's demand for connected devices there is in a year: from the 2010s.</summary>
        public static double IotDemand(int year)
        {
            if (year >= ModernYear) return 1;
            if (year < 2010) return 0;
            return Math.Round((year - 2010) / (double)(ModernYear - 2010), 4);
        }

        /// <summary>
        /// How heavy satellites were in a year compared with today's: about a third in the early 1960s, growing to today's by the
        /// mid-1990s (1 from then on).
        /// </summary>
        public static double PayloadScale(int year)
        {
            if (year >= 1995) return 1;
            return Math.Max(0.3, 0.3 + 0.7 * (year - 1961) / 34.0);
        }

        /// <summary>Year from which paying passengers fly to space (no space tourism before then).</summary>
        public const int SpaceTourismYear = 2001;
    }
}
