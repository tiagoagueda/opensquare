using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Shipping
{
    /// <summary>The cross-section of a canal bridge's trough, metres: made for one class of boats, its water level with the canal's.</summary>
    public readonly struct TroughSection
    {
        /// <summary>Half the water's width, its depth, the path or ledge beside it and the wall between them.</summary>
        public readonly float HalfWater, Depth, Path, Wall;

        public TroughSection(float halfWater, float depth, float path, float wall)
        {
            HalfWater = halfWater;
            Depth = depth;
            Path = path;
            Wall = wall;
        }

        /// <summary>Half the bridge's width, the paths included.</summary>
        public float HalfWidth => HalfWater + Wall + Path;
    }

    /// <summary>
    /// A canal carried over a valley, a road or a river in a trough (#1765): a straight, level stretch of still water between
    /// open water at one height at both ends, for one class of boats. Like a canal tunnel's (<see cref="CanalTunnels"/>) its
    /// water is a stretch of its own: it takes no part in the water simulation. Its spans are planned, priced and checked as
    /// any bridge's (<see cref="BridgeDesigner"/>), with rules in which the trough is deep enough for its boats.
    /// </summary>
    public static class CanalBridges
    {
        /// <summary>The smallest class offered, as for canal tunnels.</summary>
        public const int FirstClass = CanalTunnels.FirstClass;

        /// <summary>
        /// How much of a canal bridge's depth, from the water's surface to its underside, may be water: 4.25 m of 8.15 at
        /// Magdeburg (docs/RULESETS.md, "Where the figures of the bridges are from").
        /// </summary>
        public const float WaterShare = 0.52f;

        /// <summary>The thickness of a trough's wall, of steel and of concrete, metres.</summary>
        public const float SteelWall = 0.15f, ConcreteWall = 0.4f;

        /// <summary>The ledge outside the wall where there is no towpath, metres.</summary>
        public const float Ledge = 0.5f;

        /// <summary>The longest open cutting from the water to the edge of the valley, metres; the rest is the canal's own to dig.</summary>
        public const float LongestCutting = CanalTunnels.LongestCutting;

        /// <summary>The line is looked at every so many metres.</summary>
        public const float Step = 3f;

        /// <summary>The key a bridge's nodes and lanes are on the boats' network under, and that of its deck for the boats below it.</summary>
        public static long ShippingKey(int number) => (40L << 40) | (uint)number;

        public static long DeckKey(int number) => (41L << 40) | (uint)number;

        public static bool IsClass(int boat) => boat >= FirstClass && CanalTunnels.IsClass(boat);

        /// <summary>Whether a design carries canals, and is drawn.</summary>
        public static bool IsDesign(BridgeFormSpec form) => form != null && form.Drawn && form.Carries == BridgeLoads.Canal;

        /// <summary>The trough for a class of boats; its water is as wide and as deep as a canal tunnel's.</summary>
        public static TroughSection Section(int boat, bool twoWay, bool towpath, BridgeForm form)
        {
            CanalBoatSize b = TunnelLineProfiles.CanalBoats[boat];
            return new TroughSection(TunnelLineProfiles.CanalWaterWidth(b, twoWay) * 0.5f, TunnelLineProfiles.CanalDepth(b),
                towpath ? TunnelLineProfiles.TowpathWidth : Ledge, form == BridgeForm.CanalBridgeSteel ? SteelWall : ConcreteWall);
        }

        // The rules in force change rarely; a clone for each class is kept until they do (main thread).
        static readonly BridgeRules[] s_Rules = new BridgeRules[TunnelLineProfiles.CanalBoats.Length];
        static BridgeRules s_RulesOf;

        /// <summary>
        /// The bridge rules for a trough of this class: a canal's designs are never shallower than its water needs
        /// (<see cref="WaterShare"/>), and wherever the ground lies lower than the canal's bed it is on the bridge.
        /// </summary>
        public static BridgeRules Rules(int boat, BridgeRules rules = null)
        {
            if (rules != null) return Make(boat, rules);
            if (s_RulesOf != BridgeRules.Current)
            {
                Array.Clear(s_Rules, 0, s_Rules.Length);
                s_RulesOf = BridgeRules.Current;
            }

            return s_Rules[boat] ??= Make(boat, s_RulesOf);
        }

        static BridgeRules Make(int boat, BridgeRules rules)
        {
            BridgeRules own = rules.Clone();
            float water = TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[boat]);
            foreach (BridgeFormSpec f in own.Forms)
            {
                if (f.Carries == BridgeLoads.Canal) f.DepthLeast = Math.Max(f.DepthLeast, water / WaterShare);
            }

            own.ViaductFrom = water;
            return own;
        }

        /// <summary>Why a bridge between these waters cannot be, whatever the ground (English, marked for translation), or null.</summary>
        public static string Refusal(IReadOnlyList<Vector2> line, int boat, float levelA, float levelB)
        {
            if (!IsClass(boat)) return Translations.Mark("Unknown class of canal boat.");
            // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
            if (line == null || line.Count != 2 || Vector2.Distance(line[0], line[1]) < 1f) return Translations.Mark("A canal bridge runs straight between two ends.");
            if (float.IsNaN(levelA) || float.IsNaN(levelB))
            {
                // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
                return Translations.Mark("A canal bridge starts and ends in water: dig the canal up to the valley first.");
            }

            if (Math.Abs(levelA - levelB) > CanalTunnels.LevelApart)
            {
                return Translations.Mark("The water is not at the same height at both ends: a lock outside has to level it.");
            }

            // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
            return Vector2.Distance(line[0], line[1]) > CanalTunnels.LongestTunnel ? Translations.Mark("The canal bridge would be too long.") : null;
        }

        /// <summary>
        /// The part of the line outside the water at its two ends: the first and the last of the stations that are not in still
        /// water at the canal's height. False where the water never ends.
        /// </summary>
        public static bool Dry(IReadOnlyList<BridgeStation> stations, float level, out int first, out int last)
        {
            bool InCanal(in BridgeStation s) => s.Wet && Math.Abs(s.Water - level) <= CanalTunnels.LevelApart;
            first = 0;
            last = stations.Count - 1;
            while (first < stations.Count && InCanal(stations[first])) first++;
            while (last >= 0 && InCanal(stations[last])) last--;
            return first < last;
        }

        /// <summary>
        /// Plans a canal's bridges over stations outside its water (<see cref="Dry"/>). <paramref name="form"/> is the design asked
        /// for, or <see cref="BridgeForm.Standard"/> for the cheapest that can be built there; <paramref name="used"/> is the
        /// one it has. Where none can, the plan of the one with the longest span says why.
        /// </summary>
        public static BridgeDesign Design(IReadOnlyList<BridgeStation> stations, Func<float, IReadOnlyList<BridgeObstacle>> obstacles, int boat, bool twoWay, bool towpath,
            BridgeForm form, int year, BridgeRules rules, out BridgeForm used)
        {
            BridgeDesign best = null, failed = null;
            float longest = 0f;
            used = form;
            foreach (BridgeFormSpec f in rules.Forms)
            {
                if (!IsDesign(f) || (form != BridgeForm.Standard && f.Form != form)) continue;
                float half = Section(boat, twoWay, towpath, f.Form).HalfWidth;
                BridgeDesign plan = BridgeDesigner.Design(stations, obstacles?.Invoke(half), 2f * half, new BridgeWish(BridgeStyle.Girder, f.Form, loads: BridgeLoads.Canal, year: year), rules);
                if (plan.Valid ? best == null || plan.Cost < best.Cost : best == null && f.MaxSpan > longest)
                {
                    used = f.Form;
                    if (plan.Valid) best = plan;
                    else (failed, longest) = (plan, f.MaxSpan);
                }
            }

            return best ?? failed ?? new BridgeDesign();
        }

        /// <summary>
        /// Why the bridge as planned cannot be (English, marked for translation), or null. <paramref name="from"/> and
        /// <paramref name="to"/> are where the water ends, metres along the line.
        /// </summary>
        public static string Refusal(BridgeDesign design, float from, float to, bool twoWay)
        {
            if (design.Structures.Count == 0)
            {
                // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
                return Translations.Mark("There is no valley, road or water to cross here: dig an open canal.");
            }

            float start = design.Structures[0].From, end = design.Structures[design.Structures.Count - 1].To;
            if (start - from > LongestCutting || to - end > LongestCutting)
            {
                // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
                return Translations.Mark("The water ends too far from the valley: dig the canal closer first.");
            }

            // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
            return !twoWay && to - from > CanalTunnels.LongestOneWay ? Translations.Mark("A canal bridge this long must be wide enough for two boats.") : null;
        }

        /// <summary>Its price and that of the stop gates at its two ends, cents.</summary>
        public static long CostCents(BridgeDesign design, in TroughSection section) => (long)Math.Round(design.Cost * 100.0) + GatesCents(section);

        /// <summary>
        /// A stop gate at each end, at a canal's own price for one: shut, they keep the canal's water in when the trough is
        /// emptied or breaks, as at Pontcysyllte, whose ends are closed to drain it.
        /// </summary>
        public static long GatesCents(in TroughSection section) => 2L * WaterworksDesign.CanalGateCents(2f * section.HalfWater, section.Depth);

        /// <summary>What its spans cost to keep a year, cents: each square metre at its design's rate, more as the bridge ages.</summary>
        public static long UpkeepCentsPerYear(IReadOnlyList<BridgeSpan> spans, float halfWidth, double ageYears)
        {
            long cents = 0;
            foreach (BridgeSpan s in spans) cents += BridgeUpkeep.Current.UpkeepPerYearCents(s.Type, s.Length * 2.0 * halfWidth, ageYears, s.Form);
            return cents;
        }

        /// <summary>Puts a bridge on the boats' network: a slow canal lane between its ends, each joined to the water near it. Returns the lane, or -1. Over its water is the open sky.</summary>
        public static int Link(WaterwayNetwork net, int number, IReadOnlyList<Vector2> line, int boat, bool twoWay, float reach = 300f) =>
            CanalTunnels.LinkAs(net, ShippingKey(number), line, boat, twoWay, reach);

        /// <summary>Whether there is water for boats near both its ends to join it to: without, linking it again would change nothing.</summary>
        public static bool CanJoin(WaterwayNetwork net, int number, IReadOnlyList<Vector2> line, int boat, float reach = 300f)
        {
            float depth = TunnelLineProfiles.CanalDepth(TunnelLineProfiles.CanalBoats[boat]) + 0.01f;
            return CanalTunnels.Near(net, line[0], depth, ShippingKey(number), reach).Count > 0 && CanalTunnels.Near(net, line[line.Count - 1], depth, ShippingKey(number), reach).Count > 0;
        }

        /// <summary>Whether both its ends are still joined to other water.</summary>
        public static bool Joined(WaterwayNetwork net, int number) => CanalTunnels.JoinedAs(net, ShippingKey(number));
    }
}
