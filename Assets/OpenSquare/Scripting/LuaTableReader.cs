using System;
using System.Collections.Generic;
using System.Linq;
using Lua;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Reads a Lua table that a ruleset or scenario returned, with checks and
    /// messages written for script authors ("taxes[2]: 'max_rate' must be from
    /// 0 to 1"). Numbers become fixed point here, once.
    ///
    /// It runs after the script, outside its budget, so it has its own
    /// (#1064): a list or table read whole has at most
    /// <see cref="MaxItems"/> entries, and a reader and every reader made
    /// from it share <see cref="LuaData.MaxValues"/> values, a table counted
    /// each time it is reached: two lists of N and M references to one
    /// table cost the script N + M, but would cost the reader N * M.
    /// </summary>
    internal sealed class LuaTableReader
    {
        /// <summary>The most entries a list or table read whole may have.</summary>
        public const int MaxItems = 10_000;

        /// <summary>What a reader and the readers made from it may still read.</summary>
        sealed class Budget
        {
            public int Left = LuaData.MaxValues;
        }

        readonly LuaTable m_Table;
        readonly Budget m_Budget;

        public string Where { get; }

        public LuaTableReader(LuaTable table, string where) : this(table, where, new Budget())
        {
        }

        LuaTableReader(LuaTable table, string where, Budget budget)
        {
            m_Table = table;
            Where = where;
            m_Budget = budget;
        }

        /// <summary>Counts <paramref name="values"/> against the file's budget; past it, a script error.</summary>
        void Take(long values)
        {
            m_Budget.Left = (int)Math.Max(-1, m_Budget.Left - values);
            if (m_Budget.Left < 0)
            {
                throw Error($"holds more than {LuaData.MaxValues} values to read (a table reached from several places counts each time)");
            }
        }

        /// <summary>Refuses a list or table of more than <see cref="MaxItems"/> entries, and counts them unless <paramref name="counted"/> later one by one.</summary>
        void TakeItems(string what, long count, bool counted = false)
        {
            if (count > MaxItems)
            {
                throw Error($"{what} has {count} entries; at most {MaxItems}");
            }

            if (!counted) Take(count);
        }

        LuaTableReader Make(LuaTable table, string where)
        {
            Take(1);
            return new LuaTableReader(table, where, m_Budget);
        }

        public LuaTable Source => m_Table;

        public LuaValue Raw(string key) => m_Table[key];

        public bool Has(string key) => Raw(key).Type != LuaValueType.Nil;

        public ScriptException Error(string message) => new ScriptException($"{Where}: {message}");

        public string String(string key)
        {
            if (!Raw(key).TryRead(out string s) || s.Length == 0)
            {
                throw Error($"'{key}' must be a non-empty string");
            }

            return s;
        }

        public string String(string key, string fallback) => Has(key) ? String(key) : fallback;

        public bool Bool(string key, bool fallback)
        {
            LuaValue v = Raw(key);
            if (v.Type == LuaValueType.Nil)
            {
                return fallback;
            }

            return v.TryRead(out bool b) ? b : throw Error($"'{key}' must be true or false");
        }

        double Number(string key, double fallback)
        {
            LuaValue v = Raw(key);
            if (v.Type == LuaValueType.Nil)
            {
                return fallback;
            }

            if (!v.TryRead(out double d) || double.IsNaN(d) || double.IsInfinity(d))
            {
                throw Error($"'{key}' must be a number");
            }

            return d;
        }

        public long Integer(string key, long fallback, long min, long max)
        {
            double d = Number(key, fallback);
            if (d != Math.Floor(d) || d < min || d > max)
            {
                throw Error($"'{key}' must be a whole number from {min} to {max}");
            }

            return (long)d;
        }

        /// <summary>A decimal number stored as whole 1/scale units; bounds and fallback are in those units.</summary>
        public long Fixed(string key, long scale, long fallback, long min, long max)
        {
            long value = Has(key) ? ScriptValues.ToFixed(Number(key, 0), scale) : fallback;
            if (value < min || value > max)
            {
                throw Error(FormattableString.Invariant($"'{key}' must be from {min / (double)scale} to {max / (double)scale}"));
            }

            return value;
        }

        /// <summary>A snake_case word naming an enum member ("dhondt", "fewer_votes", "state").</summary>
        public T Enum<T>(string key) where T : struct => ParseEnum<T>(String(key), key);

        public T Enum<T>(string key, T fallback) where T : struct => Has(key) ? Enum<T>(key) : fallback;

        public T ParseEnum<T>(string word, string key) where T : struct
        {
            string name = word.Replace("_", string.Empty);
            if (word.Any(char.IsDigit) || !System.Enum.TryParse(name, true, out T value))
            {
                throw Error($"'{key}' must be one of {string.Join(", ", System.Enum.GetNames(typeof(T)).Select(SnakeCase))}, not \"{word}\"");
            }

            return value;
        }

        public static string SnakeCase(string pascal)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < pascal.Length; i++)
            {
                if (i > 0 && char.IsUpper(pascal[i]) && !char.IsUpper(pascal[i - 1]))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(pascal[i]));
            }

            return sb.ToString();
        }

        public LuaValue Function(string key)
        {
            LuaValue v = Raw(key);
            if (v.Type != LuaValueType.Nil && v.Type != LuaValueType.Function)
            {
                throw Error($"'{key}' must be a function");
            }

            return v;
        }

        /// <summary>A nested table, or null when absent.</summary>
        public LuaTableReader Table(string key)
        {
            LuaValue v = Raw(key);
            if (v.Type == LuaValueType.Nil)
            {
                return null;
            }

            return v.TryRead(out LuaTable t) ? Make(t, $"{Where}: {key}") : throw Error($"'{key}' must be a table");
        }

        /// <summary>True when the table has an array part (a list).</summary>
        public bool IsList => m_Table.ArrayLength > 0;

        /// <summary>The array part of a list-of-tables field, in order.</summary>
        public IEnumerable<LuaTableReader> List(string key)
        {
            LuaValue v = Raw(key);
            if (v.Type == LuaValueType.Nil)
            {
                return Enumerable.Empty<LuaTableReader>();
            }

            if (!v.TryRead(out LuaTable list))
            {
                throw Error($"'{key}' must be a list of tables");
            }

            return Make(list, $"{Where}: {key}").Items();
        }

        /// <summary>This table's array part, each item a table.</summary>
        public IEnumerable<LuaTableReader> Items()
        {
            TakeItems("the list", m_Table.ArrayLength, counted: true); // each item is counted as its reader is made
            var items = new List<LuaTableReader>();
            for (int i = 1; i <= m_Table.ArrayLength; i++)
            {
                if (!m_Table[(double)i].TryRead(out LuaTable item))
                {
                    throw new ScriptException($"{Where}[{i}] must be a table");
                }

                items.Add(Make(item, $"{Where}[{i}]"));
            }

            return items;
        }

        /// <summary>A list of strings, or empty when absent.</summary>
        public List<string> Strings(string key)
        {
            var result = new List<string>();
            LuaValue v = Raw(key);
            if (v.Type == LuaValueType.Nil)
            {
                return result;
            }

            if (!v.TryRead(out LuaTable list))
            {
                throw Error($"'{key}' must be a list of strings");
            }

            TakeItems($"'{key}'", list.ArrayLength);
            for (int i = 1; i <= list.ArrayLength; i++)
            {
                if (!list[(double)i].TryRead(out string s) || s.Length == 0)
                {
                    throw Error($"{key}[{i}] must be a non-empty string");
                }

                result.Add(s);
            }

            return result;
        }

        /// <summary>A list of whole numbers, or one standing alone; empty when absent.</summary>
        public int[] Integers(string key)
        {
            LuaValue v = Raw(key);
            if (v.Type == LuaValueType.Nil) return Array.Empty<int>();
            if (v.TryRead(out double one)) return new[] { Whole(one) };
            if (!v.TryRead(out LuaTable list)) throw Error($"'{LuaData.Clip(key)}' must be a list of whole numbers");
            TakeItems($"'{LuaData.Clip(key)}'", list.ArrayLength);
            var numbers = new int[list.ArrayLength];
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i] = list[(double)(i + 1)].TryRead(out double d) ? Whole(d) : throw Error($"'{LuaData.Clip(key)}' must be a list of whole numbers");
            }

            return numbers;

            int Whole(double d) => d == Math.Floor(d) && d >= int.MinValue && d <= int.MaxValue ? (int)d : throw Error($"'{LuaData.Clip(key)}' must be a list of whole numbers");
        }

        /// <summary>The string keys of a table-of-anything field, sorted, so the order never depends on hashing.</summary>
        public IEnumerable<(string key, LuaValue value)> Entries(string key)
        {
            LuaTableReader t = Table(key);
            return t == null ? Enumerable.Empty<(string, LuaValue)>() : t.Entries();
        }

        public IEnumerable<(string key, LuaValue value)> Entries()
        {
            var keys = new List<string>();
            foreach (KeyValuePair<LuaValue, LuaValue> pair in m_Table)
            {
                if (!pair.Key.TryRead(out string k))
                {
                    throw Error("keys must be names");
                }

                if (keys.Count == MaxItems) throw Error($"the table has more than {MaxItems} entries");
                keys.Add(k);
            }

            TakeItems("the table", keys.Count);

            keys.Sort(StringComparer.Ordinal);
            return keys.Select(k => (k, m_Table[k])).ToList();
        }

        /// <summary>A table read from an entry: its key, which comes from the script, is cut short in messages.</summary>
        public LuaTableReader Child(LuaValue value, string key) =>
            value.TryRead(out LuaTable t) ? Make(t, $"{Where}: {LuaData.Clip(key)}") : throw Error($"'{LuaData.Clip(key)}' must be a table");
    }
}
