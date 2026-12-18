using System;

namespace SpaceCompany.Core.Finance
{
    /// <summary>Credit rating letters, best first. Better ratings borrow cheaper.</summary>
    public enum CreditRating
    {
        AA,
        A,
        BBB,
        BB,
        B,
        CCC,
    }

    public static class CreditRatingInfo
    {
        /// <summary>Base yearly interest rate in percent for a rating.</summary>
        public static double AnnualRatePercent(CreditRating rating)
        {
            switch (rating)
            {
                case CreditRating.AA: return 4.5;
                case CreditRating.A: return 5.5;
                case CreditRating.BBB: return 7;
                case CreditRating.BB: return 9;
                case CreditRating.B: return 12;
                default: return 16;
            }
        }

        public static string Describe(CreditRating rating)
        {
            switch (rating)
            {
                case CreditRating.AA: return "Very strong";
                case CreditRating.A: return "Strong";
                case CreditRating.BBB: return "Adequate";
                case CreditRating.BB: return "Speculative";
                case CreditRating.B: return "Highly speculative";
                default: return "Near default";
            }
        }

        public static bool IsInvestmentGrade(CreditRating rating) => rating <= CreditRating.BBB;
    }

    /// <summary>A loan paid back in equal quarterly instalments of interest plus principal.</summary>
    public sealed class Loan
    {
        public Loan(string lender, double principalMillions, double annualRatePercent, int termQuarters, DateTime takenUtc)
        {
            if (principalMillions <= 0) throw new ArgumentOutOfRangeException(nameof(principalMillions));
            if (termQuarters <= 0) throw new ArgumentOutOfRangeException(nameof(termQuarters));
            Lender = lender;
            PrincipalMillions = principalMillions;
            BalanceMillions = principalMillions;
            AnnualRatePercent = annualRatePercent;
            TermQuarters = termQuarters;
            TakenUtc = takenUtc;
            QuarterlyPaymentMillions = Instalment(principalMillions, annualRatePercent, termQuarters);
        }

        public string Lender { get; }
        public double PrincipalMillions { get; }
        public double BalanceMillions { get; internal set; }
        public double AnnualRatePercent { get; }
        public int TermQuarters { get; }
        public int QuartersPaid { get; internal set; }
        public DateTime TakenUtc { get; }
        public double QuarterlyPaymentMillions { get; }
        public int QuartersLeft => System.Math.Max(0, TermQuarters - QuartersPaid);
        public bool IsPaidOff => BalanceMillions <= 1e-9;

        /// <summary>Equal quarterly payment that clears <paramref name="principal"/> over the term.</summary>
        public static double Instalment(double principal, double annualRatePercent, int termQuarters)
        {
            double r = annualRatePercent / 100 / 4;
            if (r <= 0) return principal / termQuarters;
            return principal * r / (1 - System.Math.Pow(1 + r, -termQuarters));
        }
    }

    /// <summary>A loan a lender is willing to give right now.</summary>
    public sealed class LoanOffer
    {
        public LoanOffer(string lender, double amountMillions, double annualRatePercent, int termQuarters, CreditRating ratingAfter)
        {
            Lender = lender;
            AmountMillions = amountMillions;
            AnnualRatePercent = annualRatePercent;
            TermQuarters = termQuarters;
            RatingAfter = ratingAfter;
        }

        public string Lender { get; }
        public double AmountMillions { get; }
        public double AnnualRatePercent { get; }
        public int TermQuarters { get; }
        /// <summary>The company's rating once this loan is on the books.</summary>
        public CreditRating RatingAfter { get; }
        public double QuarterlyPaymentMillions => Loan.Instalment(AmountMillions, AnnualRatePercent, TermQuarters);
        public double TotalInterestMillions => QuarterlyPaymentMillions * TermQuarters - AmountMillions;
    }
}
