namespace SpaceCompany.Core.Finance
{
    /// <summary>A line in the cap table: who owns what share of the company.</summary>
    public sealed class Shareholder
    {
        public Shareholder(string name, double percent, bool isPlayer = false)
        {
            Name = name;
            Percent = percent;
            IsPlayer = isPlayer;
        }

        public string Name { get; }
        public double Percent { get; internal set; }
        /// <summary>The player's own stake (founders and management).</summary>
        public bool IsPlayer { get; }
    }

    /// <summary>An investor offering cash for new shares.</summary>
    public sealed class EquityOffer
    {
        public EquityOffer(string investor, double percent, double amountMillions, double preMoneyValuationMillions)
        {
            Investor = investor;
            Percent = percent;
            AmountMillions = amountMillions;
            PreMoneyValuationMillions = preMoneyValuationMillions;
        }

        public string Investor { get; }
        /// <summary>Share of the company the investor ends up with, in percent.</summary>
        public double Percent { get; }
        public double AmountMillions { get; }
        public double PreMoneyValuationMillions { get; }
        public double PostMoneyValuationMillions => PreMoneyValuationMillions + AmountMillions;
    }
}
