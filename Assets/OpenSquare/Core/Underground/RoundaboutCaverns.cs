using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>What a roundabout below ground is planned from.</summary>
    public struct RingBrief
    {
        /// <summary>The middle of the ring at the height of its road (absolute).</summary>
        public Vector3 Centre;

        /// <summary>Radii of the central island, inside any apron, and of the road's outer edge with its walkway.</summary>
        public float IslandRadius, OuterRadius;

        /// <summary>The outside height of the ring's structure before any arch, and its centre above the road.</summary>
        public float Height, CentreAbove;

        /// <summary>Metres of ring along the road's middle.</summary>
        public float RingLength;

        /// <summary>Length of the tunnel it lies in, both ways to the entrances: decides fans and emergency exits.</summary>
        public float TunnelLength;

        /// <summary>The tunnels that meet it were dug from the surface: the ring is then dug so too where it can be.</summary>
        public bool FromSurface;

        /// <summary>Least ground over it, metres.</summary>
        public float MinCover;
    }

    /// <summary>A roundabout below ground, planned: its cavern or box, why it cannot stand, and what it takes.</summary>
    public struct RingCavern
    {
        public JunctionChamber Chamber;

        /// <summary>Why it cannot be dug here, in English, marked for translation; null when it can.</summary>
        public string Problem;

        public DigClass Ground;

        /// <summary>Least ground over the roof, and of that the rock just over it, metres.</summary>
        public float Cover, RockCover;

        /// <summary>Digging, lining and equipment.</summary>
        public ChamberPrice Price;

        public int JetFanPairs, ExitShafts;

        /// <summary>Metres of escape gallery, where a shaft cannot reach the surface.</summary>
        public float EscapeGallery;

        public float LoadKw;
        public long UpkeepPerYearCents;

        public readonly DigMethod Method => Chamber.Kind == ChamberKind.Box ? DigMethod.CutAndCover : DigMethod.DrillAndBlast;
    }

    /// <summary>
    /// Roundabouts below ground (#1679). In rock, a ring-shaped cavern round a pillar of the rock itself, as under the
    /// sea in Eysturoyartunnilin (Faroe Islands, 2020) and in the Karmøy tunnel (Norway, 2013); in soil, or between
    /// tunnels dug from the surface, a concrete box round an island or columns. Free of Unity, the same on every machine.
    /// </summary>
    public static class RoundaboutCaverns
    {
        /// <summary>Straight pieces the ring is made of.</summary>
        public const int Pieces = 24;

        /// <summary>From the road's outer edge to the outside of the wall in rock, metres: a sprayed lining (estimate).</summary>
        public const float RockWall = 0.6f;

        /// <summary>From the island's edge inwards to its wall, metres: a strip beside the road (estimate).</summary>
        public const float CoreEdge = 0.5f;

        /// <summary>A rock pillar this thin does not carry the roof, metres of radius (estimate).</summary>
        public const float LeastPillar = 4f;

        /// <summary>In a box, ground left standing in the middle pays only from this radius up, metres; a smaller one is dug out and gets columns (estimate).</summary>
        public const float LeastIsland = 8f;

        /// <summary>Metres between columns round the island (estimate).</summary>
        public const float ColumnSpacing = 6f;

        /// <summary>Sound rock a cavern needs over it, as a share of its span (estimate: about half the span is the usual rule of thumb).</summary>
        public const float RockCoverShare = 0.5f;

        /// <summary>
        /// Plans the ring's cavern or box in the ground <paramref name="ground"/> under <paramref name="surface"/> (its
        /// height, the bed under water) with <paramref name="water"/> over it (its level, NaN where dry). The chamber is
        /// returned even when it cannot be dug, so a preview can show it.
        /// </summary>
        public static RingCavern Plan(in RingBrief b, IGroundModel ground, Func<float, float, float> surface, Func<float, float, float> water,
            DigRates rates = null, TunnelRules rules = null)
        {
            rates ??= DigRates.Current;
            rules ??= TunnelRules.Current;
            ground ??= GroundModel.Current;

            JunctionChamber cavern = Shape(b, ChamberKind.Cavern), box = Shape(b, ChamberKind.Box);
            float span = b.OuterRadius + RockWall - Math.Max(0f, b.IslandRadius - CoreEdge);
            CavernGround g = Look(Samples(b), cavern, box, span, ground, surface, water, rates, rules);
            bool pillar = cavern.CoreRadius >= LeastPillar;
            bool digs = g.Opens && g.BoxCover >= b.MinCover;
            bool asBox = digs && (b.FromSurface || !g.Rock || !pillar);
            var r = new RingCavern { Chamber = asBox ? box : cavern, Ground = g.Weakest, Cover = asBox ? g.BoxCover : g.Cover, RockCover = g.RockCover };
            if (!asBox && !(g.Rock && pillar)) r.Problem = Why(g.Wet, g.Solid, g.BoxCover, b.MinCover);
            Fit(ref r, b, g.Deepest, g.Wet, rates, rules);
            return r;
        }

        /// <summary>The ground a chamber would be dug in, looked at under some points of its plan.</summary>
        public struct CavernGround
        {
            /// <summary>Open water over it.</summary>
            public bool Wet;

            /// <summary>Rock from its floor to its crown; and besides, enough rock over that for its span (and the sea) to carry the roof.</summary>
            public bool Solid, Rock;

            /// <summary>Dry and shallow enough to be dug as a box from the surface.</summary>
            public bool Opens;

            public DigClass Weakest;

            /// <summary>Least ground over the cavern and over the box, rock just over the cavern, and the box's floor at its deepest, metres.</summary>
            public float Cover, BoxCover, RockCover, Deepest;
        }

        /// <summary>Looks at the ground under <paramref name="points"/> for a cavern and a box of these shapes, the cavern <paramref name="span"/> metres wide.</summary>
        public static CavernGround Look(IEnumerable<Vector2> points, in JunctionChamber cavern, in JunctionChamber box, float span,
            IGroundModel ground, Func<float, float, float> surface, Func<float, float, float> water, DigRates rates = null, TunnelRules rules = null)
        {
            rates ??= DigRates.Current;
            rules ??= TunnelRules.Current;
            var g = new CavernGround
            {
                Solid = true, Weakest = DigClass.HardRock, Cover = float.PositiveInfinity, BoxCover = float.PositiveInfinity, RockCover = float.PositiveInfinity,
            };
            bool enough = true;
            float wanted = span * RockCoverShare;
            foreach (Vector2 p in points)
            {
                float top = surface(p.X, p.Y);
                bool under = water != null && !float.IsNaN(water(p.X, p.Y));
                g.Wet |= under;
                float crown = top - cavern.Roof;
                g.Cover = Math.Min(g.Cover, crown);
                g.BoxCover = Math.Min(g.BoxCover, top - box.Roof);
                g.Deepest = Math.Max(g.Deepest, top - box.Floor);

                // Rock all the way from the floor to the crown, and how much of it lies over that.
                for (float y = cavern.Floor; y < cavern.Roof; y += 1f)
                {
                    DigClass c = y < top ? ground.DigClassAt(p.X, p.Y, top - y) : DigClass.Soil;
                    g.Solid &= c != DigClass.Soil;
                    if (c < g.Weakest) g.Weakest = c;
                }

                float over = 0f, need = under ? Math.Max(wanted, rules.SubseaRockCover) : wanted;
                while (over < need && crown - over > 0f && ground.DigClassAt(p.X, p.Y, crown - over) != DigClass.Soil) over += 0.5f;
                over = Math.Max(0f, Math.Min(over, crown));
                g.RockCover = Math.Min(g.RockCover, over);
                enough &= over >= need;
            }

            g.Rock = g.Solid && enough;
            g.Opens = !g.Wet && g.Deepest <= rates.CutAndCoverMaxDepth;
            return g;
        }

        static string Why(bool wet, bool solid, float cover, float least)
        {
            if (wet)
            {
                // TRANSLATORS: why a roundabout in a tunnel cannot be built here
                return Translations.Mark("Under water a roundabout needs thick rock over it. Go deeper, or build it under land.");
            }

            if (cover < least)
            {
                // TRANSLATORS: why a roundabout in a tunnel cannot be built here
                return Translations.Mark("There is too little ground over the roundabout. Go deeper.");
            }

            return solid
                // TRANSLATORS: why a roundabout in a tunnel cannot be built here
                ? Translations.Mark("There is too little rock over the roundabout. Go deeper.")
                // TRANSLATORS: why a roundabout in a tunnel cannot be built here
                : Translations.Mark("The ground is too soft for a roundabout this deep. Stay close to the surface, or go down to rock.");
        }

        /// <summary>The ring's cavern or box round a road at <paramref name="b"/>'s centre, whatever the ground.</summary>
        public static JunctionChamber Shape(in RingBrief b, ChamberKind kind)
        {
            float wall = kind == ChamberKind.Box ? TunnelProfiles.BoxWall : RockWall;
            float outer = b.OuterRadius + wall, core = Math.Max(0f, b.IslandRadius - CoreEdge);
            float centre = b.Centre.Y + b.CentreAbove, span = outer - core;
            var at = new Vector2(b.Centre.X, b.Centre.Z);
            ChamberCore stands = kind == ChamberKind.Cavern ? ChamberCore.RockPillar : core >= LeastIsland ? ChamberCore.Island : ChamberCore.Columns;
            var chamber = new JunctionChamber
            {
                Kind = kind,
                Node = at,
                Centre = at,
                Forward = Vector2.UnitY,
                Length = outer * 2f,
                Width = outer * 2f,
                Floor = centre - b.Height * 0.5f,
                Roof = centre + b.Height * 0.5f + (kind == ChamberKind.Cavern ? TunnelJunctions.CrownRise(span) : 0f),
                Reach = Array.Empty<float>(),
                Core = stands,
                CoreRadius = core,
                OuterRadius = outer,
            };

            bool whole = stands == ChamberCore.Columns;
            chamber.SliceArea = (float)Math.PI * (outer * outer - (whole ? 0f : core * core));
            var slices = new List<ChamberSlice>(Pieces + 1);
            float step = 2f * (float)Math.PI / Pieces, half = step * 0.5f;
            // Each piece's outer corners reach the circle, and its inner side touches it, so nothing of the ring is left out.
            float outside = outer, inside = core * (float)Math.Cos(half), middle = (outside + inside) * 0.5f;
            float reach = outer * (float)Math.Sin(half);
            for (int i = 0; i < Pieces; i++)
            {
                float a = i * step;
                var radial = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                var along = new Vector2(-radial.Y, radial.X);
                Vector2 mid = at + radial * middle;
                slices.Add(new ChamberSlice(mid - along * reach, mid + along * reach, (outside - inside) * 0.5f, chamber.Roof));
            }

            if (whole && core > 1f)
            {
                slices.Add(new ChamberSlice(at - Vector2.UnitY * core, at + Vector2.UnitY * core, core, chamber.Roof));
            }

            chamber.Slices = slices.ToArray();
            return chamber;
        }

        /// <summary>Where the columns stand round the island of a box dug out whole, evenly spaced; none for any other.</summary>
        public static List<Vector2> Columns(in JunctionChamber chamber)
        {
            var columns = new List<Vector2>();
            if (chamber.Core != ChamberCore.Columns)
            {
                return columns;
            }

            float radius = Math.Max(1f, chamber.CoreRadius - 0.5f);
            int n = Math.Max(3, (int)Math.Round(2.0 * Math.PI * radius / ColumnSpacing));
            for (int i = 0; i < n; i++)
            {
                double a = 2.0 * Math.PI * i / n;
                columns.Add(chamber.Centre + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * radius);
            }

            return columns;
        }

        /// <summary>The middle, and points round the outside and the ring.</summary>
        static IEnumerable<Vector2> Samples(RingBrief b)
        {
            var at = new Vector2(b.Centre.X, b.Centre.Z);
            yield return at;
            for (int i = 0; i < 12; i++)
            {
                double a = 2.0 * Math.PI * i / 12;
                var d = new Vector2((float)Math.Cos(a), (float)Math.Sin(a));
                yield return at + d * b.OuterRadius;
                yield return at + d * ((b.IslandRadius + b.OuterRadius) * 0.5f);
            }
        }

        static void Fit(ref RingCavern r, in RingBrief b, float floorDepth, bool wet, DigRates rates, TunnelRules rules)
        {
            JunctionChamber c = r.Chamber;
            float span = c.OuterRadius - c.CoreRadius;

            // Width is the span of the works for the pace; the box's walls are counted from its plan, so both rings of wall are in.
            JunctionChamber priced = c;
            priced.Width = span;
            priced.Length = c.PlanArea / Math.Max(1f, span);
            r.Price = TunnelJunctions.PriceOf(priced, c.PlanArea, span, r.Ground, floorDepth, rates, rules);
            if (c.Kind == ChamberKind.Cavern) r.Price.Days = Math.Max(1, (r.Price.Days + 1) / 2);   // dug both ways round at once

            if (b.TunnelLength >= rules.MechanicalVentilationFrom)
            {
                r.JetFanPairs = Math.Max(1, (int)Math.Round(b.RingLength / Math.Max(1f, rules.JetFanSpacing)));
                r.Price.EquipmentCents += r.JetFanPairs * rules.JetFanPairCents;
            }

            if (b.TunnelLength >= rules.EmergencyExitsFrom)
            {
                if (!wet && floorDepth <= rules.ExitShaftMaxDepth)
                {
                    r.ExitShafts = 1;
                    r.Price.EquipmentCents += rules.ExitShaftCents + (long)Math.Round(rules.ExitShaftPerMetreDeepCents * (double)floorDepth);
                }
                else
                {
                    r.EscapeGallery = b.RingLength;
                    r.Price.EquipmentCents += (long)Math.Round(rules.EscapeGalleryPerMetreCents * (double)b.RingLength);
                }
            }

            r.LoadKw = b.RingLength * rules.LightingKwPerMetre + r.JetFanPairs * rules.JetFanPairKw * rules.VentilationDutyBp / 10_000f;
            r.UpkeepPerYearCents = TunnelUpkeep.PerYearCents(new TunnelUpkeepBrief
            {
                Use = TunnelUse.Road,
                BoreLength = b.RingLength,
                UnderWaterShare = wet ? 1f : 0f,
                EquipmentCents = r.Price.EquipmentCents,
            }, rules.UpkeepPerMetreYearCents, rules.For(TunnelUse.Road).RenewalYears);
        }
    }
}
