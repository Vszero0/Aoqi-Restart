using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Aoqi.Data
{
    internal static class StrictJson
    {
        internal static FormatException Error(JToken token, string reason, string suffix = "") =>
            new FormatException("$" + (token.Path.StartsWith("[", StringComparison.Ordinal) || token.Path == "" ? "" : ".") + token.Path + suffix + ": " + reason);

        internal static JToken Read(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("$: empty input");
            try
            {
                using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None, MaxDepth = 32 };
                var root = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw new FormatException("$: trailing content");
                CheckSyntax(json);
                return root;
            }
            catch (JsonException error) { throw new FormatException("$: " + error.Message, error); }
        }

        private static void CheckSyntax(string json)
        {
            var tokens = new Regex(@"\G(?:[ \t\r\n]+|[\[\]{}:,]|true|false|null|-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?|""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*"")");
            int offset = 0;
            char previous = ' ';
            foreach (Match token in tokens.Matches(json))
            {
                offset += token.Length;
                char first = json[token.Index];
                if (char.IsWhiteSpace(first)) continue;
                if ((previous == ',' && (first == '}' || first == ']' || first == ',')) ||
                    (first == ':' && previous != '"') || (previous == '[' && first == ',') ||
                    (char.IsDigit(previous) && char.IsDigit(first)))
                    throw new FormatException("$: invalid syntax at " + token.Index);
                previous = first == '-' ? '0' : first;
            }
            if (offset != json.Length) throw new FormatException("$: invalid token at " + offset);
        }

        internal static JObject Object(JToken token, params string[] allowed)
        {
            if (!(token is JObject obj)) throw Error(token, "expected object");
            foreach (var property in obj.Properties())
                if (!allowed.Contains(property.Name)) throw Error(property.Value, "unknown field");
            return obj;
        }

        internal static JToken Field(JToken obj, string name) => obj[name] ?? throw Error(obj, "missing field", "." + name);

        internal static JArray List(JToken token, int min, int max)
        {
            if (!(token is JArray array) || array.Count < min || array.Count > max) throw Error(token, $"expected array of length {min}..{max}");
            return array;
        }

        internal static string Text(JToken token, bool required = true)
        {
            if (token.Type != JTokenType.String || (required && string.IsNullOrWhiteSpace((string)token)))
                throw Error(token, "expected string");
            return (string)token;
        }

        internal static int Number(JToken token, int min = int.MinValue, int max = int.MaxValue)
        {
            if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                || value < min || value > max) throw Error(token, $"expected integer {min}..{max}");
            return value;
        }

        internal static T Choice<T>(JToken token) where T : struct, Enum
        {
            string value = Text(token);
            foreach (string name in Enum.GetNames(typeof(T)))
                if (char.ToLowerInvariant(name[0]) + name.Substring(1) == value) return (T)Enum.Parse(typeof(T), name);
            throw Error(token, "unknown " + typeof(T).Name);
        }
    }
}
