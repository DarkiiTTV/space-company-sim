using System;

namespace SpaceCompany.Core.Finance
{
    /// <summary>What a booked amount of money is for.</summary>
    public enum LedgerCategory
    {
        // Revenue
        LaunchServices,
        SatelliteServices,
        /// <summary>Subscribers to the company's own connectivity network.</summary>
        NetworkSubscriptions,
        ContractRevenue,
        /// <summary>Engines sold to other companies.</summary>
        EngineSales,
        /// <summary>Development work for the big programmes (stations, the Moon).</summary>
        ProgrammeRevenue,
        /// <summary>Tickets for the company's crewed flights: tourist hops, orbital trips, station visits.</summary>
        CrewFlights,
        ExistingBusinessRevenue,

        // Costs on the income statement
        StaffAndFacilities,
        ExistingBusinessCosts,
        LaunchCosts,
        /// <summary>Building satellites for clients.</summary>
        SatelliteBuilds,
        /// <summary>Engineering work on the big programmes.</summary>
        ProgrammeWork,
        /// <summary>Running the company's own network: licences, gateways, customer support and user terminals.</summary>
        NetworkOperations,
        Research,
        Depreciation,
        Interest,

        // Investing (cash only)
        CapitalSpending,
        AssetSales,
        /// <summary>Buying other companies (their cash comes back in under the same heading).</summary>
        Acquisitions,

        // Financing (cash only)
        LoanTaken,
        LoanRepaid,
        EquityRaised,
        OwnerSupport,

        // Revenue added later (kept at the end so saved games keep their meaning)
        /// <summary>Servicer work: debris removed, satellites refuelled, towed away or kept alive.</summary>
        InSpaceServices,
        /// <summary>Antenna time rented to other companies' satellites.</summary>
        GroundServices,
    }

    public enum LedgerKind
    {
        Revenue,
        Cost,
        Investing,
        Financing,
    }

    public static class LedgerCategoryInfo
    {
        public static LedgerKind Kind(LedgerCategory category)
        {
            switch (category)
            {
                case LedgerCategory.LaunchServices:
                case LedgerCategory.SatelliteServices:
                case LedgerCategory.NetworkSubscriptions:
                case LedgerCategory.ContractRevenue:
                case LedgerCategory.EngineSales:
                case LedgerCategory.ProgrammeRevenue:
                case LedgerCategory.CrewFlights:
                case LedgerCategory.ExistingBusinessRevenue:
                case LedgerCategory.InSpaceServices:
                case LedgerCategory.GroundServices:
                    return LedgerKind.Revenue;
                case LedgerCategory.CapitalSpending:
                case LedgerCategory.AssetSales:
                case LedgerCategory.Acquisitions:
                    return LedgerKind.Investing;
                case LedgerCategory.LoanTaken:
                case LedgerCategory.LoanRepaid:
                case LedgerCategory.EquityRaised:
                case LedgerCategory.OwnerSupport:
                    return LedgerKind.Financing;
                default:
                    return LedgerKind.Cost;
            }
        }

        /// <summary>Depreciation is a cost on paper only: it lowers profit but no cash leaves the company.</summary>
        public static bool MovesCash(LedgerCategory category) => category != LedgerCategory.Depreciation;

        /// <summary>Whether money of this kind normally comes in (+) rather than goes out (-).</summary>
        public static bool IsInflow(LedgerCategory category)
        {
            switch (category)
            {
                case LedgerCategory.AssetSales:
                case LedgerCategory.LoanTaken:
                case LedgerCategory.EquityRaised:
                case LedgerCategory.OwnerSupport:
                    return true;
                default:
                    return Kind(category) == LedgerKind.Revenue;
            }
        }

        public static string Label(LedgerCategory category)
        {
            switch (category)
            {
                case LedgerCategory.LaunchServices: return "Launch services";
                case LedgerCategory.SatelliteServices: return "Satellite services";
                case LedgerCategory.NetworkSubscriptions: return "Network subscriptions";
                case LedgerCategory.ContractRevenue: return "Contracts";
                case LedgerCategory.EngineSales: return "Engine sales";
                case LedgerCategory.ProgrammeRevenue: return "Programme contracts";
                case LedgerCategory.CrewFlights: return "Crew flights";
                case LedgerCategory.InSpaceServices: return "In-space services";
                case LedgerCategory.GroundServices: return "Ground station services";
                case LedgerCategory.ProgrammeWork: return "Programme work";
                case LedgerCategory.ExistingBusinessRevenue: return "Other business";
                case LedgerCategory.StaffAndFacilities: return "Staff and facilities";
                case LedgerCategory.ExistingBusinessCosts: return "Other business costs";
                case LedgerCategory.LaunchCosts: return "Launch costs";
                case LedgerCategory.SatelliteBuilds: return "Satellite builds";
                case LedgerCategory.NetworkOperations: return "Network operations";
                case LedgerCategory.Research: return "Research and development";
                case LedgerCategory.Depreciation: return "Depreciation";
                case LedgerCategory.Interest: return "Interest";
                case LedgerCategory.CapitalSpending: return "Capital spending";
                case LedgerCategory.AssetSales: return "Asset sales";
                case LedgerCategory.Acquisitions: return "Companies bought";
                case LedgerCategory.LoanTaken: return "Loans taken";
                case LedgerCategory.LoanRepaid: return "Loan repayments";
                case LedgerCategory.EquityRaised: return "Equity raised";
                case LedgerCategory.OwnerSupport: return "Owner funding";
                default: return category.ToString();
            }
        }

        public static readonly LedgerCategory[] All = (LedgerCategory[])Enum.GetValues(typeof(LedgerCategory));
    }

    /// <summary>
    /// One booked amount. <see cref="AmountMillions"/> is signed from the company's point of view:
    /// positive when money comes in, negative when it goes out (or, for depreciation, when value is written off).
    /// </summary>
    public sealed class LedgerEntry
    {
        public LedgerEntry(DateTime utc, LedgerCategory category, double amountMillions, string note)
        {
            Utc = utc;
            Category = category;
            AmountMillions = amountMillions;
            Note = note ?? "";
        }

        public DateTime Utc { get; }
        public LedgerCategory Category { get; }
        public double AmountMillions { get; }
        public string Note { get; }
    }

    /// <summary>A monthly income or cost, such as payroll or an existing business line.</summary>
    public sealed class RecurringItem
    {
        public RecurringItem(string name, LedgerCategory category, double monthlyMillions)
        {
            if (monthlyMillions < 0) throw new ArgumentOutOfRangeException(nameof(monthlyMillions), "Use a positive amount; the category sets the direction.");
            Name = name;
            Category = category;
            MonthlyMillions = monthlyMillions;
        }

        public string Name { get; }
        public LedgerCategory Category { get; }
        /// <summary>Size per month, always positive.</summary>
        public double MonthlyMillions { get; set; }
        /// <summary>Signed monthly cash effect.</summary>
        public double SignedMonthlyMillions => LedgerCategoryInfo.IsInflow(Category) ? MonthlyMillions : -MonthlyMillions;
        public DateTime StartUtc { get; set; } = DateTime.MinValue;
    }
}
