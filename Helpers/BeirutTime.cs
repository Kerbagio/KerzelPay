namespace KerzelPay.Helpers
{
    /// <summary>
    /// Dates are saved in UTC. Pages show them in Beirut time.
    /// </summary>
    public static class BeirutTime
    {
        private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Beirut");

        public static DateTime Now => DateTime.UtcNow.ToBeirut();

        public static DateTime ToBeirut(this DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    }
}
