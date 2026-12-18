using System;
using System.Collections.Generic;

namespace SpaceCompany.Core.Finance
{
    /// <summary>An asset a company owns on day one.</summary>
    public sealed class StartingAsset
    {
        public StartingAsset(string name, AssetKind kind, double bookValueMillions, double remainingLifeYears)
        {
            Name = name;
            Kind = kind;
            BookValueMillions = bookValueMillions;
            RemainingLifeYears = remainingLifeYears;
        }

        public string Name { get; }
        public AssetKind Kind { get; }
        public double BookValueMillions { get; }
        public double RemainingLifeYears { get; }
    }

    /// <summary>A loan a company owes on day one.</summary>
    public sealed class StartingLoan
    {
        public StartingLoan(string lender, double balanceMillions, double annualRatePercent, int termQuarters)
        {
            Lender = lender;
            BalanceMillions = balanceMillions;
            AnnualRatePercent = annualRatePercent;
            TermQuarters = termQuarters;
        }

        public string Lender { get; }
        public double BalanceMillions { get; }
        public double AnnualRatePercent { get; }
        public int TermQuarters { get; }
    }

    /// <summary>Everything needed to open a company's books on day one.</summary>
    public sealed class FinancialStart
    {
        public double CashMillions { get; set; }
        public double MarketPremiumMillions { get; set; }
        public bool IsPublic { get; set; }
        public List<RecurringItem> Recurring { get; } = new List<RecurringItem>();
        public List<StartingAsset> Assets { get; } = new List<StartingAsset>();
        public List<StartingLoan> Loans { get; } = new List<StartingLoan>();
        public List<Shareholder> CapTable { get; } = new List<Shareholder>();

        /// <summary>Quarters of estimated history before day one (0 for a brand-new company).</summary>
        public int HistoryQuarters { get; set; }

        /// <summary>How much revenue and costs grew each quarter in that history (1.1 = 10%).</summary>
        public double HistoryGrowthPerQuarter { get; set; } = 1;

        public double MonthlyRevenue
        {
            get
            {
                double sum = 0;
                foreach (var r in Recurring)
                {
                    if (LedgerCategoryInfo.Kind(r.Category) == LedgerKind.Revenue) sum += r.MonthlyMillions;
                }
                return sum;
            }
        }

        public double MonthlyCosts
        {
            get
            {
                double sum = 0;
                foreach (var r in Recurring)
                {
                    if (LedgerCategoryInfo.Kind(r.Category) == LedgerKind.Cost) sum += r.MonthlyMillions;
                }
                return sum;
            }
        }

        public double DebtMillions
        {
            get
            {
                double sum = 0;
                foreach (var l in Loans) sum += l.BalanceMillions;
                return sum;
            }
        }

        public CompanyFinances Create(DateTime startUtc, int seed = 1)
        {
            var books = new CompanyFinances(startUtc, CashMillions, seed)
            {
                IsPublic = IsPublic,
                MarketPremiumMillions = MarketPremiumMillions,
            };
            foreach (var a in Assets)
            {
                books.AddExistingAsset(new CompanyAsset(a.Name, a.Kind, startUtc, a.BookValueMillions, a.RemainingLifeYears));
            }
            foreach (var l in Loans)
            {
                books.AddExistingLoan(new Loan(l.Lender, l.BalanceMillions, l.AnnualRatePercent, l.TermQuarters, startUtc));
            }
            foreach (var r in Recurring)
            {
                books.AddRecurring(new RecurringItem(r.Name, r.Category, r.MonthlyMillions));
            }
            if (CapTable.Count > 0)
            {
                var holders = new List<Shareholder>();
                foreach (var h in CapTable) holders.Add(new Shareholder(h.Name, h.Percent, h.IsPlayer));
                books.SetCapTable(holders);
            }
            books.AddEstimatedHistory(HistoryQuarters, HistoryGrowthPerQuarter);
            books.MarkStart();
            return books;
        }
    }
}
