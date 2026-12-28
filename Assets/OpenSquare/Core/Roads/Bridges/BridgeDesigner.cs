using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// Works out the bridges along a road from its profile: where it must be on
    /// structures (high above the ground, over water, over anything it passes
    /// over), where piers can stand, how long each span is, which bridge type
    /// carries it, whether the deck clears what is under it, and the price.
    ///
    /// Plain arithmetic in a fixed order, with no Unity types, so every machine
    /// gets the same bridges and the design is tested without the engine.
    /// </summary>
    public static class BridgeDesigner
    {
        /// <summary>
        /// The bridges along a road. <paramref name="stations"/> run along the road
        /// in order; <paramref name="obstacles"/> are what it passes over besides
        /// water (the stations already say where the water is). <paramref name="width"/>
        /// is the deck's width. <paramref name="sites"/> finds places for piers among the
        /// streets below (null: none are looked for), and <paramref name="ends"/> says what
        /// stands at the road's own ends (left out: they are the caller's to check, as with <see cref="BridgeEnds.BothStanding"/>).
        /// <paramref name="water"/> is the water under it when it is a piece of a longer crossing (<see cref="WaterCrossing.On"/>), read from its own stations when null.
        /// </summary>
        public static BridgeDesign Design(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float width,
            BridgeStyle style = BridgeStyle.Auto, BridgeRules rules = null, IPierSites sites = null, BridgeEnds? ends = null,
            IReadOnlyList<BridgeObstacle> water = null) => Design(stations, obstacles, width, new BridgeWish(style), rules, sites, ends, water);

        /// <summary>
        /// As <see cref="Design(IReadOnlyList{BridgeStation}, IReadOnlyList{BridgeObstacle}, float, BridgeStyle, BridgeRules, IPierSites, BridgeEnds?, IReadOnlyList{BridgeObstacle})"/>
        /// with a design within the type, a form of pier, and what the bridges carry and in which year (#1765): the game's own
        /// pick keeps to the designs that may carry it and are built by then, and a chosen one that may not is refused.
        /// </summary>
        public static BridgeDesign Design(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float width,
            in BridgeWish wish, BridgeRules rules = null, IPierSites sites = null, BridgeEnds? ends = null, IReadOnlyList<BridgeObstacle> water = null)
        {
            rules ??= BridgeRules.Current;
            width = 2f * wish.DeckHalf(width * 0.5f, rules);
            BridgeDesign design = Once(stations, obstacles, width, wish, rules, sites, ends, water);
            return wish.Style == BridgeStyle.Auto && wish.MayOpen && !wish.AsBefore ? Opening(stations, obstacles, width, wish, rules, sites, ends, water, design) : design;
        }

        /// <summary>
        /// Where a bridge that stands still would be too low for the ships of one channel, and nothing else is wrong with it:
        /// the cheapest with a span that opens over that channel (#1765), if one of them can be built. Else the design as it was.
        /// </summary>
        static BridgeDesign Opening(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float width, in BridgeWish wish,
            BridgeRules rules, IPierSites sites, BridgeEnds? ends, IReadOnlyList<BridgeObstacle> water, BridgeDesign design)
        {
            if (design.Issues.Count != 1 || design.Issues[0].Kind != BridgeIssueKind.LowClearance || design.Issues[0].Over != ObstacleKind.Channel) return design;
            float at = design.Issues[0].At;
            BridgeDesign best = null;
            foreach (BridgeFormSpec form in rules.Forms)
            {
                if (!BridgeChoice.MayOpen(form, wish)) continue;
                BridgeWish opens = wish;
                (opens.Style, opens.Form) = (form.Family.Style(), form.Form);
                BridgeDesign one = Once(stations, obstacles, width, opens, rules, sites, ends, water);
                if (one.Valid && SpanAt(one, at, out BridgeSpan over) && over.Type.IsMovable() && (best == null || one.Cost < best.Cost)) best = one;
            }

            if (best == null) return design;
            foreach (BridgeStructure structure in best.Structures)
            {
                for (int i = 0; i < structure.Spans.Count; i++)
                {
                    BridgeSpan span = structure.Spans[i];
                    if (!span.Type.IsMovable()) continue;
                    span.Why = BridgeWhy.Ships;
                    structure.Spans[i] = span;
                }
            }

            return best;
        }

        static BridgeDesign Once(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float width, in BridgeWish wish, BridgeRules rules,
            IPierSites sites, BridgeEnds? ends, IReadOnlyList<BridgeObstacle> water)
        {
            var design = new BridgeDesign();
            int n = stations?.Count ?? 0;
            if (n < 2)
            {
                return design;
            }

            var all = new List<BridgeObstacle>();
            if (obstacles != null)
            {
                all.AddRange(obstacles);
            }

            if (water != null) all.AddRange(water);
            else AddWater(stations, rules, all);
            List<BridgeObstacle> channels = null;
            if (wish.Style.IsMovable())
            {
                channels = all.FindAll(o => o.Kind == ObstacleKind.Channel);
                OpenForBoats(all, rules);
            }

            foreach ((float from, float to) in Runs(stations, all, rules))
            {
                BridgeStructure structure = Structure(stations, all, from, to, width, wish, rules, design.Issues, sites);
                AddEnds(stations, all, structure, ends ?? BridgeEnds.BothStanding, rules, design.Issues, sites);
                foreach (Stretch s in Stretches(all, from, to, rules, null, rules.PierMargin))
                {
                    if (s.Gap && s.Length > design.LongestGap) MeasureGap(stations, all, s, rules, sites, design);
                }

                design.Structures.Add(structure);
            }

            CheckDesign(wish, width, rules, design);
            CheckClearances(stations, all, design, rules);
            if (channels != null) CheckOpen(stations, channels, width, design, rules);
            return design;
        }

        /// <summary>A span that opens only so far (a tilting bridge) must let the boats of its channel's class through when it is open.</summary>
        static void CheckOpen(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> channels, float width, BridgeDesign design, BridgeRules rules)
        {
            foreach (BridgeObstacle channel in channels)
            {
                float at = (channel.From + channel.To) * 0.5f;
                if (!SpanAt(design, at, out BridgeSpan span) || span.Form != BridgeForm.Tilt || !rules.FormOf(span.Type, span.Form).BentOnly) continue;
                float open = rules.OpenClearance(span, Underside(stations, span, at, rules), width, Bow(stations, span.From, span.To));
                if (channel.Top - open > 0.05f) design.Issues.Add(new BridgeIssue { Kind = BridgeIssueKind.LowClearance, At = at, Short = channel.Top - open, Over = ObstacleKind.Channel });
            }
        }

        /// <summary>A design the player chose that may not carry this road, is not built yet, or is too narrow or too short in all, whatever the spans.</summary>
        static void CheckDesign(in BridgeWish wish, float width, BridgeRules rules, BridgeDesign design)
        {
            BridgeFormSpec chosen = wish.Chosen(rules);
            if (chosen == null || design.Structures.Count == 0) return;
            if (BridgeChoice.Refusal(chosen, 0f, wish.Loads, wish.Year, !chosen.BentOnly, width) is BridgeIssue refusal)
            {
                refusal.At = (design.Structures[0].From + design.Structures[0].To) * 0.5f;
                design.Issues.Add(refusal);
            }

            if (chosen.MostLength <= 0f) return;
            foreach (BridgeStructure s in design.Structures)
            {
                if (s.Length <= chosen.MostLength + 1e-3f) continue;
                design.Issues.Add(new BridgeIssue
                {
                    Kind = BridgeIssueKind.TooLongInAll, At = (s.From + s.To) * 0.5f, Short = s.Length - chosen.MostLength, Type = chosen.Family, Form = chosen.Form,
                });
            }
        }

        // ------------------------------------------------------------------ water

        /// <summary>
        /// The water the road crosses, as obstacles: each stretch of water must be
        /// cleared by the freeboard; water too narrow for boats is spanned without
        /// piers; navigable water keeps a channel free of piers over its deepest
        /// part, with its class's headroom.
        /// </summary>
        public static void AddWater(IReadOnlyList<BridgeStation> stations, BridgeRules rules, List<BridgeObstacle> into)
        {
            int n = stations.Count;
            int i = 0;
            while (i < n)
            {
                if (!stations[i].Wet)
                {
                    i++;
                    continue;
                }

                int a = i;
                float surface = float.MinValue;
                int deepest = i;
                while (i < n && stations[i].Wet)
                {
                    surface = Math.Max(surface, stations[i].Water);
                    if (stations[i].Ground < stations[deepest].Ground)
                    {
                        deepest = i;
                    }

                    i++;
                }

                int b = i - 1;

                // The channel follows the deepest water: the middle of the stations within half a metre of the deepest.
                float centreSum = 0f;
                int centreCount = 0;
                for (int k = a; k <= b; k++)
                {
                    if (stations[k].Ground <= stations[deepest].Ground + 0.5f)
                    {
                        centreSum += stations[k].Along;
                        centreCount++;
                    }
                }

                float from = a > 0 ? (stations[a - 1].Along + stations[a].Along) * 0.5f : stations[a].Along;
                float to = b < n - 1 ? (stations[b].Along + stations[b + 1].Along) * 0.5f : stations[b].Along;
                float wide = to - from;
                BridgeRules.NavigationClass? navigation = rules.NavigationFor(wide);

                into.Add(new BridgeObstacle(ObstacleKind.Water, from, to, surface + rules.Freeboard, noPiers: navigation == null));
                if (navigation != null)
                {
                    BridgeRules.NavigationClass c = navigation.Value;
                    float channel = Math.Min(wide * c.ChannelShare, c.MaxChannel);
                    float centre = Math.Max(from + channel * 0.5f, Math.Min(to - channel * 0.5f, centreSum / centreCount));
                    into.Add(new BridgeObstacle(ObstacleKind.Channel, centre - channel * 0.5f, centre + channel * 0.5f, surface + c.Clearance, noPiers: true));
                }
            }
        }

        /// <summary>
        /// A movable bridge (#39) opens for the boats that do not fit under it,
        /// so its channels need only the closed headroom over the water
        /// (<see cref="BridgeRules.MovableClosedClearance"/>), not their class's.
        /// The water's own obstacle (surface plus freeboard) still gives the level.
        /// </summary>
        internal static void OpenForBoats(List<BridgeObstacle> obstacles, BridgeRules rules)
        {
            for (int i = 0; i < obstacles.Count; i++)
            {
                BridgeObstacle c = obstacles[i];
                if (c.Kind != ObstacleKind.Channel) continue;
                foreach (BridgeObstacle w in obstacles)
                {
                    if (w.Kind != ObstacleKind.Water || w.To < c.From || w.From > c.To) continue;
                    float closed = w.Top - rules.Freeboard + Math.Max(rules.Freeboard, rules.MovableClosedClearance);
                    c.Top = Math.Min(c.Top, closed);
                    obstacles[i] = c;
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ where

        /// <summary>
        /// Stretches on structures: where the road is high above the ground, over
        /// water, or over an obstacle; each runs one station further at both ends,
        /// onto the abutments. Stretches closer than the shortest span are joined.
        /// </summary>
        static List<(float from, float to)> Runs(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, BridgeRules rules)
        {
            int n = stations.Count;
            var on = new bool[n];
            for (int i = 0; i < n; i++)
            {
                on[i] = stations[i].Deck - stations[i].Ground >= rules.ViaductFrom || stations[i].Wet;
            }

            foreach (BridgeObstacle o in obstacles)
            {
                for (int i = 0; i < n; i++)
                {
                    float lo = stations[Math.Max(0, i - 1)].Along, hi = stations[Math.Min(n - 1, i + 1)].Along;
                    if (o.From <= hi && o.To >= lo)
                    {
                        on[i] = true;
                    }
                }
            }

            var runs = new List<(float, float)>();
            int k = 0;
            while (k < n)
            {
                if (!on[k])
                {
                    k++;
                    continue;
                }

                int a = k;
                while (k < n && on[k]) k++;
                int b = k - 1;
                float from = stations[Math.Max(0, a - 1)].Along, to = stations[Math.Min(n - 1, b + 1)].Along;
                if (runs.Count > 0 && from - runs[runs.Count - 1].Item2 < rules.MinSpan)
                {
                    runs[runs.Count - 1] = (runs[runs.Count - 1].Item1, to);
                }
                else if (to - from > 1e-3f)
                {
                    runs.Add((from, to));
                }
            }

            return runs;
        }

        // ------------------------------------------------------------------ spans

        struct Stretch
        {
            public float From, To;

            /// <summary>No pier may stand inside: one span covers it.</summary>
            public bool Gap;

            public float Length => To - From;
        }

        /// <summary>
        /// One bridge. How thick its piers are is only known once its spans are: where one then stands in what no pier may
        /// stand on (the shaft at the end of a long arch, the pier beside a long truss or a span that opens), the spans are
        /// laid again with the room it takes. Never for a bridge as it was built before.
        /// </summary>
        static BridgeStructure Structure(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, float from, float to, float width,
            in BridgeWish wish, BridgeRules rules, List<BridgeIssue> issues, IPierSites sites)
        {
            float margin = PierReach(stations, from, to, width, wish, wish.Chosen(rules), rules);
            for (int round = 0; ; round++)
            {
                var found = new List<BridgeIssue>();
                BridgeStructure structure = Structure(stations, obstacles, from, to, width, wish, rules, found, sites, margin);
                float needs = wish.AsBefore ? 0f : PierInTheWay(stations, obstacles, structure, width, rules);
                if (needs > margin + 1e-3f && round < 3)
                {
                    margin = needs;
                    continue;
                }

                issues.AddRange(found);
                return structure;
            }
        }

        /// <summary>The margin (<see cref="PierReach"/>) that would keep the piers of a bridge out of what none may stand on, metres; 0 where none stands in it.</summary>
        static float PierInTheWay(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, BridgeStructure structure, float width, BridgeRules rules)
        {
            float needs = 0f;
            foreach (float pier in structure.Piers)
            {
                if (structure.Placed.Exists(p => Math.Abs(p.Along - pier) < 0.05f) || !BridgePiers.SpansAt(structure.Spans, pier, out BridgeSpan span, out BridgeSpan other)) continue;
                float reach = BridgePontoon.Floats(span, other, width, stations[Nearest(stations, pier)].LowWaterDepth) ? new BridgePontoon(width, Math.Min(span.Length, other.Length)).Along * 0.5f
                    : AlongRoad(span, other, width * 0.5f, DeckAt(stations, pier) - GroundAt(stations, pier), rules, BridgePiers.TowerAt(structure.Spans, pier));
                foreach (BridgeObstacle o in obstacles)
                {
                    if (o.NoPiers && pier + reach > o.From && pier - reach < o.To) needs = Math.Max(needs, reach + rules.PierMargin * 0.6f);
                }
            }

            return needs;
        }

        /// <summary>How far a pier reaches along the road on either side of its middle, metres: the block an arch springs from, or the feet of its form.</summary>
        static float AlongRoad(in BridgeSpan span, in BridgeSpan other, float halfWidth, float above, BridgeRules rules, bool tower)
        {
            BridgePierForm form = BridgePiers.Between(span, other, halfWidth, above, rules, out PierBrief brief, tower);
            float reach = brief.HalfAlong;
            if (BridgePiers.ArchBlock(span, other, halfWidth, rules, out PierFoot block, out _, above)) reach = block.HalfAlong;
            if (BridgePiers.IsVault(span) || BridgePiers.IsVault(other)) return reach;
            var feet = new List<PierFoot>();
            BridgePiers.Feet(form, brief, feet);
            foreach (PierFoot f in feet) reach = Math.Max(reach, Math.Abs(f.Along) + f.HalfAlong);
            return reach;
        }

        static BridgeStructure Structure(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, float from, float to, float width,
            in BridgeWish wish, BridgeRules rules, List<BridgeIssue> issues, IPierSites sites, float margin)
        {
            // One arch the player chose springs from where the ground is low enough: its span is fixed first.
            BridgeFormSpec forced = wish.Chosen(rules);
            bool archRegion = false;
            float archFrom = 0f, archTo = 0f;
            if (forced != null && forced.Family == BridgeType.Arch && forced.Fill == BridgeFill.OneMain && forced.Place != BridgeArchPlace.Over)
            {
                archRegion = ArchRegion(stations, from, to, forced, rules, out archFrom, out archTo);
            }

            List<Stretch> stretches = Stretches(obstacles, from, to, rules, archRegion ? (archFrom, archTo) : ((float, float)?)null, margin);
            var structure = new BridgeStructure { From = from, To = to };

            // Free stretches get evenly spaced piers; gaps are one span each.
            var spans = new List<(float from, float to)>();
            var placed = new List<PlacedPier>();
            var cramped = new List<(float from, float to)>(); // stretches along a street where places were looked for
            var rows = new List<(BridgeFormSpec form, BridgeWhy why)>(); // where the game picks every span: one design for a whole stretch; one entry for each span
            foreach (Stretch s in stretches)
            {
                if (s.Gap)
                {
                    float most = PlainReach(forced, rules);
                    if (sites == null || s.Length <= most + 1e-3f || !OverRoads(obstacles, s.From, s.To))
                    {
                        spans.Add((s.From, s.To));
                        rows.Add(default);
                        continue;
                    }

                    // Along a street or slanting over one: piers in its median, beside it or astride it (#1765).
                    int before = placed.Count;
                    PierGaps.Fill(s.From, s.To, SpacingOf(forced, MeanHeight(stations, s.From, s.To), rules), most, rules.MinSpan, sites, placed);
                    float at = s.From;
                    for (int k = before; k < placed.Count; k++)
                    {
                        spans.Add((at, placed[k].Along));
                        rows.Add(default);
                        at = placed[k].Along;
                    }

                    spans.Add((at, s.To));
                    rows.Add(default);
                    cramped.Add((s.From, s.To));
                    continue;
                }

                float up = MeanHeight(stations, s.From, s.To);
                if (forced != null && forced.TowerSpan > 0f && AddTowerSpans(s.From, s.To, forced, spans))
                {
                    while (rows.Count < spans.Count) rows.Add(default);
                    continue;
                }

                BridgeFormSpec first = forced != null ? null : BridgeChoice.Row(rules, s.Length, width, up, wish, Straight(stations, s.From, s.To, rules), to - from,
                    (form, n) => RowFits(stations, obstacles, s, form, n, up, rules));
                float spacing = first != null ? first.Spacing(rules, up) : SpacingOf(forced, up, rules);
                int count = BridgeChoice.SpansOf(s.Length, spacing);
                (BridgeFormSpec form, BridgeWhy why) row = (first, BridgeWhy.Usual);
                if (first == null && forced == null && !wish.AsBefore)
                {
                    row.form = BridgeChoice.Best(rules, s.Length / count, width, up, wish, RowStraight(stations, s, count, rules), to - from,
                        form => RowFits(stations, obstacles, s, form, count, up, rules), form => RowClears(stations, obstacles, s, form, count, rules), out row.why, row: true);
                }

                for (int k = 0; k < count; k++) rows.Add(row);
                for (int k = 0; k < count; k++)
                {
                    spans.Add((s.From + s.Length * k / count, k == count - 1 ? s.To : s.From + s.Length * (k + 1) / count));
                }
            }

            int main = -1;
            if (archRegion)
            {
                float middle = (archFrom + archTo) * 0.5f;
                main = spans.FindIndex(x => x.from <= middle && x.to >= middle);
            }
            else if (forced != null && forced.Fill == BridgeFill.Channel)
            {
                // The movable span is the one over the navigation channel (the widest one); without boats, the longest.
                main = ChannelSpan(spans, obstacles);
                if (main < 0) main = GrowMain(spans, forced);
            }
            else if (forced != null && forced.Fill != BridgeFill.EverySpan)
            {
                main = GrowMain(spans, forced, central: forced.SideShare > 0f || forced.Fill == BridgeFill.SeveralMains);
            }

            var mains = new List<bool>(spans.Count);
            if (main >= 0 && (forced.SideShare > 0f || forced.Fill == BridgeFill.SeveralMains))
            {
                BridgeChoice.LayMains(spans, main, forced, forced.Fill == BridgeFill.SeveralMains, mains);
            }
            else
            {
                for (int i = 0; i < spans.Count; i++) mains.Add(i == main);
            }

            for (int i = 0; i < spans.Count; i++)
            {
                (float a, float b) = spans[i];
                float length = b - a;
                float height = MeanHeight(stations, a, b);
                bool straight = Straight(stations, a, b, rules);
                bool side = IsSideOf(spans, mains, i, forced);
                bool chosen = forced != null && (forced.Fill == BridgeFill.EverySpan || mains[i] || side || (straight && IsAnchorArm(spans, mains, i, forced)));
                BridgeWhy why = BridgeWhy.Asked;
                BridgeFormSpec design = chosen ? forced : null;
                if (forced == null) (design, why) = rows[i];
                design ??= BridgeChoice.Best(rules, length, width, height, wish, straight, to - from,
                    arch => ArchFitsUnder(stations, obstacles, a, b, rules, arch.Form), form => Clears(stations, obstacles, a, b, form, rules), out why);
                BridgeType type = design.Family;
                // What floats is as high as it is over the water, however deep that is.
                if (design.Form == BridgeForm.Floating) height = MeanHeight(stations, a, b, afloat: true);
                if (length > design.MaxSpan + 1e-3f)
                {
                    if (!NoRoom(cramped, a, b, length - design.MaxSpan, issues)) issues.Add(new BridgeIssue
                    {
                        Kind = chosen ? BridgeIssueKind.StyleCannotSpan : BridgeIssueKind.SpanTooLong, At = (a + b) * 0.5f, Short = length - design.MaxSpan, Type = type, Form = design.Form,
                    });
                }
                else if (chosen && design.StraightOnly && !straight)
                {
                    issues.Add(new BridgeIssue { Kind = BridgeIssueKind.NotStraight, At = (a + b) * 0.5f, Type = type, Form = design.Form });
                }
                else if (chosen && design.BentOnly && !MovableMotion.Bows(Bow(stations, a, b), width * 0.5f))
                {
                    issues.Add(new BridgeIssue { Kind = BridgeIssueKind.NotBent, At = (a + b) * 0.5f, Type = type, Form = design.Form });
                }

                bool above = type == BridgeType.Arch && design.Place != BridgeArchPlace.Under
                    && (design.Place == BridgeArchPlace.Over || chosen && !ArchFitsUnder(stations, obstacles, a, b, rules, design.Form));

                // One pylon stands where the longer rest of the bridge can hold its stays back; the side spans of a row hang from the pylon beside them.
                if (chosen && design.Form == BridgeForm.OnePylon) above = to - b > a - from + 1e-3f;
                if (side) above = true;

                // A row of arches may run into the banks at its ends; one arch needs its whole rise, and none may come down on what it crosses.
                if (chosen && type == BridgeType.Arch && design.Place == BridgeArchPlace.Under
                    && !ArchFitsUnder(stations, obstacles, a, b, rules, design.Form, overObstaclesOnly: design.Fill == BridgeFill.EverySpan))
                {
                    issues.Add(new BridgeIssue { Kind = BridgeIssueKind.NoRoomUnder, At = (a + b) * 0.5f, Type = type, Form = design.Form });
                }

                // One that rises through the deck comes down beside it near its ends.
                if (chosen && above && design.BelowShare > 0f && !ArchFitsUnder(stations, obstacles, a, b, rules, design.Form, overObstaclesOnly: true, above: true))
                {
                    issues.Add(new BridgeIssue { Kind = BridgeIssueKind.NoRoomUnder, At = (a + b) * 0.5f, Type = type, Form = design.Form });
                }

                structure.Spans.Add(new BridgeSpan(a, b, type, above, design.Form, wish.Pier) { Why = why });
                structure.Cost += rules.SpanCost(type, length, width, height, design.Form, wish.Loads);
                if (type.IsMovable())
                {
                    structure.Cost += rules.MovableMachineryCost;
                }
                structure.DeckArea += length * (double)width;
                if (type != BridgeType.Viaduct)
                {
                    structure.LongSpanDeckArea += length * (double)width;
                }
            }

            for (int i = 1; i < structure.Spans.Count; i++)
            {
                float pier = structure.Spans[i].From;
                // A main span may have grown over some of the placed piers: only those still standing are kept.
                foreach (PlacedPier p in placed)
                {
                    if (Math.Abs(p.Along - pier) >= 1e-3f) continue;
                    structure.Placed.Add(p);

                    // The spans that came of it may be deeper there than was thought when its beam was found room for.
                    if (p.DeckRoom <= 0f || !BridgePiers.SpansAt(structure.Spans, pier, out BridgeSpan span, out BridgeSpan other)) continue;
                    float over = BridgePiers.DepthOver(span, other, rules) - p.DeckRoom;
                    if (over > OverheadClearance.Tolerance) issues.Add(new BridgeIssue { Kind = BridgeIssueKind.LowClearance, At = pier, Short = over, Over = ObstacleKind.Road });
                }

                // A pontoon floats: no pier under it, and no foundation in the water.
                if (BridgePontoon.Floats(structure.Spans[i - 1], structure.Spans[i], width, stations[Nearest(stations, pier)].LowWaterDepth)) continue;
                structure.PierMetres += Math.Max(0f, DeckAt(stations, pier) - GroundAt(stations, pier));
                if (WetAt(stations, pier))
                {
                    structure.PiersInWater++;
                }
            }

            structure.Cost += structure.PiersInWater * rules.WaterPierCost;
            return structure;
        }

        /// <summary>How far apart piers stand where they may stand anywhere: as the chosen design has them when every span is of it, else a plain viaduct's.</summary>
        static float SpacingOf(BridgeFormSpec forced, float height, BridgeRules rules) =>
            forced != null && forced.Fill == BridgeFill.EverySpan ? forced.Spacing(rules, height) : rules.SpacingAt(height);

        /// <summary>How deep the deck is over the piers placed for a street below, metres: as the chosen design has it when every span is of it, else a plain viaduct's.</summary>
        public static float DeckOverPier(in BridgeWish wish, BridgeRules rules)
        {
            BridgeFormSpec forced = wish.Chosen(rules);
            return forced != null && forced.Fill == BridgeFill.EverySpan
                ? rules.DepthOverPier(forced.Family, PlainReach(forced, rules), forced.Form)
                : rules.DepthOverPier(BridgeType.Viaduct, rules.MaxSpanOf(BridgeType.Viaduct));
        }

        /// <summary>
        /// How far the piers keep their middle from what no pier may stand on: the rules' margin, and as much more as the feet
        /// of the form asked for, or of the chosen design's, reach further along the road than a wall's (a tall steel tower's legs lean out).
        /// </summary>
        static float PierReach(IReadOnlyList<BridgeStation> stations, float from, float to, float width, in BridgeWish wish, BridgeFormSpec forced, BridgeRules rules)
        {
            float tallest = 0f, wall = rules.PierMargin * 0.4f, reach = wall;
            foreach (BridgeStation s in stations)
            {
                if (s.Along >= from && s.Along <= to) tallest = Math.Max(tallest, s.Deck - s.Ground);
            }

            var feet = new List<PierFoot>();
            BridgePiers.Feet(BridgePiers.Resolve(wish.Pier, forced, width * 0.5f), new PierBrief(width * 0.5f, tallest, wall), feet);
            foreach (PierFoot f in feet) reach = Math.Max(reach, Math.Abs(f.Along) + f.HalfAlong);
            return rules.PierMargin + reach - wall;
        }

        /// <summary>The longest gap spanned without looking for places for piers in it: a plain viaduct span, or the chosen design's usual one.</summary>
        static float PlainReach(BridgeFormSpec forced, BridgeRules rules) =>
            forced == null || forced.Fill != BridgeFill.EverySpan ? rules.MaxSpanOf(BridgeType.Viaduct) : forced.Family == BridgeType.Viaduct ? forced.MaxSpan : forced.MainSpan;

        /// <summary>Counts a stretch no ordinary pier may stand in towards the longest gap a design must span; along a street, only what is left between the piers that find room there (#1765).</summary>
        static void MeasureGap(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, in Stretch s, BridgeRules rules, IPierSites sites, BridgeDesign design)
        {
            var piers = new List<PlacedPier>();
            float most = PlainReach(null, rules);
            if (sites != null && s.Length > most + 1e-3f && OverRoads(obstacles, s.From, s.To))
            {
                PierGaps.Fill(s.From, s.To, rules.SpacingAt(MeanHeight(stations, s.From, s.To)), most, rules.MinSpan, sites, piers);
            }

            float at = s.From;
            for (int k = 0; k <= piers.Count; k++)
            {
                float to = k < piers.Count ? piers[k].Along : s.To;
                if (to - at > design.LongestGap)
                {
                    design.LongestGap = to - at;
                    design.GapStraight = Straight(stations, at, to, rules);
                }

                at = to;
            }
        }

        /// <summary>Whether only roads and tracks keep piers out of a stretch, not water, a building or anything else.</summary>
        static bool OverRoads(List<BridgeObstacle> obstacles, float from, float to)
        {
            bool road = false;
            foreach (BridgeObstacle o in obstacles)
            {
                if (o.NoPiers && o.To > from && o.From < to) road |= o.Kind == ObstacleKind.Road || o.Kind == ObstacleKind.Rail;
            }

            return road;
        }

        /// <summary>Adds the issue for a span too long over a street where no place for a pier was found; false when the span is not over one.</summary>
        static bool NoRoom(List<(float from, float to)> cramped, float a, float b, float over, List<BridgeIssue> issues)
        {
            foreach ((float from, float to) in cramped)
            {
                if (a < to - 1e-3f && b > from + 1e-3f)
                {
                    issues.Add(new BridgeIssue { Kind = BridgeIssueKind.NoRoomForPiers, At = (a + b) * 0.5f, Short = over, Over = ObstacleKind.Road });
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The piers under a bridge's ends in the air (#1765), where the road is drawn on from later or meets another: a pier
        /// that would stand on a building or in the shipping channel, or on a road or railway with no room for one beside or
        /// between its lanes, is an issue, and one is counted and priced as any other, once where two pieces meet. An end on the bank has its abutment, in the price of the deck.
        /// </summary>
        static void AddEnds(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, BridgeStructure structure, BridgeEnds ends,
            BridgeRules rules, List<BridgeIssue> issues, IPierSites sites)
        {
            void End(float along, BridgeEnd stands)
            {
                float height = DeckAt(stations, along) - GroundAt(stations, along);
                if (stands == BridgeEnd.Standing || !ViaductRamps.Aloft(height, 0f, rules)) return;
                foreach (BridgeObstacle o in obstacles)
                {
                    // Water too narrow for boats may have a pier at the end of what is drawn so far.
                    if (!o.NoPiers || o.Kind == ObstacleKind.Water || along <= o.From - rules.PierMargin || along >= o.To + rules.PierMargin) continue;
                    if (sites != null && sites.At(along, out PlacedPier placed)) structure.Placed.Add(placed);
                    else issues.Add(new BridgeIssue { Kind = BridgeIssueKind.EndOnObstacle, At = along, Over = o.Kind });
                    break;
                }

                if (stands != BridgeEnd.New) return;
                structure.PierMetres += height;
                if (!WetAt(stations, along)) return;
                structure.PiersInWater++;
                structure.Cost += rules.WaterPierCost;
            }

            if (Math.Abs(structure.From - stations[0].Along) < 1e-3f) End(structure.From, ends.Start);
            if (Math.Abs(structure.To - stations[stations.Count - 1].Along) < 1e-3f) End(structure.To, ends.End);
        }

        /// <summary>
        /// What is wrong with a bridge that stands (#1765): the obstacles it is too low over, and those one of its piers stands on
        /// (<see cref="BridgeIssueKind.EndOnObstacle"/>). For a change of what it carries or of what passes below.
        /// </summary>
        public static List<BridgeIssue> Recheck(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, BridgeDesign built, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            var all = new List<BridgeObstacle>(obstacles);
            var check = new BridgeDesign();
            check.Structures.AddRange(built.Structures);
            CheckClearances(stations, all, check, rules);
            foreach (BridgeStructure s in built.Structures)
            {
                foreach (float pier in s.Piers)
                {
                    if (s.Placed.Exists(p => Math.Abs(p.Along - pier) < 0.05f)) continue; // it stands where the street leaves room
                    foreach (BridgeObstacle o in obstacles)
                    {
                        if (!o.NoPiers || pier <= o.From - rules.PierMargin + 0.05f || pier >= o.To + rules.PierMargin - 0.05f) continue;
                        check.Issues.Add(new BridgeIssue { Kind = BridgeIssueKind.EndOnObstacle, At = pier, Over = o.Kind,
                            Short = Math.Min(pier - o.From, o.To - pier) + rules.PierMargin });
                    }
                }
            }

            return check.Issues;
        }

        /// <summary>Whether the deck of a design between two piers clears everything under it, as <see cref="CheckClearances"/> asks.</summary>
        static bool Clears(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, float a, float b, BridgeFormSpec form, BridgeRules rules)
        {
            var span = new BridgeSpan(a, b, form.Family, form: form.Form);
            foreach (BridgeObstacle o in obstacles)
            {
                float from = Math.Max(a, o.From), to = Math.Min(b, o.To);
                if (from > to) continue;
                bool Low(float x) => o.Top - Underside(stations, span, x, rules) > ClearanceSlack;
                if (Low(from) || Low(to) || Low((from + to) * 0.5f)) return false;
                foreach (BridgeStation s in stations)
                {
                    if (s.Along > from && s.Along < to && Low(s.Along)) return false;
                }
            }

            return true;
        }

        /// <summary>One of the equal spans a free stretch is cut into.</summary>
        static (float a, float b) RowSpan(in Stretch s, int k, int count) => (s.From + s.Length * k / count, k == count - 1 ? s.To : s.From + s.Length * (k + 1) / count);

        static bool RowClears(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, in Stretch s, BridgeFormSpec form, int count, BridgeRules rules)
        {
            for (int k = 0; k < count; k++)
            {
                (float a, float b) = RowSpan(s, k, count);
                if (!Clears(stations, obstacles, a, b, form, rules)) return false;
            }

            return true;
        }

        static bool RowStraight(IReadOnlyList<BridgeStation> stations, in Stretch s, int count, BridgeRules rules)
        {
            for (int k = 0; k < count; k++)
            {
                (float a, float b) = RowSpan(s, k, count);
                if (!Straight(stations, a, b, rules)) return false;
            }

            return true;
        }

        /// <summary>
        /// Whether a row of spans of a design has room under the deck, <paramref name="up"/> metres high on average. Arches
        /// need their rise there, and none may come down on what the road crosses. The rest always have; one that goes first
        /// must clear what is under it too.
        /// </summary>
        static bool RowFits(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, in Stretch s, BridgeFormSpec form, int count, float up, BridgeRules rules)
        {
            if (form.Pick.First && !RowClears(stations, obstacles, s, form, count, rules)) return false;
            if (form.Family != BridgeType.Arch) return true;
            float length = s.Length / count;
            if (up < form.RiseAt(length) + form.DepthAt(length)) return false;
            for (int k = 0; k < count; k++)
            {
                (float a, float b) = RowSpan(s, k, count);
                if (!ArchFitsUnder(stations, obstacles, a, b, rules, form.Form, overObstaclesOnly: true)) return false;
            }

            return true;
        }

        /// <summary>
        /// The free ground of a trestle (#1765): usual spans with a short one over a tower between each two, all as much
        /// shorter or longer as it takes to fill it. False where that would make them less than three quarters as long: evenly spaced then.
        /// </summary>
        static bool AddTowerSpans(float from, float to, BridgeFormSpec form, List<(float from, float to)> spans)
        {
            float length = to - from, longSpan = Math.Min(form.MainSpan, form.MaxSpan), most = form.MaxSpan / longSpan;
            int towers = Math.Max(0, (int)Math.Ceiling((length / most - longSpan) / (longSpan + form.TowerSpan) - 1e-3f));
            float scale = length / (longSpan + towers * (longSpan + form.TowerSpan));
            if (towers == 0 || scale < 0.75f) return false;
            float at = from;
            for (int k = 0; k < 2 * towers + 1; k++)
            {
                float end = k == 2 * towers ? to : from + scale * ((k / 2 + 1) * longSpan + (k + 1) / 2 * form.TowerSpan);
                spans.Add((at, end));
                at = end;
            }

            return true;
        }

        /// <summary>Whether a span beside the main one is the arm that holds a cantilever truss's main span (#1765): of the same design, at least a fifth as long.</summary>
        static bool IsAnchorArm(List<(float from, float to)> spans, List<bool> mains, int i, BridgeFormSpec form)
        {
            if (form.Form != BridgeForm.CantileverTruss) return false;
            int main = i > 0 && mains[i - 1] ? i - 1 : i < mains.Count - 1 && mains[i + 1] ? i + 1 : -1;
            return main >= 0 && spans[i].to - spans[i].from >= 0.2f * (spans[main].to - spans[main].from);
        }

        /// <summary>Whether a span is a side span beside a row of pylons: next to one of its main spans, and no longer than the design's share of it.</summary>
        static bool IsSideOf(List<(float from, float to)> spans, List<bool> mains, int i, BridgeFormSpec form)
        {
            if (form == null || form.Form != BridgeForm.SeveralPylons || form.Family != BridgeType.CableStayed || mains[i]) return false;
            int main = i > 0 && mains[i - 1] ? i - 1 : i < spans.Count - 1 && mains[i + 1] ? i + 1 : -1;
            if (main < 0) return false;
            return spans[i].to - spans[i].from <= Math.Max(0.5f, form.SideShare) * (spans[main].to - spans[main].from) + 1e-3f;
        }

        /// <summary>
        /// The structure cut at the edges of everything no pier may stand on: gaps
        /// (one span each) and free stretches between them. A free stretch shorter
        /// than the shortest span is joined to a gap next to it, or to a neighbour.
        /// </summary>
        static List<Stretch> Stretches(List<BridgeObstacle> obstacles, float from, float to, BridgeRules rules, (float a, float b)? fixedSpan, float margin)
        {
            // Zones no pier may stand in, widened by the margin, clipped and merged.
            var zones = new List<(float a, float b)>();
            foreach (BridgeObstacle o in obstacles)
            {
                if (!o.NoPiers)
                {
                    continue;
                }

                float a = Math.Max(from, o.From - margin), b = Math.Min(to, o.To + margin);
                if (b > a)
                {
                    zones.Add((a, b));
                }
            }

            if (fixedSpan.HasValue)
            {
                zones.Add((Math.Max(from, fixedSpan.Value.a), Math.Min(to, fixedSpan.Value.b)));
            }

            zones.Sort((x, y) => x.a != y.a ? x.a.CompareTo(y.a) : x.b.CompareTo(y.b));
            var merged = new List<(float a, float b)>();
            foreach ((float a, float b) z in zones)
            {
                if (merged.Count > 0 && z.a <= merged[merged.Count - 1].b)
                {
                    merged[merged.Count - 1] = (merged[merged.Count - 1].a, Math.Max(merged[merged.Count - 1].b, z.b));
                }
                else
                {
                    merged.Add(z);
                }
            }

            var stretches = new List<Stretch>();
            float at = from;
            foreach ((float a, float b) in merged)
            {
                if (a > at)
                {
                    stretches.Add(new Stretch { From = at, To = a });
                }

                stretches.Add(new Stretch { From = a, To = b, Gap = true });
                at = b;
            }

            if (to > at)
            {
                stretches.Add(new Stretch { From = at, To = to });
            }

            // Fold free stretches too short for a span into a neighbouring gap (or any neighbour).
            bool changed = true;
            while (changed && stretches.Count > 1)
            {
                changed = false;
                for (int i = 0; i < stretches.Count; i++)
                {
                    Stretch s = stretches[i];
                    if (s.Gap || s.Length >= rules.MinSpan || (fixedSpan.HasValue && Touches(s, fixedSpan.Value)))
                    {
                        continue;
                    }

                    bool prevGap = i > 0 && stretches[i - 1].Gap, nextGap = i < stretches.Count - 1 && stretches[i + 1].Gap;
                    int into = prevGap ? i - 1 : nextGap ? i + 1 : i > 0 ? i - 1 : i + 1;
                    Stretch t = stretches[into];
                    t.From = Math.Min(t.From, s.From);
                    t.To = Math.Max(t.To, s.To);
                    stretches[into] = t;
                    stretches.RemoveAt(i);
                    changed = true;
                    break;
                }
            }

            // Two gaps now touching are still two spans with a pier between them, unless one is too short.
            for (int i = stretches.Count - 1; i > 0; i--)
            {
                if (stretches[i].Gap && stretches[i - 1].Gap && Math.Min(stretches[i].Length, stretches[i - 1].Length) < rules.MinSpan)
                {
                    Stretch t = stretches[i - 1];
                    t.To = stretches[i].To;
                    stretches[i - 1] = t;
                    stretches.RemoveAt(i);
                }
            }

            return stretches;
        }

        static bool Touches(in Stretch s, (float a, float b) span) =>
            Math.Abs(s.To - span.a) < 1e-3f || Math.Abs(s.From - span.b) < 1e-3f;

        /// <summary>
        /// Where a deck arch can spring from: the stretch around the deepest ground
        /// where the ground lies at least the arch's rise under the deck. The rise
        /// depends on the span, so it is found by a few rounds of narrowing.
        /// </summary>
        static bool ArchRegion(IReadOnlyList<BridgeStation> stations, float from, float to, BridgeFormSpec arch, BridgeRules rules, out float a, out float b)
        {
            a = b = 0f;
            int deepest = -1;
            for (int k = 0; k < stations.Count; k++)
            {
                if (stations[k].Along > from && stations[k].Along < to && (deepest < 0 || stations[k].Ground < stations[deepest].Ground))
                {
                    deepest = k;
                }
            }

            if (deepest < 0)
            {
                return false;
            }

            // The longer the arch, the higher it rises and the less ground is low enough for it:
            // find the longest arch that fits the ground it springs from.
            int lo = deepest, hi = deepest;
            float Region(float length, out int l, out int h)
            {
                float springing = BridgeArchShape.Under(arch, length, false, 1f);
                bool Low(int k) => stations[k].Ground <= stations[k].Deck - springing;
                l = h = deepest;
                if (!Low(deepest))
                {
                    return -1f;
                }

                while (l > 0 && stations[l - 1].Along >= from && Low(l - 1)) l--;
                while (h < stations.Count - 1 && stations[h + 1].Along <= to && Low(h + 1)) h++;
                return stations[h].Along - stations[l].Along;
            }

            float shortest = rules.MinSpan, longest = Math.Min(to - from, arch.MaxSpan);
            if (Region(shortest, out _, out _) < shortest)
            {
                return false;
            }

            for (int round = 0; round < 24; round++)
            {
                float mid = (shortest + longest) * 0.5f;
                if (Region(mid, out _, out _) >= mid) shortest = mid;
                else longest = mid;
            }

            Region(shortest, out lo, out hi);
            a = stations[lo].Along;
            b = stations[hi].Along;
            if (b - a > arch.MaxSpan)
            {
                // A valley wider than the arch can be: over the middle of it.
                (a, b) = ((a + b - arch.MaxSpan) * 0.5f, (a + b + arch.MaxSpan) * 0.5f);
            }

            return b - a >= rules.MinSpan;
        }

        /// <summary>Whether the road runs straight between two points along it: it bows from the line between them by no more than <see cref="BridgeRules.StraightWithin"/>.</summary>
        static bool Straight(IReadOnlyList<BridgeStation> stations, float from, float to, BridgeRules rules)
        {
            float x0 = Lerp(stations, from, s => s.X), z0 = Lerp(stations, from, s => s.Z);
            float x = Lerp(stations, to, s => s.X) - x0, z = Lerp(stations, to, s => s.Z) - z0;
            float length = (float)Math.Sqrt(x * x + z * z);
            if (length < 1e-3f) return true;
            foreach (BridgeStation s in stations)
            {
                if (s.Along > from && s.Along < to && Math.Abs((s.X - x0) * z - (s.Z - z0) * x) / length > rules.StraightWithin) return false;
            }

            return true;
        }

        /// <summary>How far the road's middle between two points along it lies beside the line between them, metres: below zero on one side, above on the other.</summary>
        static float Bow(IReadOnlyList<BridgeStation> stations, float from, float to)
        {
            float x0 = Lerp(stations, from, s => s.X), z0 = Lerp(stations, from, s => s.Z), middle = (from + to) * 0.5f;
            float x = Lerp(stations, to, s => s.X) - x0, z = Lerp(stations, to, s => s.Z) - z0;
            float length = (float)Math.Sqrt(x * x + z * z);
            return length < 1e-3f ? 0f : ((Lerp(stations, middle, s => s.X) - x0) * z - (Lerp(stations, middle, s => s.Z) - z0) * x) / length;
        }

        /// <summary>The span over the middle of the widest navigation channel, or -1 when the bridge crosses none.</summary>
        static int ChannelSpan(List<(float from, float to)> spans, List<BridgeObstacle> obstacles)
        {
            float widest = 0f, middle = 0f;
            foreach (BridgeObstacle o in obstacles)
            {
                if (o.Kind == ObstacleKind.Channel && o.To - o.From > widest)
                {
                    widest = o.To - o.From;
                    middle = (o.From + o.To) * 0.5f;
                }
            }

            return widest > 0f ? spans.FindIndex(x => x.from <= middle && x.to >= middle) : -1;
        }

        /// <summary>
        /// For a signature bridge the player chose: the longest span, grown by
        /// taking in its shorter neighbour while it stays within the type's
        /// preferred main span. Returns the main span's index. With
        /// <paramref name="central"/> it starts from the one nearest the middle of
        /// the longest, so that both sides have room for more.
        /// </summary>
        static int GrowMain(List<(float from, float to)> spans, BridgeFormSpec form, bool central = false)
        {
            int main = 0;
            float centre = (spans[0].from + spans[spans.Count - 1].to) * 0.5f;
            float Off(int i) => Math.Abs((spans[i].from + spans[i].to) * 0.5f - centre);
            for (int i = 1; i < spans.Count; i++)
            {
                float longer = spans[i].to - spans[i].from - (spans[main].to - spans[main].from);
                if (longer > 1e-3f || central && longer > -1e-3f && Off(i) < Off(main) - 1e-3f)
                {
                    main = i;
                }
            }

            float limit = Math.Max(form.MainSpan, spans[main].to - spans[main].from);
            limit = Math.Min(limit, Math.Max(form.MaxSpan, spans[main].to - spans[main].from));
            while (true)
            {
                bool hasLeft = main > 0, hasRight = main < spans.Count - 1;
                if (!hasLeft && !hasRight)
                {
                    break;
                }

                float left = hasLeft ? spans[main - 1].to - spans[main - 1].from : float.MaxValue;
                float right = hasRight ? spans[main + 1].to - spans[main + 1].from : float.MaxValue;
                bool takeLeft = left <= right;
                float grown = spans[main].to - spans[main].from + (takeLeft ? left : right);
                if (grown > limit + 1e-3f)
                {
                    break;
                }

                if (takeLeft)
                {
                    spans[main - 1] = (spans[main - 1].from, spans[main].to);
                    spans.RemoveAt(main);
                    main--;
                }
                else
                {
                    spans[main] = (spans[main].from, spans[main + 1].to);
                    spans.RemoveAt(main + 1);
                }
            }

            return main;
        }

        /// <summary>
        /// Whether an arch under the deck fits: from springings on the ground at
        /// both ends, rising to the deck at mid-span, clear of the ground and of
        /// everything under it. With <paramref name="overObstaclesOnly"/> the ground and open water do not count, only
        /// what else it crosses: a row of arches ends in the banks and stands in the water. With <paramref name="above"/>
        /// the arch rises through the deck, and what of it is under the road is checked.
        /// </summary>
        public static bool ArchFitsUnder(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float from, float to, BridgeRules rules,
            BridgeForm form = BridgeForm.Standard, bool overObstaclesOnly = false, bool above = false)
        {
            float length = to - from;
            float rise = rules.ArchRise(length, form);
            BridgeFormSpec design = rules.FormOf(BridgeType.Arch, form);
            bool Clear(float x)
            {
                float u = (x - from) / length;
                float v = 2f * u - 1f;
                float arch = DeckAt(stations, x) - Math.Max(above ? design.DepthAt(length) : 0f, BridgeArchShape.Under(design, length, above, v));
                float under = overObstaclesOnly ? float.MinValue : GroundAt(stations, x), over = float.MinValue;
                foreach (BridgeObstacle o in obstacles)
                {
                    if (x < o.From || x > o.To) continue;
                    if (o.Kind != ObstacleKind.Water) over = Math.Max(over, o.Top);
                    else if (!overObstaclesOnly) under = Math.Max(under, o.Top);
                }

                // The springings stand on the ground or in the water: allow them to sit a little into it, but not
                // into the room of a road, a railway or the boats beside them (#1765).
                return under <= arch + (Math.Abs(v) > 0.9f ? rise * 0.15f : 0.05f) && over <= arch + 0.05f;
            }

            if (!Clear(from) || !Clear(to))
            {
                return false;
            }

            foreach (BridgeStation s in stations)
            {
                if (s.Along > from && s.Along < to && !Clear(s.Along))
                {
                    return false;
                }
            }

            foreach (BridgeObstacle o in obstacles)
            {
                if (o.From > from && o.From < to && !Clear(o.From)) return false;
                if (o.To > from && o.To < to && !Clear(o.To)) return false;
            }

            return true;
        }

        // ------------------------------------------------------------------ clearance

        /// <summary>How much too low a deck may be before it counts, metres.</summary>
        const float ClearanceSlack = 0.05f;

        /// <summary>Every obstacle must be cleared by the deck's underside; each shortfall is an issue.</summary>
        static void CheckClearances(IReadOnlyList<BridgeStation> stations, List<BridgeObstacle> obstacles, BridgeDesign design, BridgeRules rules)
        {
            foreach (BridgeObstacle o in obstacles)
            {
                float worst = ClearanceSlack, at = float.NaN;
                void Check(float x)
                {
                    if (!SpanAt(design, x, out BridgeSpan span))
                    {
                        return;
                    }

                    // An arch may stand in the water it crosses: only its deck keeps the freeboard there.
                    float under = o.Kind == ObstacleKind.Water && span.Type == BridgeType.Arch
                        ? DeckAt(stations, x) - rules.DepthAt(span.Type, span.Length, span.Form)
                        : Underside(stations, span, x, rules);
                    float shortBy = o.Top - under;
                    if (shortBy > worst)
                    {
                        worst = shortBy;
                        at = x;
                    }
                }

                Check(o.From);
                Check(o.To);
                Check((o.From + o.To) * 0.5f);
                foreach (BridgeStation s in stations)
                {
                    if (s.Along > o.From && s.Along < o.To)
                    {
                        Check(s.Along);
                    }
                }

                if (!float.IsNaN(at))
                {
                    design.Issues.Add(new BridgeIssue { Kind = BridgeIssueKind.LowClearance, At = at, Short = worst, Over = o.Kind });
                }
            }
        }

        /// <summary>Height of the underside over a point of a span: girders are deeper near their piers, and an arch comes down to its springings (<see cref="OverheadClearance.DepthUnder(in BridgeSpan, float, BridgeRules)"/>).</summary>
        public static float Underside(IReadOnlyList<BridgeStation> stations, in BridgeSpan span, float x, BridgeRules rules)
        {
            float u = span.Length > 1e-3f ? (x - span.From) / span.Length : 0.5f;
            return DeckAt(stations, x) - OverheadClearance.DepthUnder(span, u, rules);
        }

        static bool SpanAt(BridgeDesign design, float x, out BridgeSpan span)
        {
            foreach (BridgeStructure s in design.Structures)
            {
                foreach (BridgeSpan candidate in s.Spans)
                {
                    if (x >= candidate.From - 1e-3f && x <= candidate.To + 1e-3f)
                    {
                        span = candidate;
                        return true;
                    }
                }
            }

            span = default;
            return false;
        }

        // ------------------------------------------------------------------ profile

        static int Index(IReadOnlyList<BridgeStation> stations, float x)
        {
            int lo = 0, hi = stations.Count - 1;
            if (x <= stations[0].Along) return 0;
            if (x >= stations[hi].Along) return hi - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (stations[mid].Along <= x) lo = mid;
                else hi = mid;
            }

            return lo;
        }

        static float Lerp(IReadOnlyList<BridgeStation> stations, float x, Func<BridgeStation, float> value)
        {
            int k = Index(stations, x);
            BridgeStation a = stations[k], b = stations[Math.Min(k + 1, stations.Count - 1)];
            float run = b.Along - a.Along;
            float t = run > 1e-4f ? Math.Max(0f, Math.Min(1f, (x - a.Along) / run)) : 0f;
            return value(a) + (value(b) - value(a)) * t;
        }

        /// <summary>Road surface height at a distance along the road.</summary>
        public static float DeckAt(IReadOnlyList<BridgeStation> stations, float x) => Lerp(stations, x, s => s.Deck);

        /// <summary>Ground height at a distance along the road.</summary>
        public static float GroundAt(IReadOnlyList<BridgeStation> stations, float x) => Lerp(stations, x, s => s.Ground);

        static bool WetAt(IReadOnlyList<BridgeStation> stations, float x) => stations[Nearest(stations, x)].Wet;

        static float WaterDepthAt(IReadOnlyList<BridgeStation> stations, float x)
        {
            BridgeStation s = stations[Nearest(stations, x)];
            return s.Wet ? s.Water - s.Ground : 0f;
        }

        static int Nearest(IReadOnlyList<BridgeStation> stations, float x)
        {
            int k = Index(stations, x);
            return k + 1 < stations.Count && stations[k + 1].Along - x < x - stations[k].Along ? k + 1 : k;
        }

        /// <summary>Mean height of the deck above the ground, or for a bridge that floats above the water where there is some, between two distances along the road.</summary>
        public static float MeanHeight(IReadOnlyList<BridgeStation> stations, float from, float to, bool afloat = false)
        {
            float sum = Math.Max(0f, DeckAt(stations, from) - GroundAt(stations, from) - Under(from)) + Math.Max(0f, DeckAt(stations, to) - GroundAt(stations, to) - Under(to));
            int count = 2;
            foreach (BridgeStation s in stations)
            {
                if (s.Along > from && s.Along < to)
                {
                    sum += Math.Max(0f, s.Deck - (afloat && s.Wet ? Math.Max(s.Ground, s.Water) : s.Ground));
                    count++;
                }
            }

            return sum / count;

            float Under(float at) => afloat ? Math.Max(0f, WaterDepthAt(stations, at)) : 0f;
        }
    }
}
