using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SpaceCompany.Core.Save
{
    public enum JsonKind
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object,
    }

    /// <summary>
    /// A small JSON tree for save files: build it with the Set/Add helpers, write it with <see cref="ToString"/>,
    /// read it back with <see cref="Parse"/>. Reading is forgiving: a missing key or a wrong type gives the fallback.
    /// </summary>
    public sealed class Json
    {
        public static readonly Json Null = new Json(JsonKind.Null);

        private readonly List<Json> _items;
        private readonly List<KeyValuePair<string, Json>> _fields;
        private readonly Dictionary<string, Json> _byKey;
        private readonly bool _bool;
        private readonly double _number;
        private readonly string _string;

        private Json(JsonKind kind)
        {
            Kind = kind;
            if (kind == JsonKind.Array) _items = new List<Json>();
            if (kind == JsonKind.Object)
            {
                _fields = new List<KeyValuePair<string, Json>>();
                _byKey = new Dictionary<string, Json>();
            }
        }

        private Json(bool value) : this(JsonKind.Bool) => _bool = value;
        private Json(double value) : this(JsonKind.Number) => _number = value;
        private Json(string value) : this(JsonKind.String) => _string = value;

        public JsonKind Kind { get; }

        public static Json Object() => new Json(JsonKind.Object);
        public static Json Array() => new Json(JsonKind.Array);
        public static Json Of(string value) => value == null ? Null : new Json(value);
        public static Json Of(bool value) => new Json(value);

        /// <summary>Numbers that JSON can't hold (infinity, NaN) are written as strings and read back.</summary>
        public static Json Of(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? new Json(value.ToString(CultureInfo.InvariantCulture)) : new Json(value);

        public static Json Of(DateTime value) => new Json(DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("o", CultureInfo.InvariantCulture));
        public static Json Of(DateTime? value) => value.HasValue ? Of(value.Value) : Null;

        // ----- Building --------------------------------------------------------------------------------

        public Json Set(string key, Json value)
        {
            if (Kind != JsonKind.Object) throw new InvalidOperationException("Not a JSON object.");
            value = value ?? Null;
            if (_byKey.ContainsKey(key))
            {
                int i = _fields.FindIndex(f => f.Key == key);
                _fields[i] = new KeyValuePair<string, Json>(key, value);
            }
            else
            {
                _fields.Add(new KeyValuePair<string, Json>(key, value));
            }
            _byKey[key] = value;
            return this;
        }

        public Json Set(string key, string value) => Set(key, Of(value));
        public Json Set(string key, double value) => Set(key, Of(value));
        public Json Set(string key, bool value) => Set(key, Of(value));
        public Json Set(string key, DateTime value) => Set(key, Of(value));
        public Json Set(string key, DateTime? value) => Set(key, Of(value));
        public Json Set(string key, double? value) => Set(key, value.HasValue ? Of(value.Value) : Null);

        public Json Add(Json item)
        {
            if (Kind != JsonKind.Array) throw new InvalidOperationException("Not a JSON array.");
            _items.Add(item ?? Null);
            return this;
        }

        public Json Add(string value) => Add(Of(value));

        // ----- Reading ---------------------------------------------------------------------------------

        /// <summary>A field of an object, or <see cref="Null"/> if there is none.</summary>
        public Json this[string key] => Kind == JsonKind.Object && _byKey.TryGetValue(key, out var v) ? v : Null;

        public Json this[int index] => Kind == JsonKind.Array && index >= 0 && index < _items.Count ? _items[index] : Null;

        public bool Has(string key) => Kind == JsonKind.Object && _byKey.ContainsKey(key) && _byKey[key].Kind != JsonKind.Null;

        public int Count => Kind == JsonKind.Array ? _items.Count : Kind == JsonKind.Object ? _fields.Count : 0;

        /// <summary>The items of an array (nothing for anything else).</summary>
        public IEnumerable<Json> Items => Kind == JsonKind.Array ? (IEnumerable<Json>)_items : System.Array.Empty<Json>();

        public bool IsNull => Kind == JsonKind.Null;

        public string AsString(string fallback = null) =>
            Kind == JsonKind.String ? _string : Kind == JsonKind.Number ? NumberText(_number) : fallback;

        public double AsDouble(double fallback = 0)
        {
            if (Kind == JsonKind.Number) return _number;
            if (Kind == JsonKind.String && double.TryParse(_string, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return d;
            return fallback;
        }

        public double? AsNullableDouble() => Kind == JsonKind.Null ? (double?)null : AsDouble();

        public int AsInt(int fallback = 0) => Kind == JsonKind.Number ? (int)System.Math.Round(_number) : fallback;

        public bool AsBool(bool fallback = false) => Kind == JsonKind.Bool ? _bool : fallback;

        public DateTime AsDate(DateTime fallback = default)
        {
            if (Kind != JsonKind.String) return fallback;
            return DateTime.TryParse(_string, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var t)
                ? DateTime.SpecifyKind(t, DateTimeKind.Utc)
                : fallback;
        }

        public DateTime? AsNullableDate() => Kind == JsonKind.String ? AsDate() : (DateTime?)null;

        /// <summary>An enum stored by name; the fallback if the name is unknown (an older or newer save).</summary>
        public T AsEnum<T>(T fallback) where T : struct =>
            Kind == JsonKind.String && Enum.TryParse(_string, out T value) ? value : fallback;

        // ----- Writing ---------------------------------------------------------------------------------

        public override string ToString()
        {
            var sb = new StringBuilder();
            Write(sb, 0);
            return sb.ToString();
        }

        private void Write(StringBuilder sb, int indent)
        {
            switch (Kind)
            {
                case JsonKind.Null: sb.Append("null"); break;
                case JsonKind.Bool: sb.Append(_bool ? "true" : "false"); break;
                case JsonKind.Number: sb.Append(NumberText(_number)); break;
                case JsonKind.String: WriteString(sb, _string); break;
                case JsonKind.Array:
                    if (_items.Count == 0)
                    {
                        sb.Append("[]");
                        break;
                    }
                    // Arrays of plain values stay on one line; arrays of objects get one item per line.
                    bool flat = _items.TrueForAll(i => i.Kind != JsonKind.Object && i.Kind != JsonKind.Array);
                    sb.Append('[');
                    for (int i = 0; i < _items.Count; i++)
                    {
                        if (i > 0) sb.Append(flat ? ", " : ",");
                        if (!flat) NewLine(sb, indent + 1);
                        _items[i].Write(sb, indent + 1);
                    }
                    if (!flat) NewLine(sb, indent);
                    sb.Append(']');
                    break;
                case JsonKind.Object:
                    if (_fields.Count == 0)
                    {
                        sb.Append("{}");
                        break;
                    }
                    sb.Append('{');
                    for (int i = 0; i < _fields.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        NewLine(sb, indent + 1);
                        WriteString(sb, _fields[i].Key);
                        sb.Append(": ");
                        _fields[i].Value.Write(sb, indent + 1);
                    }
                    NewLine(sb, indent);
                    sb.Append('}');
                    break;
            }
        }

        /// <summary>The shortest text that reads back as exactly the same number (some runtimes' "R" doesn't, so check).</summary>
        private static string NumberText(double d)
        {
            string text = d.ToString("R", CultureInfo.InvariantCulture);
            return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) == d ? text : d.ToString("G17", CultureInfo.InvariantCulture);
        }

        private static void NewLine(StringBuilder sb, int indent)
        {
            sb.Append('\n');
            sb.Append(' ', indent * 2);
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ----- Parsing ---------------------------------------------------------------------------------

        /// <summary>Reads JSON text. Throws <see cref="FormatException"/> if it isn't valid JSON.</summary>
        public static Json Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            int pos = 0;
            var value = ParseValue(text, ref pos);
            SkipSpace(text, ref pos);
            if (pos != text.Length) throw Error(text, pos, "Unexpected text after the end");
            return value;
        }

        private static Json ParseValue(string s, ref int pos)
        {
            SkipSpace(s, ref pos);
            if (pos >= s.Length) throw Error(s, pos, "Unexpected end");
            char c = s[pos];
            switch (c)
            {
                case '{': return ParseObject(s, ref pos);
                case '[': return ParseArray(s, ref pos);
                case '"': return new Json(ParseString(s, ref pos));
                case 't': Expect(s, ref pos, "true"); return new Json(true);
                case 'f': Expect(s, ref pos, "false"); return new Json(false);
                case 'n': Expect(s, ref pos, "null"); return Null;
                default:
                    if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber(s, ref pos);
                    throw Error(s, pos, $"Unexpected '{c}'");
            }
        }

        private static Json ParseObject(string s, ref int pos)
        {
            var obj = Object();
            pos++; // {
            SkipSpace(s, ref pos);
            if (pos < s.Length && s[pos] == '}')
            {
                pos++;
                return obj;
            }
            while (true)
            {
                SkipSpace(s, ref pos);
                if (pos >= s.Length || s[pos] != '"') throw Error(s, pos, "Expected a key");
                string key = ParseString(s, ref pos);
                SkipSpace(s, ref pos);
                if (pos >= s.Length || s[pos] != ':') throw Error(s, pos, "Expected ':'");
                pos++;
                obj.Set(key, ParseValue(s, ref pos));
                SkipSpace(s, ref pos);
                if (pos >= s.Length) throw Error(s, pos, "Unexpected end");
                if (s[pos] == ',')
                {
                    pos++;
                    continue;
                }
                if (s[pos] == '}')
                {
                    pos++;
                    return obj;
                }
                throw Error(s, pos, "Expected ',' or '}'");
            }
        }

        private static Json ParseArray(string s, ref int pos)
        {
            var array = Array();
            pos++; // [
            SkipSpace(s, ref pos);
            if (pos < s.Length && s[pos] == ']')
            {
                pos++;
                return array;
            }
            while (true)
            {
                array.Add(ParseValue(s, ref pos));
                SkipSpace(s, ref pos);
                if (pos >= s.Length) throw Error(s, pos, "Unexpected end");
                if (s[pos] == ',')
                {
                    pos++;
                    continue;
                }
                if (s[pos] == ']')
                {
                    pos++;
                    return array;
                }
                throw Error(s, pos, "Expected ',' or ']'");
            }
        }

        private static string ParseString(string s, ref int pos)
        {
            pos++; // opening quote
            var sb = new StringBuilder();
            while (pos < s.Length)
            {
                char c = s[pos++];
                if (c == '"') return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (pos >= s.Length) break;
                char e = s[pos++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (pos + 4 > s.Length) throw Error(s, pos, "Bad \\u escape");
                        sb.Append((char)int.Parse(s.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        pos += 4;
                        break;
                    default: throw Error(s, pos - 1, $"Bad escape '\\{e}'");
                }
            }
            throw Error(s, pos, "Unterminated string");
        }

        private static Json ParseNumber(string s, ref int pos)
        {
            int start = pos;
            while (pos < s.Length && "+-0123456789.eE".IndexOf(s[pos]) >= 0) pos++;
            if (!double.TryParse(s.Substring(start, pos - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                throw Error(s, start, "Bad number");
            return new Json(d);
        }

        private static void Expect(string s, ref int pos, string word)
        {
            if (string.CompareOrdinal(s, pos, word, 0, word.Length) != 0) throw Error(s, pos, $"Expected '{word}'");
            pos += word.Length;
        }

        private static void SkipSpace(string s, ref int pos)
        {
            while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
        }

        private static FormatException Error(string s, int pos, string what) => new FormatException($"{what} at character {pos} of the save file.");
    }
}
