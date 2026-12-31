using System.Collections.Generic;
using System.Text;

namespace Cloudfort.Top
{
    /// <summary>
    /// JsonUtility cannot leave a field out, so request bodies with optional
    /// members are written here instead. Only the fields the caller actually
    /// supplied end up in the payload.
    /// </summary>
    internal static class TopPayload
    {
        internal static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            builder.Append("\\u").Append(((int) c).ToString("x4"));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }
            return builder.ToString();
        }

        /// <summary>A text member, or null (left out) when there is no value.</summary>
        internal static string String(string name, string value)
        {
            return value == null ? null : "\"" + name + "\":\"" + Escape(value) + "\"";
        }

        internal static string Number(string name, double value)
        {
            return "\"" + name + "\":" + value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static string Bool(string name, bool value)
        {
            return "\"" + name + "\":" + (value ? "true" : "false");
        }

        internal static string Array(string name, IEnumerable<string> values)
        {
            var builder = new StringBuilder("\"").Append(name).Append("\":[");
            bool first = true;
            foreach (var value in values)
            {
                if (!first)
                {
                    builder.Append(',');
                }
                first = false;
                builder.Append('"').Append(Escape(value)).Append('"');
            }
            builder.Append(']');
            return builder.ToString();
        }

        /// <summary>Joins parts into a JSON object, skipping null entries.</summary>
        internal static string Object(params string[] parts)
        {
            var builder = new StringBuilder("{");
            bool first = true;
            foreach (var part in parts)
            {
                if (part == null)
                {
                    continue;
                }
                if (!first)
                {
                    builder.Append(',');
                }
                first = false;
                builder.Append(part);
            }
            builder.Append('}');
            return builder.ToString();
        }
    }
}
