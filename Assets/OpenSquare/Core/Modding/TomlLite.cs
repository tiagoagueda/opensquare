using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// A small TOML reader, enough for mod manifests: comments, bare and quoted
    /// keys, basic and literal strings, integers, floats, booleans, arrays
    /// (across lines too), one level of [tables] and inline tables, <c>{ kind = "track", x = 1.5 }</c> (#1363; across
    /// lines too). Dotted keys and dates are not supported and are reported as errors; arrays of tables are, one level
    /// deep: <c>[[section]]</c>, then <c>[[section.figures]]</c> under the last section (#673).
    ///
    /// Tables come back as <see cref="Dictionary{TKey,TValue}"/> of string to
    /// object, arrays as <see cref="List{T}"/> of object, integers as long,
    /// floats as double.
    /// </summary>
    public static class TomlLite
    {
        public sealed class ParseException : Exception
        {
            public readonly int Line;

            public ParseException(int line, string message) : base($"line {line}: {message}")
            {
                Line = line;
            }
        }

        /// <summary>How deep arrays and inline tables may nest; deeper is a <see cref="ParseException"/>.</summary>
        public const int MaxDepth = 64;

        public static Dictionary<string, object> Parse(string text)
        {
            var root = new Dictionary<string, object>(StringComparer.Ordinal);
            var reader = new Reader(text ?? string.Empty);
            Dictionary<string, object> current = root;

            while (true)
            {
                reader.SkipWhitespaceAndComments(newlines: true);
                if (reader.AtEnd)
                {
                    break;
                }

                if (reader.Peek == '[')
                {
                    reader.Advance();
                    if (reader.Peek == '[')
                    {
                        // [[name]] and [[name.child]] (the guide's sections and their figures, #673): one level of each.
                        reader.Advance();
                        reader.SkipSpaces();
                        string first = reader.ReadKey(dotEnds: true);
                        string second = null;
                        if (reader.Peek == '.')
                        {
                            reader.Advance();
                            second = reader.ReadKey();
                        }

                        reader.SkipSpaces();
                        reader.Expect(']');
                        reader.Expect(']');
                        reader.EndOfLine();
                        current = OpenArrayTable(reader, root, first, second);
                        continue;
                    }

                    reader.SkipSpaces();
                    string name = reader.ReadKey();
                    reader.SkipSpaces();
                    reader.Expect(']');
                    reader.EndOfLine();
                    if (root.ContainsKey(name))
                    {
                        throw reader.Error($"table [{name}] defined twice");
                    }

                    current = new Dictionary<string, object>(StringComparer.Ordinal);
                    root[name] = current;
                    continue;
                }

                string key = reader.ReadKey();
                reader.SkipSpaces();
                reader.Expect('=');
                reader.SkipSpaces();
                object value = reader.ReadValue();
                reader.EndOfLine();
                if (current.ContainsKey(key))
                {
                    throw reader.Error($"key '{key}' defined twice");
                }

                current[key] = value;
            }

            return root;
        }

        // [[first]] adds a table to the list at root[first]; [[first.second]] adds one to the list
        // `second` of the last table of `first` (or of the table [first]). Returns the new table.
        static Dictionary<string, object> OpenArrayTable(Reader reader, Dictionary<string, object> root, string first, string second)
        {
            var added = new Dictionary<string, object>(StringComparer.Ordinal);
            Dictionary<string, object> owner = root;
            string key = first;
            if (second != null)
            {
                if (!root.TryGetValue(first, out object parent))
                {
                    throw reader.Error($"[[{first}.{second}]] needs [[{first}]] or [{first}] before it");
                }

                if (parent is Dictionary<string, object> table)
                {
                    owner = table;
                }
                else if (parent is List<object> list && list.Count > 0 && list[list.Count - 1] is Dictionary<string, object> last)
                {
                    owner = last;
                }
                else
                {
                    throw reader.Error($"[[{first}.{second}]] needs [[{first}]] or [{first}] before it");
                }

                key = second;
            }

            if (!owner.TryGetValue(key, out object existing))
            {
                owner[key] = new List<object> { added };
            }
            else if (existing is List<object> items && items.All(i => i is Dictionary<string, object>))
            {
                items.Add(added);
            }
            else
            {
                throw reader.Error($"'{key}' is already defined as something other than a list of tables");
            }

            return added;
        }

        sealed class Reader
        {
            readonly string m_Text;
            int m_Pos;
            int m_Line = 1;
            int m_Depth;

            public Reader(string text)
            {
                m_Text = text;
            }

            public bool AtEnd => m_Pos >= m_Text.Length;
            public char Peek => AtEnd ? '\0' : m_Text[m_Pos];

            public ParseException Error(string message) => new ParseException(m_Line, message);

            public void Advance()
            {
                if (Peek == '\n')
                {
                    m_Line++;
                }

                m_Pos++;
            }

            public void Expect(char c)
            {
                if (Peek != c)
                {
                    throw Error($"expected '{c}'");
                }

                Advance();
            }

            public void SkipSpaces()
            {
                while (Peek == ' ' || Peek == '\t')
                {
                    Advance();
                }
            }

            public void SkipWhitespaceAndComments(bool newlines)
            {
                while (!AtEnd)
                {
                    char c = Peek;
                    if (c == ' ' || c == '\t' || (newlines && (c == '\n' || c == '\r')))
                    {
                        Advance();
                    }
                    else if (c == '#')
                    {
                        while (!AtEnd && Peek != '\n')
                        {
                            Advance();
                        }
                    }
                    else
                    {
                        break;
                    }
                }
            }

            public void EndOfLine()
            {
                SkipWhitespaceAndComments(newlines: false);
                if (AtEnd)
                {
                    return;
                }

                if (Peek == '\r')
                {
                    Advance();
                }

                if (Peek != '\n')
                {
                    throw Error($"unexpected '{Peek}' after value");
                }

                Advance();
            }

            public string ReadKey(bool dotEnds = false)
            {
                if (Peek == '"')
                {
                    return ReadBasicString();
                }

                if (Peek == '\'')
                {
                    return ReadLiteralString();
                }

                int start = m_Pos;
                while (!AtEnd && (char.IsLetterOrDigit(Peek) || Peek == '_' || Peek == '-'))
                {
                    Advance();
                }

                if (m_Pos == start)
                {
                    throw Error("expected a key");
                }

                if (Peek == '.' && !dotEnds)
                {
                    throw Error("dotted keys are not supported; quote the key");
                }

                return m_Text.Substring(start, m_Pos - start);
            }

            public object ReadValue()
            {
                char c = Peek;
                if (c == '"')
                {
                    return ReadBasicString();
                }

                if (c == '\'')
                {
                    return ReadLiteralString();
                }

                if (c == '[')
                {
                    return ReadArray();
                }

                if (c == '{')
                {
                    return ReadInlineTable();
                }

                int start = m_Pos;
                while (!AtEnd && Peek != ',' && Peek != ']' && Peek != '}' && Peek != '#' && Peek != '\n' && Peek != '\r' && Peek != ' ' && Peek != '\t')
                {
                    Advance();
                }

                string token = m_Text.Substring(start, m_Pos - start);
                if (token == "true")
                {
                    return true;
                }

                if (token == "false")
                {
                    return false;
                }

                string number = token.Replace("_", string.Empty);
                if (long.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l))
                {
                    return l;
                }

                if (double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
                {
                    return d;
                }

                throw Error(token.Length == 0 ? "expected a value" : $"cannot read value '{token}'");
            }

            List<object> ReadArray()
            {
                // Nested arrays recurse; a hostile manifest with thousands of
                // '[' would overflow the stack, which cannot be caught (#507).
                if (m_Depth >= MaxDepth)
                {
                    throw Error($"arrays nested deeper than {MaxDepth}");
                }

                m_Depth++;
                try
                {
                    return ReadArrayItems();
                }
                finally
                {
                    m_Depth--;
                }
            }

            Dictionary<string, object> ReadInlineTable()
            {
                if (m_Depth >= MaxDepth)
                {
                    throw Error($"inline tables nested deeper than {MaxDepth}");
                }

                m_Depth++;
                Expect('{');
                var table = new Dictionary<string, object>(StringComparer.Ordinal);
                while (true)
                {
                    SkipWhitespaceAndComments(newlines: true);
                    if (Peek == '}')
                    {
                        Advance();
                        m_Depth--;
                        return table;
                    }

                    if (AtEnd)
                    {
                        throw Error("unterminated inline table");
                    }

                    string key = ReadKey();
                    SkipSpaces();
                    Expect('=');
                    SkipSpaces();
                    if (table.ContainsKey(key))
                    {
                        throw Error($"key '{key}' defined twice");
                    }

                    table[key] = ReadValue();
                    SkipWhitespaceAndComments(newlines: true);
                    if (Peek == ',')
                    {
                        Advance();
                    }
                    else if (Peek != '}')
                    {
                        throw Error("expected ',' or '}' in inline table");
                    }
                }
            }

            List<object> ReadArrayItems()
            {
                Expect('[');
                var list = new List<object>();
                while (true)
                {
                    SkipWhitespaceAndComments(newlines: true);
                    if (Peek == ']')
                    {
                        Advance();
                        return list;
                    }

                    if (AtEnd)
                    {
                        throw Error("unterminated array");
                    }

                    list.Add(ReadValue());
                    SkipWhitespaceAndComments(newlines: true);
                    if (Peek == ',')
                    {
                        Advance();
                    }
                    else if (Peek != ']')
                    {
                        throw Error("expected ',' or ']' in array");
                    }
                }
            }

            string ReadLiteralString()
            {
                Expect('\'');
                int start = m_Pos;
                while (!AtEnd && Peek != '\'' && Peek != '\n')
                {
                    Advance();
                }

                if (Peek != '\'')
                {
                    throw Error("unterminated string");
                }

                string s = m_Text.Substring(start, m_Pos - start);
                Advance();
                return s;
            }

            string ReadBasicString()
            {
                Expect('"');
                var sb = new StringBuilder();
                while (true)
                {
                    if (AtEnd || Peek == '\n')
                    {
                        throw Error("unterminated string");
                    }

                    char c = Peek;
                    Advance();
                    if (c == '"')
                    {
                        return sb.ToString();
                    }

                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }

                    char e = Peek;
                    Advance();
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case 'u':
                        {
                            if (m_Pos + 4 > m_Text.Length || !int.TryParse(m_Text.Substring(m_Pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                throw Error("bad \\u escape");
                            }

                            sb.Append((char)code);
                            for (int i = 0; i < 4; i++)
                            {
                                Advance();
                            }

                            break;
                        }
                        default: throw Error($"unknown escape '\\{e}'");
                    }
                }
            }
        }
    }
}
