using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// The prices private telecom operators set (issue #1412), by operator id
    /// (the id after <c>telecom_operator:</c> in an owner key). One that never
    /// set any charges the ruleset's customary prices. What each operator owns
    /// is marked on the masts and cables themselves (<c>TelecomOwned</c>).
    /// </summary>
    public sealed class TelecomOperators
    {
        const int MaxOperators = 256;

        readonly SortedDictionary<string, TelecomPrices> m_Prices = new SortedDictionary<string, TelecomPrices>(StringComparer.Ordinal);

        /// <summary>The running game's.</summary>
        public static TelecomOperators Current { get; set; } = new TelecomOperators();

        /// <summary>Bumped when any operator's prices change, in any game: customers' bills follow it.</summary>
        public static int Revision { get; private set; }

        /// <summary>A new game: nobody has set a price.</summary>
        public static void Reset() => Replace(new TelecomOperators());

        /// <summary>Puts another game's prices in place (a load).</summary>
        public static void Replace(TelecomOperators operators)
        {
            Current = operators ?? new TelecomOperators();
            Revision++;
        }

        /// <summary>What operator <paramref name="id"/> charges now: never over what the rules allow.</summary>
        public TelecomPrices PricesOf(string id, TelecomOperatorRules rules)
        {
            if (id == null || !m_Prices.TryGetValue(id, out TelecomPrices p)) return rules.CustomaryPrices;
            TelecomPrices max = rules.MaxPrices;
            return new TelecomPrices(Math.Min(p.FibreCents, max.FibreCents), Math.Min(p.MobileCents, max.MobileCents));
        }

        /// <summary>Whether prices are ones an operator may set: from nothing to the rules' most.</summary>
        public static bool Allowed(TelecomPrices p, TelecomOperatorRules rules)
        {
            TelecomPrices max = rules.MaxPrices;
            return p.FibreCents >= 0 && p.MobileCents >= 0 && p.FibreCents <= max.FibreCents && p.MobileCents <= max.MobileCents;
        }

        public void SetPrices(string id, TelecomPrices prices)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentNullException(nameof(id));
            m_Prices[id] = prices;
            Revision++;
        }

        /// <summary>Operator <paramref name="id"/> starts again at the customary prices (its insolvency).</summary>
        public void Forget(string id)
        {
            if (id != null && m_Prices.Remove(id)) Revision++;
        }

        public void Write(BinaryWriter o)
        {
            o.Write(m_Prices.Count);
            foreach (KeyValuePair<string, TelecomPrices> p in m_Prices)
            {
                o.Write(p.Key);
                o.Write(p.Value.FibreCents);
                o.Write(p.Value.MobileCents);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; refuses figures no game could have.</summary>
        public static TelecomOperators Read(BinaryReader i)
        {
            var operators = new TelecomOperators();
            int count = i.ReadInt32();
            if (count < 0 || count > MaxOperators) throw new InvalidDataException($"the save has the prices of {count} telecom operators");
            for (int n = 0; n < count; n++)
            {
                string id = i.ReadString();
                var prices = new TelecomPrices(i.ReadInt64(), i.ReadInt64());
                if (id.Length == 0 || prices.FibreCents < 0 || prices.MobileCents < 0 || operators.m_Prices.ContainsKey(id))
                {
                    throw new InvalidDataException($"the save has bad prices for telecom operator '{id}'");
                }

                operators.m_Prices[id] = prices;
            }

            return operators;
        }
    }
}
