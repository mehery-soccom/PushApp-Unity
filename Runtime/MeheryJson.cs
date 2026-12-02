using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Mehery.Push
{
    /// <summary>
    /// Small JSON reader and writer. Unity's JsonUtility cannot encode a dictionary,
    /// and event payloads are dictionaries.
    /// </summary>
    public static class MeheryJson
    {
        public static string Encode(object value)
        {
            var builder = new StringBuilder();
            Write(builder, value);
            return builder.ToString();
        }

        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }
            var parser = new Parser(json);
            var value = parser.ReadValue();
            return value;
        }

        public static Dictionary<string, object> AsMap(object value)
        {
            return value as Dictionary<string, object>;
        }

        public static string FindString(object node, string key, int depth = 0)
        {
            if (depth > 12 || node == null)
            {
                return "";
            }
            var map = node as Dictionary<string, object>;
            if (map == null)
            {
                return "";
            }
            object direct;
            if (map.TryGetValue(key, out direct) && direct != null)
            {
                var text = direct.ToString().Trim();
                if (text.Length > 0)
                {
                    return text;
                }
            }
            var nests = new[] { "device", "data", "payload", "meta", "result", "extra", "response", "session" };
            for (var i = 0; i < nests.Length; i++)
            {
                object child;
                if (map.TryGetValue(nests[i], out child))
                {
                    var found = FindString(child, key, depth + 1);
                    if (found.Length > 0)
                    {
                        return found;
                    }
                }
            }
            object results;
            if (map.TryGetValue("results", out results))
            {
                var list = results as IList;
                if (list != null)
                {
                    for (var i = 0; i < list.Count; i++)
                    {
                        var found = FindString(list[i], key, depth + 1);
                        if (found.Length > 0)
                        {
                            return found;
                        }
                    }
                }
            }
            return "";
        }

        static void Write(StringBuilder builder, object value)
        {
            if (value == null)
            {
                builder.Append("null");
                return;
            }
            var text = value as string;
            if (text != null)
            {
                WriteString(builder, text);
                return;
            }
            if (value is bool)
            {
                builder.Append((bool)value ? "true" : "false");
                return;
            }
            if (value is int || value is long)
            {
                builder.Append(System.Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }
            if (value is float)
            {
                builder.Append(((float)value).ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (value is double)
            {
                builder.Append(((double)value).ToString(CultureInfo.InvariantCulture));
                return;
            }
            var map = value as IDictionary;
            if (map != null)
            {
                builder.Append('{');
                var first = true;
                foreach (DictionaryEntry entry in map)
                {
                    if (!first)
                    {
                        builder.Append(',');
                    }
                    first = false;
                    WriteString(builder, entry.Key.ToString());
                    builder.Append(':');
                    Write(builder, entry.Value);
                }
                builder.Append('}');
                return;
            }
            var list = value as IList;
            if (list != null)
            {
                builder.Append('[');
                for (var i = 0; i < list.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }
                    Write(builder, list[i]);
                }
                builder.Append(']');
                return;
            }
            WriteString(builder, value.ToString());
        }

        static void WriteString(StringBuilder builder, string value)
        {
            builder.Append('"');
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < 32)
                        {
                            builder.Append("\\u");
                            builder.Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }
            builder.Append('"');
        }

        sealed class Parser
        {
            readonly string _json;
            int _index;

            public Parser(string json)
            {
                _json = json;
            }

            public object ReadValue()
            {
                Skip();
                if (_index >= _json.Length)
                {
                    return null;
                }
                var c = _json[_index];
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == '"') return ReadString();
                if (c == 't') return ReadLiteral("true", true);
                if (c == 'f') return ReadLiteral("false", false);
                if (c == 'n') return ReadLiteral("null", null);
                return ReadNumber();
            }

            Dictionary<string, object> ReadObject()
            {
                var map = new Dictionary<string, object>();
                _index++;
                Skip();
                if (Peek('}'))
                {
                    _index++;
                    return map;
                }
                while (_index < _json.Length)
                {
                    Skip();
                    var key = ReadString();
                    Skip();
                    if (_index < _json.Length && _json[_index] == ':')
                    {
                        _index++;
                    }
                    map[key] = ReadValue();
                    Skip();
                    if (_index < _json.Length && _json[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    if (_index < _json.Length && _json[_index] == '}')
                    {
                        _index++;
                    }
                    break;
                }
                return map;
            }

            List<object> ReadArray()
            {
                var list = new List<object>();
                _index++;
                Skip();
                if (Peek(']'))
                {
                    _index++;
                    return list;
                }
                while (_index < _json.Length)
                {
                    list.Add(ReadValue());
                    Skip();
                    if (_index < _json.Length && _json[_index] == ',')
                    {
                        _index++;
                        continue;
                    }
                    if (_index < _json.Length && _json[_index] == ']')
                    {
                        _index++;
                    }
                    break;
                }
                return list;
            }

            string ReadString()
            {
                if (_index >= _json.Length || _json[_index] != '"')
                {
                    return "";
                }
                _index++;
                var builder = new StringBuilder();
                while (_index < _json.Length)
                {
                    var c = _json[_index++];
                    if (c == '"')
                    {
                        break;
                    }
                    if (c == '\\' && _index < _json.Length)
                    {
                        var esc = _json[_index++];
                        switch (esc)
                        {
                            case '"':
                            case '\\':
                            case '/':
                                builder.Append(esc);
                                break;
                            case 'b': builder.Append('\b'); break;
                            case 'f': builder.Append('\f'); break;
                            case 'n': builder.Append('\n'); break;
                            case 'r': builder.Append('\r'); break;
                            case 't': builder.Append('\t'); break;
                            case 'u':
                                if (_index + 4 <= _json.Length)
                                {
                                    int code;
                                    if (int.TryParse(_json.Substring(_index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                                    {
                                        builder.Append((char)code);
                                    }
                                    _index += 4;
                                }
                                break;
                            default:
                                builder.Append(esc);
                                break;
                        }
                    }
                    else
                    {
                        builder.Append(c);
                    }
                }
                return builder.ToString();
            }

            object ReadNumber()
            {
                var start = _index;
                while (_index < _json.Length)
                {
                    var c = _json[_index];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                    {
                        _index++;
                        continue;
                    }
                    break;
                }
                var slice = _json.Substring(start, _index - start);
                if (slice.IndexOf('.') >= 0 || slice.IndexOf('e') >= 0 || slice.IndexOf('E') >= 0)
                {
                    double number;
                    double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
                    return number;
                }
                long whole;
                long.TryParse(slice, NumberStyles.Integer, CultureInfo.InvariantCulture, out whole);
                return whole;
            }

            object ReadLiteral(string word, object value)
            {
                if (_json.Substring(_index).StartsWith(word))
                {
                    _index += word.Length;
                }
                return value;
            }

            void Skip()
            {
                while (_index < _json.Length && _json[_index] <= ' ')
                {
                    _index++;
                }
            }

            bool Peek(char c)
            {
                return _index < _json.Length && _json[_index] == c;
            }
        }
    }
}
