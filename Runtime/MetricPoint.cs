using System.Collections.Generic;

namespace NDVisibility.Metrics
{
    /// <summary>
    /// Represents a single validated custom metric point queued for ingestion.
    /// </summary>
    public sealed class MetricPoint
    {
        public string Id { get; }
        public string Name { get; }
        public double Value { get; }
        public string Unit { get; }
        public string Timestamp { get; }
        public Dictionary<string, string> Dimensions { get; }

        public MetricPoint(
            string id,
            string name,
            double value,
            string unit,
            string timestamp,
            Dictionary<string, string> dimensions)
        {
            Id = id;
            Name = name;
            Value = value;
            Unit = unit;
            Timestamp = timestamp;
            Dimensions = dimensions;
        }
    }
}
