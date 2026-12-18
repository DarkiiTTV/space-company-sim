using System;
using System.Collections.Generic;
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

    /// <summary>The player's company: money and launch history. Contracts and buildings come next.</summary>
    public sealed class Company
    {
        private readonly List<LaunchRecord> _launches = new List<LaunchRecord>();

        public Company(string name, double startingFundsMillions)
        {
            Name = name;
            FundsMillions = startingFundsMillions;
        }

        public string Name { get; set; }

        /// <summary>Logo and headquarters, chosen when the company is founded.</summary>
        public CompanyProfile Profile { get; set; }

        public double FundsMillions { get; private set; }
        public IReadOnlyList<LaunchRecord> Launches => _launches;

        public bool CanAfford(double costMillions) => FundsMillions >= costMillions;

        public void Spend(double costMillions)
        {
            if (costMillions < 0) throw new ArgumentOutOfRangeException(nameof(costMillions));
            if (!CanAfford(costMillions)) throw new InvalidOperationException("Not enough funds.");
            FundsMillions -= costMillions;
        }

        public void Earn(double amountMillions)
        {
            if (amountMillions < 0) throw new ArgumentOutOfRangeException(nameof(amountMillions));
            FundsMillions += amountMillions;
        }

        /// <summary>Pays for a launch and records it. Returns the record.</summary>
        public LaunchRecord RecordLaunch(LaunchPlan plan, string rocketName, string payloadName, double costMillions)
        {
            if (!plan.CanReachOrbit) throw new InvalidOperationException(plan.Problem);
            Spend(costMillions);
            var record = new LaunchRecord(_launches.Count + 1, rocketName, plan.Site.Name, payloadName, plan.LaunchUtc,
                costMillions, success: true);
            _launches.Add(record);
            return record;
        }
    }
}
