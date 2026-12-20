namespace SpaceCompany.Runtime.UI
{
    public static class Format
    {
        public static string Tonnes(double kg) =>
            kg <= 0 ? "none" : (kg >= 10_000 ? $"{kg / 1000:N1} t" : $"{kg:N0} kg");

        public static string Money(double millions)
        {
            string sign = millions < 0 ? "-" : "";
            double m = System.Math.Abs(millions);
            if (m >= 1_000_000) return $"{sign}${m / 1_000_000:N2}T";
            if (m >= 1000) return $"{sign}${m / 1000:N2}B";
            return $"{sign}${m:N1}M";
        }

        /// <summary>A price that can be well under a million: $750k, $2.40M, $55.0M.</summary>
        public static string Price(double millions)
        {
            double m = System.Math.Abs(millions);
            if (m < 1) return $"{(millions < 0 ? "-" : "")}${m * 1000:N0}k";
            if (m < 10) return $"{(millions < 0 ? "-" : "")}${m:N2}M";
            return Money(millions);
        }

        /// <summary>Short money for chart axes: $250M, $1.2B, $2T.</summary>
        public static string MoneyShort(double millions)
        {
            string sign = millions < 0 ? "-" : "";
            double m = System.Math.Abs(millions);
            if (m >= 1_000_000) return $"{sign}${Trim(m / 1_000_000)}T";
            if (m >= 1000) return $"{sign}${Trim(m / 1000)}B";
            if (m >= 1 || m == 0) return $"{sign}${Trim(m)}M";
            return $"{sign}${m * 1000:0}k";
        }

        /// <summary>A signed change, such as +$12.0M or -$3.1B.</summary>
        public static string Change(double millions) => (millions >= 0 ? "+" : "") + Money(millions);

        public static string Percent(double percent) =>
            percent >= 10 || percent == 0 ? $"{percent:0.#}%" : $"{percent:0.##}%";

        private static string Trim(double v) => v >= 100 ? v.ToString("0") : v >= 10 ? v.ToString("0.#") : v.ToString("0.##");

        public static string Duration(double seconds)
        {
            var t = System.TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours} h {t.Minutes:D2} min";
            return t.TotalMinutes >= 1 ? $"{t.Minutes} min {t.Seconds:D2} s" : $"{t.Seconds} s";
        }

        public static string Km(double metres) => $"{metres / 1000:N0} km";

        /// <summary>A count of people or things: 830, 45k, 1.2M.</summary>
        public static string Count(double n)
        {
            n = System.Math.Max(0, System.Math.Round(n));
            if (n >= 10_000_000) return $"{n / 1_000_000:0.#}M";
            if (n >= 1_000_000) return $"{n / 1_000_000:0.##}M";
            if (n >= 100_000) return $"{n / 1000:0}k";
            if (n >= 10_000) return $"{n / 1000:0.#}k";
            return n.ToString("N0");
        }

        /// <summary>Dollars, for prices customers pay: $110, $2.40.</summary>
        public static string Usd(double dollars) => dollars >= 100 || dollars == System.Math.Round(dollars) ? $"${dollars:N0}" : $"${dollars:0.00}";
    }
}
