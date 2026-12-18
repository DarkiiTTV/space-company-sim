namespace SpaceCompany.Runtime.UI
{
    public static class Format
    {
        public static string Tonnes(double kg) =>
            kg <= 0 ? "none" : (kg >= 10_000 ? $"{kg / 1000:N1} t" : $"{kg:N0} kg");

        public static string Money(double millions) =>
            System.Math.Abs(millions) >= 1000 ? $"${millions / 1000:N2}B" : $"${millions:N1}M";

        public static string Duration(double seconds)
        {
            var t = System.TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours} h {t.Minutes:D2} min";
            return t.TotalMinutes >= 1 ? $"{t.Minutes} min {t.Seconds:D2} s" : $"{t.Seconds} s";
        }

        public static string Km(double metres) => $"{metres / 1000:N0} km";
    }
}
