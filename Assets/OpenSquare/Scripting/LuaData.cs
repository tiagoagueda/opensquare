using System;
using System.Collections.Generic;
using Lua;
using OpenSquare.Core.Politics;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Turns a Lua table that holds only data into plain .NET values for
    /// <see cref="DataTable"/>: strings, numbers (double), booleans, lists and
    /// nested tables. Functions are refused, so what it returns never calls
    /// back into a script. Uses nothing but the interpreter, so plain .NET
    /// tests can load the shipped scripts with it.
    ///
    /// The conversion runs after the script, outside its budget, so it has
    /// its own (#1064): at most <see cref="MaxValues"/> values per file, a
    /// table counted each time it is reached, since a table a script lists
    /// twice at each of 30 levels would otherwise be copied 2^30 times. The
    /// place named in a message is built only for the message, with long
    /// keys cut short.
    /// </summary>
    public static class LuaData
    {
        const int MaxDepth = 32;

        /// <summary>The most values one file's returned table may give the C# readers (<see cref="ToTable"/>, <see cref="ToTree"/>, LuaTableReader).</summary>
        public const int MaxValues = 100_000;

        /// <summary>A key as messages show it: at most 64 characters.</summary>
        public static string Clip(string key) => key.Length <= 64 ? key : key.Substring(0, 61) + "...";

        /// <summary>Where a value sits, built into text only for a message.</summary>
        sealed class Place
        {
            readonly Place m_Parent;
            readonly string m_Root;
            readonly string m_Key;
            readonly int m_Index;

            public Place(string root) => m_Root = root;

            Place(Place parent, string key, int index)
            {
                m_Parent = parent;
                m_Key = key;
                m_Index = index;
            }

            public Place Key(string key) => new Place(this, key, 0);

            public Place Index(int index) => new Place(this, null, index);

            public override string ToString()
            {
                if (m_Parent == null) return m_Root;
                string parent = m_Parent.ToString();
                return m_Key != null ? $"{parent}: {Clip(m_Key)}" : $"{parent}[{m_Index}]";
            }
        }

        /// <summary>One conversion's count of values, and the error it throws past <see cref="MaxValues"/>.</summary>
        sealed class Walk
        {
            readonly Func<string, Exception> m_Error;
            int m_Left;

            public Walk(int limit, Func<string, Exception> error)
            {
                m_Left = limit;
                m_Error = error;
            }

            public Exception Error(Place where, string message) => m_Error($"{where}: {message}");

            public void Take(Place where)
            {
                if (--m_Left < 0)
                {
                    throw Error(where, $"holds more than {MaxValues} values (a table reached from several places counts each time)");
                }
            }
        }

        /// <summary>The table as a <see cref="DataTable"/>; <paramref name="where"/> names it in messages.</summary>
        public static DataTable ToTable(LuaTable table, string where) => ToTable(table, where, MaxValues);

        /// <summary>As <see cref="ToTable(LuaTable, string)"/>, with at most <paramref name="maxValues"/> values.</summary>
        public static DataTable ToTable(LuaTable table, string where, int maxValues)
        {
            var walk = new Walk(maxValues, message => new GovernanceException(message));
            object value = Convert(table, new Place(where), 0, walk);
            return value is IReadOnlyDictionary<string, object> map
                ? new DataTable(map, where)
                : throw new GovernanceException($"{where}: must be a table with named entries, not a list");
        }

        static object Convert(LuaValue v, Place where, int depth, Walk walk)
        {
            walk.Take(where);
            switch (v.Type)
            {
                case LuaValueType.Nil:
                    return null;
                case LuaValueType.Boolean when v.TryRead(out bool b):
                    return b;
                case LuaValueType.Number when v.TryRead(out double d):
                    return d;
                case LuaValueType.String when v.TryRead(out string s):
                    return s;
                case LuaValueType.Table when v.TryRead(out LuaTable t):
                    if (depth >= MaxDepth)
                    {
                        throw walk.Error(where, "tables nest too deep");
                    }

                    return ConvertTable(t, where, depth + 1, walk);
                default:
                    throw walk.Error(where, $"only text, numbers, true/false and tables are allowed here, not {v.Type.ToString().ToLowerInvariant()}");
            }
        }

        static object ConvertTable(LuaTable t, Place where, int depth, Walk walk)
        {
            int length = t.ArrayLength;
            var map = new Dictionary<string, object>(StringComparer.Ordinal);
            int listed = 0;
            foreach (KeyValuePair<LuaValue, LuaValue> pair in t)
            {
                if (pair.Key.TryRead(out string key))
                {
                    map[key] = Convert(pair.Value, where.Key(key), depth, walk);
                }
                else if (pair.Key.TryRead(out double index) && index >= 1 && index <= length && index == Math.Floor(index))
                {
                    listed++;
                }
                else
                {
                    throw walk.Error(where, "keys must be names or list positions");
                }
            }

            if (length == 0 && listed == 0)
            {
                return map;
            }

            if (map.Count > 0)
            {
                throw walk.Error(where, "a table is either a list or has named entries, not both");
            }

            var list = new List<object>(length);
            for (int i = 1; i <= length; i++)
            {
                list.Add(Convert(t[(double)i], where.Index(i), depth, walk));
            }

            return list;
        }

        /// <summary>
        /// A content file's value as plain data (goods, fiscal profiles,
        /// services, utilities): a table with a list part becomes a list of
        /// it, any other a dictionary by name. At most
        /// <paramref name="maxValues"/> values, counted as in <see cref="ToTable(LuaTable, string)"/>.
        /// Throws <see cref="ScriptException"/>; <paramref name="where"/> names the file in messages.
        /// </summary>
        public static object ToTree(LuaValue value, string where, int maxValues = MaxValues)
        {
            var walk = new Walk(maxValues, message => new ScriptException(message));
            return Tree(value, new Place(where), 0, walk);
        }

        static object Tree(LuaValue v, Place where, int depth, Walk walk)
        {
            if (depth > MaxDepth) throw new ScriptException("content tables are nested too deep");
            walk.Take(where);
            switch (v.Type)
            {
                case LuaValueType.Nil: return null;
                case LuaValueType.Boolean: return v.Read<bool>();
                case LuaValueType.Number: return v.Read<double>();
                case LuaValueType.String: return v.Read<string>();
                case LuaValueType.Table:
                {
                    LuaTable t = v.Read<LuaTable>();
                    if (t.ArrayLength > 0)
                    {
                        var list = new List<object>(t.ArrayLength);
                        for (int i = 1; i <= t.ArrayLength; i++) list.Add(Tree(t[(double)i], where.Index(i), depth + 1, walk));
                        return list;
                    }

                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    foreach (KeyValuePair<LuaValue, LuaValue> pair in t)
                    {
                        if (!pair.Key.TryRead(out string key)) throw new ScriptException("content tables use names as keys");
                        dict[key] = Tree(pair.Value, where.Key(key), depth + 1, walk);
                    }

                    return dict;
                }
                default:
                    throw new ScriptException($"content cannot hold a {v.Type}");
            }
        }

        /// <summary>
        /// The other way: plain values (null, bool, string, any number,
        /// dictionaries with string keys, lists) as a Lua value, for what the
        /// plugin API hands scripts (<c>game.query</c>). Lists become
        /// sequences from 1; a dictionary's entries are added in key order.
        /// Numbers become doubles, Lua's only kind.
        /// </summary>
        public static LuaValue ToLua(object value) => ToLua(value, 0);

        static LuaValue ToLua(object value, int depth)
        {
            if (depth > MaxDepth)
            {
                throw new ArgumentException("value nests too deep for Lua");
            }

            switch (value)
            {
                case null: return LuaValue.Nil;
                case LuaValue v: return v;
                case bool b: return b;
                case string s: return s;
                case double d: return d;
                case float f: return (double)f;
                case int i: return (double)i;
                case long l: return (double)l;
                case uint u: return (double)u;
                case ulong ul: return (double)ul;
                case byte by: return (double)by;
                case short sh: return (double)sh;
                case System.Collections.IDictionary map:
                {
                    var keys = new List<string>();
                    foreach (object k in map.Keys)
                    {
                        keys.Add(k as string ?? throw new ArgumentException("only text keys can become Lua table keys"));
                    }

                    keys.Sort(StringComparer.Ordinal);
                    var t = new LuaTable();
                    foreach (string k in keys)
                    {
                        t[k] = ToLua(map[k], depth + 1);
                    }

                    return t;
                }
                case System.Collections.IEnumerable list:
                {
                    var t = new LuaTable();
                    int n = 0;
                    foreach (object item in list)
                    {
                        t[(double)++n] = ToLua(item, depth + 1);
                    }

                    return t;
                }
                default:
                    throw new ArgumentException($"a {value.GetType().Name} cannot become a Lua value");
            }
        }
    }
}
