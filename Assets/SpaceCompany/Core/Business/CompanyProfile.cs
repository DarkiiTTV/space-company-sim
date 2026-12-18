using System;
using SpaceCompany.Core.Geo;

namespace SpaceCompany.Core.Business
{
    /// <summary>Who the company is: its name, logo and where its headquarters stand.</summary>
    public sealed class CompanyProfile
    {
        public CompanyProfile(string name, LogoDesign logo, GeodeticPosition headquarters, string hqPlace, string hqCountry, string hqCountryIso)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A company needs a name.", nameof(name));
            Name = name.Trim();
            Logo = logo ?? throw new ArgumentNullException(nameof(logo));
            Headquarters = headquarters;
            HqPlace = hqPlace ?? "";
            HqCountry = hqCountry ?? "";
            HqCountryIso = hqCountryIso ?? "";
        }

        public string Name { get; }
        public LogoDesign Logo { get; }
        public GeodeticPosition Headquarters { get; }
        /// <summary>Nearest town, or coordinates if there is none close by.</summary>
        public string HqPlace { get; }
        /// <summary>Country the headquarters are in; empty for open sea.</summary>
        public string HqCountry { get; }
        public string HqCountryIso { get; }
    }

    /// <summary>How much money a new company starts with.</summary>
    public enum StartingCapital
    {
        Generous,
        Standard,
        Lean,
    }

    public static class StartingCapitalInfo
    {
        public static double FundsMillions(StartingCapital capital)
        {
            switch (capital)
            {
                case StartingCapital.Generous: return 500;
                case StartingCapital.Lean: return 120;
                default: return 250;
            }
        }

        public static string Describe(StartingCapital capital)
        {
            switch (capital)
            {
                case StartingCapital.Generous: return "Well-funded start-up";
                case StartingCapital.Lean: return "Shoestring budget";
                default: return "Typical seed round";
            }
        }
    }

    /// <summary>Suggests company names for the start menu's dice button.</summary>
    public static class CompanyNames
    {
        private static readonly string[] First =
        {
            "Aurora", "Meridian", "Polaris", "Kestrel", "Halcyon", "Vanguard", "Corvus", "Solstice", "Zenith",
            "Horizon", "Altair", "Cobalt", "Nimbus", "Perigee", "Equinox", "Sable", "Lodestar", "Tern",
            "Arcadia", "Boreal", "Helix", "Quasar", "Strata", "Talon",
        };

        private static readonly string[] Second =
        {
            "Aerospace", "Launch Systems", "Orbital", "Space Industries", "Rocket Works", "Spaceflight",
            "Astronautics", "Space Co.", "Launch Co.", "Orbital Systems",
        };

        public static string Random(Random random) =>
            First[random.Next(First.Length)] + " " + Second[random.Next(Second.Length)];
    }
}
