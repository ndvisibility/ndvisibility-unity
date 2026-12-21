using System.Collections.Generic;

namespace NDVisibility.Metrics
{
    /// <summary>
    /// Supported metric units accepted by the NDVisibility Custom Metrics API.
    /// The first unit recorded for a metric name is locked in by the API.
    /// </summary>
    public static class MetricUnit
    {
        public const string Count = "count";
        public const string Percent = "percent";
        public const string Seconds = "seconds";
        public const string Milliseconds = "milliseconds";
        public const string Bytes = "bytes";
        public const string Usd = "usd";
        public const string Eur = "eur";
        public const string Gbp = "gbp";
        public const string None = "none";

        private static readonly HashSet<string> ValidUnits = new HashSet<string>
        {
            Count,
            Percent,
            Seconds,
            Milliseconds,
            Bytes,
            Usd,
            Eur,
            Gbp,
            None,
        };

        public static bool IsValid(string unit)
        {
            return !string.IsNullOrEmpty(unit) && ValidUnits.Contains(unit);
        }
    }
}
