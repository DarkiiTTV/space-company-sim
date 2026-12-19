using System;
using System.Collections.Generic;
using SpaceCompany.Core.Rockets;

namespace SpaceCompany.Core.Market
{
    /// <summary>A company the player bought, and what came with it.</summary>
    public sealed class Acquisition
    {
        public Acquisition(string companyId, string companyName, DateTime utc, double priceMillions)
        {
            CompanyId = companyId;
            CompanyName = companyName;
            Utc = utc;
            PriceMillions = priceMillions;
        }

        public string CompanyId { get; }
        public string CompanyName { get; }
        public DateTime Utc { get; }

        /// <summary>What the player paid, in cash.</summary>
        public double PriceMillions { get; }

        // What came with it (filled in on the day; a loaded game keeps only the names, date and price).

        /// <summary>The company's own cash, which came with it.</summary>
        public double CashMillions { get; internal set; }

        /// <summary>Its loans, which the player now owes.</summary>
        public double DebtMillions { get; internal set; }

        /// <summary>Its rockets, ready for the Hangar.</summary>
        public List<RocketBlueprint> Rockets { get; } = new List<RocketBlueprint>();

        /// <summary>Launch sites where the player got a new pad or a bigger one.</summary>
        public List<string> Pads { get; } = new List<string>();

        /// <summary>Headquarters buildings the player didn't have before.</summary>
        public List<string> NewBuildings { get; } = new List<string>();

        /// <summary>Modules added to the player's headquarters buildings.</summary>
        public int Modules { get; internal set; }

        /// <summary>Technologies the player didn't know before (names).</summary>
        public List<string> Tech { get; } = new List<string>();

        /// <summary>Contracts that became the player's: launches to fly, satellites to deliver, services to run.</summary>
        public int Contracts { get; internal set; }

        /// <summary>Satellites in orbit that became the player's.</summary>
        public int Satellites { get; internal set; }

        /// <summary>Its business lines, now earning for the player each month.</summary>
        public double MonthlyRevenueMillions { get; internal set; }

        /// <summary>Its R&D budget, added to the player's.</summary>
        public double ResearchMonthlyMillions { get; internal set; }

        /// <summary>One line on what the player got.</summary>
        public string Summary
        {
            get
            {
                var parts = new List<string>();
                if (Rockets.Count > 0) parts.Add(Rockets.Count == 1 ? $"the {Rockets[0].Name} rocket" : $"{Rockets.Count} rockets");
                if (Pads.Count > 0) parts.Add(Pads.Count == 1 ? $"a pad at {Pads[0]}" : $"pads at {string.Join(", ", Pads)}");
                if (NewBuildings.Count > 0) parts.Add(string.Join(", ", NewBuildings).ToLowerInvariant());
                if (Modules > 0) parts.Add(Modules == 1 ? "1 building module" : $"{Modules} building modules");
                if (Tech.Count > 0) parts.Add(Tech.Count == 1 ? $"{Tech[0]} know-how" : $"{Tech.Count} technologies");
                if (Contracts > 0) parts.Add(Contracts == 1 ? "1 contract" : $"{Contracts} contracts");
                if (Satellites > 0) parts.Add(Satellites == 1 ? "1 satellite in orbit" : $"{Satellites} satellites in orbit");
                return parts.Count == 0 ? "its business" : string.Join(", ", parts);
            }
        }
    }
}
