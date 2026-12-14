namespace WtDeck
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // A small JSON reader and writer, so the hook starts fast and the helper is one file with no
    // libraries beside it. Objects are JsonObject (keys keep their order), arrays List<Object>,
    // numbers Double, plus String, Boolean and null.
    internal sealed class JsonObject
    {
        private readonly List<String> _keys = new List<String>();
        private readonly Dictionary<String, Object> _values = new Dictionary<String, Object>(StringComparer.Ordinal);

        public IEnumerable<String> Keys => this._keys;

        public Object this[String key]
        {
            get => this._values.TryGetValue(key, out var v) ? v : null;
            set
            {
                if (!this._values.ContainsKey(key))
                {
                    this._keys.Add(key);
                }
                this._values[key] = value;
            }
        }

        public Int32 Count => this._keys.Count;

        public void Remove(String key)
        {
            if (this._values.Remove(key))
            {
                this._keys.Remove(key);
            }
        }

        public String Str(String key) => this[key] as String;

        public JsonObject Obj(String key) => this[key] as JsonObject;

        public List<Object> Arr(String key) => this[key] as List<Object>;

        // jq's `//`: a value that is neither null nor false.
        public static Boolean Truthy(Object v) => v != null && !(v is Boolean b && !b);
    }

    internal static class Json
    {
        public static Object Parse(String text)
        {
            var i = 0;
            var v = Value(text, ref i);
            Space(text, ref i);
            if (i != text.Length)
            {
                throw new FormatException("unexpected text after JSON value");
            }
            return v;
        }

        private static void Space(String s, ref Int32 i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r' || s[i] == '﻿'))
            {
                i++;
            }
        }

        private static Object Value(String s, ref Int32 i)
        {
            Space(s, ref i);
            if (i >= s.Length)
            {
                throw new FormatException("unexpected end of JSON");
            }
            switch (s[i])
            {
                case '{':
                    {
                        var o = new JsonObject();
                        i++;
                        Space(s, ref i);
                        if (i < s.Length && s[i] == '}')
                        {
                            i++;
                            return o;
                        }
                        while (true)
                        {
                            Space(s, ref i);
                            var key = Text(s, ref i);
                            Space(s, ref i);
                            Expect(s, ref i, ':');
                            o[key] = Value(s, ref i);
                            Space(s, ref i);
                            if (i < s.Length && s[i] == ',')
                            {
                                i++;
                                continue;
                            }
                            Expect(s, ref i, '}');
                            return o;
                        }
                    }
                case '[':
                    {
                        var a = new List<Object>();
                        i++;
                        Space(s, ref i);
                        if (i < s.Length && s[i] == ']')
                        {
                            i++;
                            return a;
                        }
                        while (true)
                        {
                            a.Add(Value(s, ref i));
                            Space(s, ref i);
                            if (i < s.Length && s[i] == ',')
                            {
                                i++;
                                continue;
                            }
                            Expect(s, ref i, ']');
                            return a;
                        }
                    }
                case '"':
                    return Text(s, ref i);
                case 't':
                    Word(s, ref i, "true");
                    return true;
                case 'f':
                    Word(s, ref i, "false");
                    return false;
                case 'n':
                    Word(s, ref i, "null");
                    return null;
                default:
                    {
                        var start = i;
                        while (i < s.Length && (Char.IsDigit(s[i]) || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E'))
                        {
                            i++;
                        }
                        if (i == start)
                        {
                            throw new FormatException($"unexpected character '{s[i]}' in JSON");
                        }
                        return Double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
                    }
            }
        }

        private static void Expect(String s, ref Int32 i, Char c)
        {
            if (i >= s.Length || s[i] != c)
            {
                throw new FormatException($"expected '{c}' in JSON");
            }
            i++;
        }

        private static void Word(String s, ref Int32 i, String word)
        {
            if (String.CompareOrdinal(s, i, word, 0, word.Length) != 0)
            {
                throw new FormatException("bad literal in JSON");
            }
            i += word.Length;
        }

        private static String Text(String s, ref Int32 i)
        {
            Expect(s, ref i, '"');
            StringBuilder sb = null;
            var start = i;
            while (true)
            {
                if (i >= s.Length)
                {
                    throw new FormatException("unterminated string in JSON");
                }
                var c = s[i];
                if (c == '"')
                {
                    var tail = s.Substring(start, i - start);
                    i++;
                    return sb == null ? tail : sb.Append(tail).ToString();
                }
                if (c != '\\')
                {
                    i++;
                    continue;
                }
                sb ??= new StringBuilder();
                sb.Append(s, start, i - start);
                i++;
                if (i >= s.Length)
                {
                    throw new FormatException("unterminated escape in JSON");
                }
                switch (s[i])
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 >= s.Length)
                        {
                            throw new FormatException("bad \\u escape in JSON");
                        }
                        sb.Append((Char)UInt16.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: sb.Append(s[i]); break;     // \" \\ \/
                }
                i++;
                start = i;
            }
        }

        // Compact on one line, or (pretty) indented by two spaces the way settings files are kept.
        public static String Write(Object value, Boolean pretty = false)
        {
            var sb = new StringBuilder();
            Write(sb, value, pretty ? 0 : -1);
            return sb.ToString();
        }

        private static void Line(StringBuilder sb, Int32 depth)
        {
            if (depth >= 0)
            {
                sb.Append('\n').Append(' ', depth * 2);
            }
        }

        private static void Write(StringBuilder sb, Object v, Int32 depth)
        {
            var inner = depth < 0 ? -1 : depth + 1;
            switch (v)
            {
                case null:
                    sb.Append("null");
                    break;
                case String s:
                    Quote(sb, s);
                    break;
                case Boolean b:
                    sb.Append(b ? "true" : "false");
                    break;
                case JsonObject o:
                    {
                        sb.Append('{');
                        var first = true;
                        foreach (var k in o.Keys)
                        {
                            if (!first)
                            {
                                sb.Append(',');
                            }
                            first = false;
                            Line(sb, inner);
                            Quote(sb, k);
                            sb.Append(depth < 0 ? ":" : ": ");
                            Write(sb, o[k], inner);
                        }
                        if (!first)
                        {
                            Line(sb, depth);
                        }
                        sb.Append('}');
                        break;
                    }
                case List<Object> a:
                    {
                        sb.Append('[');
                        for (var n = 0; n < a.Count; n++)
                        {
                            if (n > 0)
                            {
                                sb.Append(',');
                            }
                            Line(sb, inner);
                            Write(sb, a[n], inner);
                        }
                        if (a.Count > 0)
                        {
                            Line(sb, depth);
                        }
                        sb.Append(']');
                        break;
                    }
                case Double d:
                    if (Double.IsNaN(d) || Double.IsInfinity(d))
                    {
                        sb.Append("null");
                    }
                    else if (d == Math.Floor(d) && Math.Abs(d) < 9e15)
                    {
                        sb.Append(((Int64)d).ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                    }
                    break;
                case Int32 n32:
                    sb.Append(n32.ToString(CultureInfo.InvariantCulture));
                    break;
                case Int64 n64:
                    sb.Append(n64.ToString(CultureInfo.InvariantCulture));
                    break;
                case UInt32 u32:
                    sb.Append(u32.ToString(CultureInfo.InvariantCulture));
                    break;
                default:
                    Quote(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
                    break;
            }
        }

        private static void Quote(StringBuilder sb, String s)
        {
            sb.Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ')
                        {
                            sb.Append("\\u").Append(((Int32)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
