using System;
using System.Collections.Generic;
using SpaceCompany.Core.Finance;
using SpaceCompany.Core.Launch;

namespace SpaceCompany.Core.Business
{
    public sealed class LaunchRecord
    {
        public LaunchRecord(int flightNumber, string rocketName, string siteName, string payloadName, DateTime launchUtc,
            double costMillions, bool success)
        {
            FlightNumber = flightNumber;
            RocketName = rocketName;
            SiteName = siteName;
            PayloadName = payloadName;
            LaunchUtc = launchUtc;
            CostMillions = costMillions;
            Success = success;
        }

        public int FlightNumber { get; }
        public string RocketName { get; }
        public string SiteName { get; }
        public string PayloadName { get; }
        public DateTime LaunchUtc { get; }
        public double CostMillions { get; }
        public bool Success { get; }
    }

    /// <summary>The player's company: its books, profile and launch history. Contracts and buildings come next.</summary>
    public sealed class Company
    {
        /// <summary>Day one of the modern-era game.</summary>
        public static readonly DateTime DefaultStartUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private readonly List<LaunchRecord> _launches = new List<LaunchRecord>();

        /// <summary>A company with only cash: no staff, assets, debt or history.</summary>
        public Company(string name, double startingFundsMillions)
            : this(name, new FinancialStart { CashMillions = startingFundsMillions }.Create(DefaultStartUtc))
        {
        }

        public Company(string name, CompanyFinances finances)
        {
            Name = name;
            Finances = finances ?? throw new ArgumentNullException(nameof(finances));
        }

        public string Name { get; set; }

        /// <summary>Logo and headquarters, chosen when the company is founded.</summary>
        public CompanyProfile Profile { get; set; }

        /// <summary>Id of the real company this game started as, or null for the player's own start-up.</summary>
        public string PresetId => Profile?.PresetId;

        public CompanyFinances Finances { get; }

        public double FundsMillions => Finances.Cash;
        public IReadOnlyList<LaunchRecord> Launches => _launches;

        public bool CanAfford(double costMillions) => FundsMillions >= costMillions;

        public void Spend(double costMillions, LedgerCategory category = LedgerCategory.LaunchCosts, string note = null)
        {
            if (costMillions < 0) throw new ArgumentOutOfRangeException(nameof(costMillions));
            if (!CanAfford(costMillions)) throw new InvalidOperationException("Not enough funds.");
            Finances.Spend(category, costMillions, note);
        }

        public void Earn(double amountMillions, LedgerCategory category = LedgerCategory.ContractRevenue, string note = null)
        {
            if (amountMillions < 0) throw new ArgumentOutOfRangeException(nameof(amountMillions));
            Finances.Earn(category, amountMillions, note);
        }

        /// <summary>Rocket plus, if <paramref name="includeSatellite"/>, building the satellite it carries.</summary>
        public static double LaunchTotalMillions(double rocketCostMillions, double payloadKg, bool includeSatellite) =>
            rocketCostMillions + (includeSatellite ? SatelliteEconomics.BuildCostMillions(payloadKg) : 0);

        /// <summary>
        /// Pays for a launch and records it. With <paramref name="includeSatellite"/> the company also builds the
        /// satellite, which then earns service income. A payload in orbit goes on the balance sheet as an asset.
        /// </summary>
        public LaunchRecord RecordLaunch(LaunchPlan plan, string rocketName, string payloadName, double costMillions,
            bool includeSatellite = false)
        {
            if (!plan.CanReachOrbit) throw new InvalidOperationException(plan.Problem);
            double total = LaunchTotalMillions(costMillions, plan.PayloadKg, includeSatellite);
            if (!CanAfford(total)) throw new InvalidOperationException("Not enough funds.");

            Finances.Advance(plan.LaunchUtc);
            if (plan.PayloadKg > 0)
            {
                double income = includeSatellite ? SatelliteEconomics.MonthlyRevenueMillions(plan.PayloadKg) : 0;
                Finances.BuyAsset(payloadName, AssetKind.Satellite, total, SatelliteEconomics.LifeYears, income);
            }
            else
            {
                Finances.Spend(LedgerCategory.LaunchCosts, total, rocketName + " test flight");
            }
            Finances.MarketPremiumMillions += CompanyFinances.TrackRecordPerLaunchMillions;

            var record = new LaunchRecord(_launches.Count + 1, rocketName, plan.Site.Name, payloadName, plan.LaunchUtc,
                total, success: true);
            _launches.Add(record);
            return record;
        }
    }
}
