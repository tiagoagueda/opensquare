using System;
using System.Collections.Generic;
using OpenSquare.Core.Freight;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// A ruleset's freight terminals (#1363; docs/RULESETS.md "Freight terminals"): the <c>freight_track</c>,
    /// <c>freight_places</c> and <c>freight_part_costs</c> tables. Left out: the game's defaults. The first two are read
    /// as plain data by <see cref="FreightRulesReader"/>, which needs no engine.
    /// </summary>
    public sealed partial class Ruleset
    {
        /// <summary>The limits of freight track and their regions, from the <c>freight_track</c> table.</summary>
        public FreightTrackRules FreightTrack { get; private set; } = FreightTrackRules.Default();

        /// <summary>Loading places, stores, the danger zone and the rolling road, from the <c>freight_places</c> table.</summary>
        public FreightPlaceRules FreightPlaces { get; private set; } = FreightPlaceRules.Default();

        /// <summary>Prices, upkeep, posts and noise of freight parts, from the <c>freight_part_costs</c> table.</summary>
        public FreightPartCosts FreightPartCosts { get; private set; } = FreightPartCosts.Default();

        void ReadFreightTables(LuaTableReader root)
        {
            try
            {
                FreightTrack = FreightRulesReader.ReadTrack(PlainTable(root, "freight_track"));
                FreightPlaces = FreightRulesReader.ReadPlaces(PlainTable(root, "freight_places"));
            }
            catch (FormatException e)
            {
                throw root.Error(e.Message);
            }

            FreightPartCosts costs = FreightPartCosts.Default();
            LuaTableReader t = root.Table("freight_part_costs");
            if (t != null)
            {
                const string smallGate = "small_gate_posts";
                ReadPartCosts(t, costs, new[] { smallGate });
                costs.SmallGatePostsMilli = (int)t.Fixed(smallGate, 1_000, costs.SmallGatePostsMilli, 0, 100_000);
            }

            FreightPartCosts = costs;
        }

        // An empty Lua table reads as a dictionary without entries; a list is refused.
        static IDictionary<string, object> PlainTable(LuaTableReader root, string key)
        {
            LuaTableReader t = root.Table(key);
            if (t == null) return null;
            return LuaData.ToTree(root.Raw(key), root.Where + "." + key) as IDictionary<string, object> ?? throw root.Error($"'{key}' must be a table with named entries");
        }
    }
}
