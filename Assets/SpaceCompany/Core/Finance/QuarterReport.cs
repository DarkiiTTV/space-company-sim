using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Finance
{
    /// <summary>A calendar quarter, such as Q2 2027.</summary>
    public readonly struct QuarterKey : IEquatable<QuarterKey>, IComparable<QuarterKey>
    {
        public QuarterKey(int year, int quarter)
        {
            if (quarter < 1 || quarter > 4) throw new ArgumentOutOfRangeException(nameof(quarter));
            Year = year;
            Quarter = quarter;
        }

        public int Year { get; }
        public int Quarter { get; }

        public static QuarterKey Of(DateTime utc) => new QuarterKey(utc.Year, (utc.Month - 1) / 3 + 1);

        public DateTime StartUtc => new DateTime(Year, (Quarter - 1) * 3 + 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public DateTime EndUtc => Next.StartUtc;
        public QuarterKey Next => Quarter == 4 ? new QuarterKey(Year + 1, 1) : new QuarterKey(Year, Quarter + 1);
        public QuarterKey Previous => Quarter == 1 ? new QuarterKey(Year - 1, 4) : new QuarterKey(Year, Quarter - 1);
        public string Label => $"Q{Quarter} {Year}";
        public string ShortLabel => $"Q{Quarter} '{Year % 100:D2}";

        public bool Equals(QuarterKey other) => Year == other.Year && Quarter == other.Quarter;
        public override bool Equals(object obj) => obj is QuarterKey other && Equals(other);
        public override int GetHashCode() => Year * 4 + Quarter;
        public int CompareTo(QuarterKey other) => (Year * 4 + Quarter).CompareTo(other.Year * 4 + other.Quarter);
        public override string ToString() => Label;
    }

    /// <summary>Income statement, cash flow and closing balance for one quarter.</summary>
    public sealed class QuarterReport
    {
        private readonly Dictionary<LedgerCategory, double> _totals = new Dictionary<LedgerCategory, double>();

        public QuarterReport(QuarterKey quarter, double cashStart)
        {
            Quarter = quarter;
            CashStart = cashStart;
        }

        public QuarterKey Quarter { get; }
        public string Label => Quarter.Label;

        /// <summary>True for the quarter in progress.</summary>
        public bool IsOpen { get; internal set; } = true;

        /// <summary>True for quarters before the game started, filled in from rough estimates.</summary>
        public bool IsEstimate { get; internal set; }

        /// <summary>Signed total for a category (revenue positive, costs negative).</summary>
        public double Total(LedgerCategory category) => _totals.TryGetValue(category, out var v) ? v : 0;

        internal void Add(LedgerCategory category, double signedMillions)
        {
            _totals[category] = Total(category) + signedMillions;
        }

        /// <summary>Every category booked this quarter, for saving.</summary>
        internal IEnumerable<KeyValuePair<LedgerCategory, double>> Totals => _totals;

        public double Revenue => SumOf(LedgerKind.Revenue);

        /// <summary>Running costs before depreciation and interest, as a positive number.</summary>
        public double OperatingCosts =>
            -(Total(LedgerCategory.StaffAndFacilities) + Total(LedgerCategory.ExistingBusinessCosts) + Total(LedgerCategory.LaunchCosts)
              + Total(LedgerCategory.SatelliteBuilds) + Total(LedgerCategory.Research));

        public double Depreciation => -Total(LedgerCategory.Depreciation);
        public double Interest => -Total(LedgerCategory.Interest);

        /// <summary>All costs on the income statement, as a positive number.</summary>
        public double TotalCosts => OperatingCosts + Depreciation + Interest;

        public double NetIncome => Revenue - TotalCosts;

        /// <summary>Revenue minus cash costs (depreciation excluded).</summary>
        public double OperatingCashFlow => Revenue - OperatingCosts - Interest;
        public double InvestingCashFlow => SumOf(LedgerKind.Investing);
        public double FinancingCashFlow => SumOf(LedgerKind.Financing);
        public double CashChange => OperatingCashFlow + InvestingCashFlow + FinancingCashFlow;

        public double CashStart { get; internal set; }
        public double CashEnd { get; internal set; }
        public double DebtEnd { get; internal set; }
        public double AssetsEnd { get; internal set; }
        public double NetWorthEnd { get; internal set; }
        public double ValuationEnd { get; internal set; }

        private double SumOf(LedgerKind kind)
        {
            // Always in the same order, so a report read back from a save adds up to the very same number.
            double sum = 0;
            foreach (var category in LedgerCategoryInfo.All)
            {
                if (LedgerCategoryInfo.Kind(category) == kind && _totals.TryGetValue(category, out var v)) sum += v;
            }
            return sum;
        }
    }

    /// <summary>The company's position at the end of a month, for the history charts.</summary>
    public readonly struct MonthPoint
    {
        public MonthPoint(DateTime utc, double cash, double debt, double netWorth, double valuation, bool isEstimate)
        {
            Utc = utc;
            Cash = cash;
            Debt = debt;
            NetWorth = netWorth;
            Valuation = valuation;
            IsEstimate = isEstimate;
        }

        public DateTime Utc { get; }
        public double Cash { get; }
        public double Debt { get; }
        public double NetWorth { get; }
        public double Valuation { get; }
        public bool IsEstimate { get; }
    }
}
