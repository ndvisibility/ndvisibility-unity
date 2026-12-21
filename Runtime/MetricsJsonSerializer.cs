using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NDVisibility.Metrics
{
    /// <summary>
    /// Dependency-free JSON serializer for NDVisibility ingest payloads.
    /// Unity's JsonUtility does not support Dictionary fields, so this avoids requiring Newtonsoft.Json.
    /// </summary>
    internal static class MetricsJsonSerializer
    {
        public static string SerializeBatch(string gameId, IList<MetricPoint> points)
        {
            var sb = new StringBuilder(256 * points.Count + 64);
            sb.Append("{\"gameId\":");
            AppendEscapedString(sb, gameId);
            sb.Append(",\"metrics\":[");

            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) sb.Append(',');
                AppendPoint(sb, points[i]);
            }

            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendPoint(StringBuilder sb, MetricPoint point)
        {
            sb.Append("{\"id\":");
            AppendEscapedString(sb, point.Id);
            sb.Append(",\"name\":");
            AppendEscapedString(sb, point.Name);
            sb.Append(",\"value\":");
            sb.Append(point.Value.ToString("G17", CultureInfo.InvariantCulture));
            sb.Append(",\"unit\":");
            AppendEscapedString(sb, point.Unit);
            sb.Append(",\"timestamp\":");
            AppendEscapedString(sb, point.Timestamp);

            if (point.Dimensions != null && point.Dimensions.Count > 0)
            {
                sb.Append(",\"dimensions\":{");
                bool first = true;
                foreach (var kv in point.Dimensions)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    AppendEscapedString(sb, kv.Key);
                    sb.Append(':');
                    AppendEscapedString(sb, kv.Value);
                }
                sb.Append('}');
            }

            sb.Append('}');
        }

        private static void AppendEscapedString(StringBuilder sb, string value)
        {
            sb.Append('"');
            if (value != null)
            {
                for (int i = 0; i < value.Length; i++)
                {
                    char c = value[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u");
                                sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
            }
            sb.Append('"');
        }
    }
}
