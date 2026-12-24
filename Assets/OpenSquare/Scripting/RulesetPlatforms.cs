using System;
using System.Collections.Generic;
using System.Linq;
using Lua;
using OpenSquare.Core.Transit;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// A ruleset's platform limits and station prices (#1384, #1385; docs/RULESETS.md "Platforms" and "Station part
    /// costs"): the <c>platforms</c> table with its regions, the regional <c>price_factors</c>, and the
    /// <c>station_part_costs</c>, <c>street_stop_costs</c> and <c>signalling_costs</c> tables. Left out: the game's
    /// defaults (<see cref="PlatformRules.Default"/> and the cost tables' <c>Default()</c>). Unknown keys are refused.
    /// </summary>
    public sealed partial class Ruleset
    {
        /// <summary>Platform limits per kind and their regions, from the <c>platforms</c> table (#1384).</summary>
        public PlatformRules Platforms { get; private set; } = PlatformRules.Default();

        /// <summary>The regional civil and equipment factors, from the <c>price_factors</c> table (#1385).</summary>
        public PriceFactors PriceFactors { get; private set; } = new PriceFactors();

        /// <summary>Station part prices, from the <c>station_part_costs</c> table (#1385).</summary>
        public StationPartCosts StationPartCosts { get; private set; } = StationPartCosts.Default();

        /// <summary>Street stop part prices, from the <c>street_stop_costs</c> table (#1385).</summary>
        public StreetStopCosts StreetStopCosts { get; private set; } = StreetStopCosts.Default();

        /// <summary>Signalling and line connection prices, from the <c>signalling_costs</c> table (#1378).</summary>
        public SignallingCosts SignallingCosts { get; private set; } = SignallingCosts.Default();

        /// <summary>Station staff and running rules, from the <c>station_staff</c> table (#1377).</summary>
        public StationStaffRules StationStaff { get; private set; } = new StationStaffRules();

        /// <summary>Longest list or speed table a platform field may hold.</summary>
        const int MaxPlatformListItems = 64;

        void ReadPlatformTables(LuaTableReader root)
        {
            Platforms = ReadPlatforms(root);
            PriceFactors = ReadPriceFactors(root);
            StationPartCosts = ReadStationPartCosts(root);
            StreetStopCosts = ReadStreetStopCosts(root);
            SignallingCosts = ReadSignallingCosts(root);
            StationStaff = ReadStationStaff(root);
            ReadFreightTables(root); // #1363 (RulesetFreight.cs)
        }

        // ---- platforms ------------------------------------------------------------

        static PlatformRules ReadPlatforms(LuaTableReader root)
        {
            PlatformRules rules = PlatformRules.Default();
            LuaTableReader t = root.Table("platforms");
            if (t == null)
            {
                return rules;
            }

            foreach (RuleEdit edit in ReadPlatformEdits(t, region: false))
            {
                edit.Apply(rules);
            }

            LuaTableReader regionTable = t.Table("regions");
            if (regionTable != null)
            {
                var regions = new List<PlatformRegion>();
                foreach ((string key, LuaValue value) in regionTable.Entries())
                {
                    LuaTableReader rt = regionTable.Child(value, key);
                    if (!rt.Has("countries")) throw rt.Error("a platform region needs its 'countries'");
                    regions.Add(new PlatformRegion
                    {
                        Key = key,
                        Countries = ReadCountries(rt),
                        Inherits = rt.String("inherits", string.Empty),
                        Edits = ReadPlatformEdits(rt, region: true),
                    });
                }

                try
                {
                    rules.SetRegions(regions);
                }
                catch (ArgumentException e)
                {
                    throw regionTable.Error(e.Message);
                }
            }

            return rules;
        }

        static string[] ReadCountries(LuaTableReader rt)
        {
            var codes = new List<string>();
            foreach (string code in rt.Strings("countries"))
            {
                string c = Core.Rail.RailRules.CleanCountry(code);
                if (c.Length == 0) throw rt.Error($"'countries' must be ISO 3166 codes such as \"ES\", not \"{LuaData.Clip(code)}\"");
                if (!codes.Contains(c)) codes.Add(c);
            }

            return codes.ToArray();
        }

        /// <summary>The fields a <c>platforms</c> table or one of its regions sets: per kind, per section and its own.</summary>
        static List<RuleEdit> ReadPlatformEdits(LuaTableReader t, bool region)
        {
            var edits = new List<RuleEdit>();
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (region ? key == "countries" || key == "inherits" : key == "regions")
                {
                    continue;
                }

                if (PlatformKinds.TryParse(key, out PlatformKind kind))
                {
                    LuaTableReader c = t.Child(value, key);
                    foreach ((string field, LuaValue _) in c.Entries())
                    {
                        RuleField f = PlatformRules.KindField(field)
                            ?? throw c.Error($"unknown entry '{LuaData.Clip(field)}' (expected {string.Join(", ", PlatformRules.KindFields.Select(x => x.Key))})");
                        edits.Add(MakeEdit(c, kind, f));
                    }

                    continue;
                }

                if (key.Length > 0 && PlatformRules.SectionFields.TryGetValue(key, out IReadOnlyList<RuleField> sectionFields))
                {
                    LuaTableReader c = t.Child(value, key);
                    foreach ((string field, LuaValue _) in c.Entries())
                    {
                        RuleField f = sectionFields.FirstOrDefault(x => x.Key == field)
                            ?? throw c.Error($"unknown entry '{LuaData.Clip(field)}' (expected {string.Join(", ", sectionFields.Select(x => x.Key))})");
                        edits.Add(MakeEdit(c, null, f));
                    }

                    continue;
                }

                RuleField own = PlatformRules.SectionField(string.Empty, key);
                if (own == null)
                {
                    IEnumerable<string> expected = PlatformKinds.Keys
                        .Concat(PlatformRules.SectionFields.Keys.Where(k => k.Length > 0))
                        .Concat(PlatformRules.SectionFields[string.Empty].Select(x => x.Key))
                        .Concat(region ? new[] { "countries", "inherits" } : new[] { "regions" });
                    throw t.Error($"unknown entry '{LuaData.Clip(key)}' (expected {string.Join(", ", expected)})");
                }

                edits.Add(MakeEdit(t, null, own));
            }

            return edits;
        }

        static RuleEdit MakeEdit(LuaTableReader t, PlatformKind? kind, RuleField field)
        {
            RuleValue value = ReadRuleValue(t, field);
            try
            {
                return new RuleEdit(kind, field, value);
            }
            catch (ArgumentException e)
            {
                throw t.Error(e.Message);
            }
        }

        static RuleValue ReadRuleValue(LuaTableReader t, RuleField field)
        {
            string key = field.Key;
            LuaValue raw = t.Raw(key);
            switch (field.Type)
            {
                case RuleFieldType.Number:
                    return RuleValue.Of(t.Fixed(key, 1_000_000, 0, -1_000_000_000_000_000L, 1_000_000_000_000_000L) / 1_000_000.0);
                case RuleFieldType.Flag:
                    return RuleValue.Of(t.Bool(key, false));
                case RuleFieldType.Word:
                    return RuleValue.Of(t.String(key));
                case RuleFieldType.Heights when raw.Type == LuaValueType.String:
                    return RuleValue.Of(t.String(key));
                case RuleFieldType.Heights:
                case RuleFieldType.Millimetres:
                {
                    if (!raw.TryRead(out LuaTable list)) throw t.Error($"'{key}' must be a list of millimetres");
                    if (list.ArrayLength > MaxPlatformListItems) throw t.Error($"'{key}' lists more than {MaxPlatformListItems} heights");
                    var mm = new List<int>();
                    for (int i = 1; i <= list.ArrayLength; i++)
                    {
                        if (!list[(double)i].TryRead(out double d) || d != Math.Floor(d) || d < field.Min || d > field.Max)
                        {
                            throw t.Error(FormattableString.Invariant($"{key}[{i}] must be whole millimetres from {field.Min} to {field.Max}"));
                        }

                        mm.Add((int)d);
                    }

                    return RuleValue.Of(mm.ToArray());
                }
                case RuleFieldType.SpeedTable:
                {
                    if (raw.Type == LuaValueType.Number)
                    {
                        double metres = t.Fixed(key, 1_000_000, 0, -1_000_000_000_000L, 1_000_000_000_000L) / 1_000_000.0;
                        return RuleValue.Of(new[] { (float.PositiveInfinity, (float)metres) });
                    }

                    if (!raw.TryRead(out LuaTable table)) throw t.Error($"'{key}' must be metres, or a table of [km/h] = metres");
                    var entries = new List<(float, float)>();
                    foreach (KeyValuePair<LuaValue, LuaValue> pair in table)
                    {
                        if (entries.Count == MaxPlatformListItems) throw t.Error($"'{key}' has more than {MaxPlatformListItems} speeds");
                        if (!pair.Key.TryRead(out double speed) || speed <= 0 || speed != Math.Floor(speed) || !pair.Value.TryRead(out double metres) || double.IsNaN(metres))
                        {
                            throw t.Error($"'{key}' entries must be [speed in km/h] = metres");
                        }

                        entries.Add(((float)speed, (float)metres));
                    }

                    return RuleValue.Of(entries.ToArray());
                }
                default:
                    throw t.Error($"'{key}' cannot be read");
            }
        }

        // ---- price factors --------------------------------------------------------

        /// <summary>
        /// The <c>price_factors</c> table: <c>civil</c> and <c>equipment</c> for the ruleset (1 = the EU default prices),
        /// and <c>regions</c> keyed by name with <c>countries</c>, an optional <c>inherits</c> and either factor.
        /// </summary>
        static PriceFactors ReadPriceFactors(LuaTableReader root)
        {
            var factors = new PriceFactors();
            LuaTableReader t = root.Table("price_factors");
            if (t == null)
            {
                return factors;
            }

            const long MaxBp = 100_000;
            foreach ((string key, LuaValue _) in t.Entries())
            {
                if (key != "civil" && key != "equipment" && key != "regions")
                {
                    throw t.Error($"unknown entry '{LuaData.Clip(key)}' (expected civil, equipment, regions)");
                }
            }

            factors.CivilBp = (int)t.Fixed("civil", 10_000, factors.CivilBp, 0, MaxBp);
            factors.EquipmentBp = (int)t.Fixed("equipment", 10_000, factors.EquipmentBp, 0, MaxBp);
            LuaTableReader regionTable = t.Table("regions");
            if (regionTable != null)
            {
                var regions = new List<PriceRegion>();
                foreach ((string key, LuaValue value) in regionTable.Entries())
                {
                    LuaTableReader rt = regionTable.Child(value, key);
                    if (!rt.Has("countries")) throw rt.Error("a price region needs its 'countries'");
                    foreach ((string field, LuaValue _) in rt.Entries())
                    {
                        if (field != "countries" && field != "inherits" && field != "civil" && field != "equipment")
                        {
                            throw rt.Error($"unknown entry '{LuaData.Clip(field)}' (expected countries, inherits, civil, equipment)");
                        }
                    }

                    regions.Add(new PriceRegion
                    {
                        Key = key,
                        Countries = ReadCountries(rt),
                        Inherits = rt.String("inherits", string.Empty),
                        // A factor the region leaves out is -1 (inherited); only a given one is range-checked.
                        CivilBp = rt.Has("civil") ? (int)rt.Fixed("civil", 10_000, 0, 0, MaxBp) : -1,
                        EquipmentBp = rt.Has("equipment") ? (int)rt.Fixed("equipment", 10_000, 0, 0, MaxBp) : -1,
                    });
                }

                try
                {
                    factors.SetRegions(regions);
                }
                catch (ArgumentException e)
                {
                    throw regionTable.Error(e.Message);
                }
            }

            return factors;
        }

        // ---- part prices ----------------------------------------------------------

        static readonly string[] s_PartFields =
        {
            "cost", "per_m", "per_m2", "per_m_rise", "per_m3", "equipment", "upkeep", "upkeep_year", "posts", "noise", "duty", "power_kw",
            "length", "width", "obstacle",
        };

        /// <summary>Reads the parts a cost table names into it, each field left out keeping the default; <paramref name="scalars"/> are the table's own keys, read by the caller.</summary>
        static void ReadPartCosts(LuaTableReader t, PartCostTable table, ICollection<string> scalars)
        {
            const long MaxCents = 100_000_000_000;   // €1 000 million
            foreach ((string key, LuaValue value) in t.Entries())
            {
                if (scalars.Contains(key))
                {
                    continue;
                }

                if (!table.Has(key))
                {
                    throw t.Error($"unknown entry '{LuaData.Clip(key)}' (expected {string.Join(", ", table.Keys.Concat(scalars))})");
                }

                LuaTableReader c = t.Child(value, key);
                foreach ((string field, LuaValue _) in c.Entries())
                {
                    if (Array.IndexOf(s_PartFields, field) < 0)
                    {
                        throw c.Error($"unknown entry '{LuaData.Clip(field)}' (expected {string.Join(", ", s_PartFields)})");
                    }
                }

                PartCost d = table.Part(key);
                float Metres(string field, float fallback) => c.Fixed(field, 1000, (long)Math.Round(fallback * 1000.0), 0, 1_000_000) / 1000f;
                table.SetPart(new PartCost
                {
                    Key = key,
                    FixedCents = c.Fixed("cost", 100, d.FixedCents, 0, MaxCents),
                    PerMetreCents = c.Fixed("per_m", 100, d.PerMetreCents, 0, MaxCents),
                    PerSquareMetreCents = c.Fixed("per_m2", 100, d.PerSquareMetreCents, 0, MaxCents),
                    PerMetreRiseCents = c.Fixed("per_m_rise", 100, d.PerMetreRiseCents, 0, MaxCents),
                    PerCubicMetreCents = c.Fixed("per_m3", 100, d.PerCubicMetreCents, 0, MaxCents),
                    EquipmentShareBp = (int)c.Fixed("equipment", 10_000, d.EquipmentShareBp, 0, 10_000),
                    UpkeepBp = (int)c.Fixed("upkeep", 10_000, d.UpkeepBp, 0, 10_000),
                    UpkeepYearCents = c.Fixed("upkeep_year", 100, d.UpkeepYearCents, 0, MaxCents),
                    Posts = c.Fixed("posts", 1000, (long)Math.Round(d.Posts * 1000.0), 0, 1_000_000) / 1000f,
                    NoiseDb = c.Fixed("noise", 10, (long)Math.Round(d.NoiseDb * 10.0), 0, 2_000) / 10f,
                    DutyBp = (int)c.Fixed("duty", 10_000, d.DutyBp, 0, 10_000),
                    PowerKw = c.Fixed("power_kw", 1000, (long)Math.Round(d.PowerKw * 1000.0), 0, 100_000_000) / 1000f,
                    Length = Metres("length", d.Length),
                    Width = Metres("width", d.Width),
                    Obstacle = c.Enum("obstacle", d.Obstacle),
                });
            }
        }

        /// <summary>The <c>station_part_costs</c> table: parts by key, the platform <c>height_factors</c> ([mm] = factor) and <c>spread_track_relay</c>.</summary>
        static StationPartCosts ReadStationPartCosts(LuaTableReader root)
        {
            StationPartCosts costs = StationPartCosts.Default();
            LuaTableReader t = root.Table("station_part_costs");
            if (t == null)
            {
                return costs;
            }

            ReadPartCosts(t, costs, new[] { "height_factors", "spread_track_relay" });
            LuaTableReader heights = t.Table("height_factors");
            if (heights != null)
            {
                var factors = new List<(int, int)>();
                foreach (KeyValuePair<LuaValue, LuaValue> pair in heights.Source)
                {
                    if (factors.Count == MaxPlatformListItems) throw heights.Error($"more than {MaxPlatformListItems} heights");
                    if (!pair.Key.TryRead(out double mm) || mm < 0 || mm > 5000 || mm != Math.Floor(mm) || !pair.Value.TryRead(out double factor) || factor < 0 || factor > 10)
                    {
                        throw heights.Error("entries must be [height in mm] = factor from 0 to 10");
                    }

                    factors.Add(((int)mm, (int)ScriptValues.ToFixed(factor, 10_000)));
                }

                if (factors.Count == 0) throw heights.Error("needs at least one height");
                costs.HeightFactors = factors.OrderBy(f => f.Item1).ToArray();
            }

            costs.SpreadTrackRelayBp = (int)t.Fixed("spread_track_relay", 10_000, costs.SpreadTrackRelayBp, 0, 100_000);
            return costs;
        }

        /// <summary>The <c>street_stop_costs</c> table: street stop parts by key.</summary>
        static StreetStopCosts ReadStreetStopCosts(LuaTableReader root)
        {
            StreetStopCosts costs = StreetStopCosts.Default();
            LuaTableReader t = root.Table("street_stop_costs");
            if (t != null)
            {
                ReadPartCosts(t, costs, Array.Empty<string>());
            }

            return costs;
        }

        /// <summary>The <c>signalling_costs</c> table: signalling items by key, and the turnout, markup, crossing and connection rules.</summary>
        static SignallingCosts ReadSignallingCosts(LuaTableReader root)
        {
            SignallingCosts costs = SignallingCosts.Default();
            LuaTableReader t = root.Table("signalling_costs");
            if (t == null)
            {
                return costs;
            }

            string[] scalars =
            {
                "relay_interlocking", "turnout_track_factor", "turnout_upkeep", "design_markup", "live_line_markup",
                "half_barrier_max_speed", "ground_frame_hold", "interlocking_reach",
            };
            ReadPartCosts(t, costs, scalars);
            costs.RelayInterlockingBp = (int)t.Fixed("relay_interlocking", 10_000, costs.RelayInterlockingBp, 0, 100_000);
            costs.TurnoutTrackFactorBp = (int)t.Fixed("turnout_track_factor", 10_000, costs.TurnoutTrackFactorBp, 0, 1_000_000);
            costs.TurnoutUpkeepBp = (int)t.Fixed("turnout_upkeep", 10_000, costs.TurnoutUpkeepBp, 0, 10_000);
            costs.DesignMarkupBp = (int)t.Fixed("design_markup", 10_000, costs.DesignMarkupBp, 0, 100_000);
            costs.LiveLineMarkupBp = (int)t.Fixed("live_line_markup", 10_000, costs.LiveLineMarkupBp, 0, 100_000);
            costs.HalfBarrierMaxSpeedKmh = t.Integer("half_barrier_max_speed", (long)Math.Round(costs.HalfBarrierMaxSpeedKmh), 0, 1000);
            costs.GroundFrameHoldSeconds = t.Integer("ground_frame_hold", (long)Math.Round(costs.GroundFrameHoldSeconds), 0, 7200);
            costs.InterlockingReach = t.Fixed("interlocking_reach", 1000, (long)Math.Round(costs.InterlockingReach * 1000.0), 0, 100_000_000) / 1000f;
            return costs;
        }

        static readonly string[] s_StaffSkills = { "basic", "skilled", "professional", "expert" };

        /// <summary>The <c>station_staff</c> table (#1377): full-time hours, skill mix, opening, cleaning, manager, old stations' jobs and area energy.</summary>
        static StationStaffRules ReadStationStaff(LuaTableReader root)
        {
            var rules = new StationStaffRules();
            LuaTableReader t = root.Table("station_staff");
            if (t == null)
            {
                return rules;
            }

            string[] known =
            {
                "fte_hours", "skills", "open_before_first", "cleaning", "cleaning_m2_open", "cleaning_m2_enclosed", "manager_from_posts",
                "passengers_per_counter", "passengers_per_guard", "legacy_underground_jobs", "kwh_m2_open", "kwh_m2_enclosed", "kwh_m2_underground", "cooling", "regions",
            };
            foreach ((string key, LuaValue _) in t.Entries())
            {
                if (Array.IndexOf(known, key) < 0)
                {
                    throw t.Error($"unknown entry '{LuaData.Clip(key)}' (expected {string.Join(", ", known)})");
                }
            }

            rules.FteHours = (int)t.Integer("fte_hours", rules.FteHours, 100, 8760);
            rules.OpenBeforeFirstMinutes = (int)t.Integer("open_before_first", rules.OpenBeforeFirstMinutes, 0, 360);
            string cleaning = t.String("cleaning", rules.ContractCleaning ? "contract" : "city");
            if (cleaning != "city" && cleaning != "contract") throw t.Error("cleaning must be \"city\" or \"contract\"");
            rules.ContractCleaning = cleaning == "contract";
            rules.CleaningM2PerPostOpen = (int)t.Integer("cleaning_m2_open", rules.CleaningM2PerPostOpen, 1, 1_000_000);
            rules.CleaningM2PerPostEnclosed = (int)t.Integer("cleaning_m2_enclosed", rules.CleaningM2PerPostEnclosed, 1, 1_000_000);
            rules.ManagerFromPosts = t.Fixed("manager_from_posts", 1000, (long)Math.Round(rules.ManagerFromPosts * 1000.0), 0, 1_000_000) / 1000f;
            rules.PassengersPerExtraCounter = (int)t.Integer("passengers_per_counter", rules.PassengersPerExtraCounter, 1, 100_000_000);
            rules.PassengersPerSecurityPost = (int)t.Integer("passengers_per_guard", rules.PassengersPerSecurityPost, 1, 100_000_000);
            rules.LegacyUndergroundJobs = (int)t.Integer("legacy_underground_jobs", rules.LegacyUndergroundJobs, 0, 10_000);
            rules.KwhPerM2Open = (int)t.Integer("kwh_m2_open", rules.KwhPerM2Open, 0, 10_000);
            rules.KwhPerM2Enclosed = (int)t.Integer("kwh_m2_enclosed", rules.KwhPerM2Enclosed, 0, 10_000);
            rules.KwhPerM2Underground = (int)t.Integer("kwh_m2_underground", rules.KwhPerM2Underground, 0, 10_000);
            rules.CoolingFactorBp = (int)t.Fixed("cooling", 10_000, rules.CoolingFactorBp, 0, 100_000);

            LuaTableReader skills = t.Table("skills");
            if (skills != null)
            {
                foreach ((string key, LuaValue _) in skills.Entries())
                {
                    if (Array.IndexOf(s_StaffSkills, key) < 0) throw skills.Error($"unknown entry '{LuaData.Clip(key)}' (expected {string.Join(", ", s_StaffSkills)})");
                }

                int total = 0;
                for (int i = 0; i < s_StaffSkills.Length; i++)
                {
                    rules.SkillsMilli[i] = (int)skills.Integer(s_StaffSkills[i], rules.SkillsMilli[i], 0, 1000);
                    total += rules.SkillsMilli[i];
                }

                if (total != 1000) throw skills.Error("the skill mix must add up to 1000");
            }

            // Full-time hours by country (#1519).
            LuaTableReader regionTable = t.Table("regions");
            if (regionTable != null)
            {
                var regions = new List<StationStaffRegion>();
                foreach ((string key, LuaValue value) in regionTable.Entries())
                {
                    LuaTableReader rt = regionTable.Child(value, key);
                    if (!rt.Has("countries")) throw rt.Error("a station staff region needs its 'countries'");
                    foreach ((string field, LuaValue _) in rt.Entries())
                    {
                        if (field != "countries" && field != "fte_hours") throw rt.Error($"unknown entry '{LuaData.Clip(field)}' (expected countries, fte_hours)");
                    }

                    regions.Add(new StationStaffRegion { Key = key, Countries = ReadCountries(rt), FteHours = (int)rt.Integer("fte_hours", rules.FteHours, 100, 8760) });
                }

                try
                {
                    rules.SetRegions(regions);
                }
                catch (ArgumentException e)
                {
                    throw regionTable.Error(e.Message);
                }
            }

            return rules;
        }
    }
}
