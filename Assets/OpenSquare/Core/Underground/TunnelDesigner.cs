using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>What digging and equipping one tunnel comes to.</summary>
    public struct TunnelDesign
    {
        /// <summary>How each method would dig it (by <see cref="DigMethod"/>).</summary>
        public DigPlan Dig;

        /// <summary>The method used: the one asked for, or the recommended one (null when none can).</summary>
        public DigMethod? Method;

        /// <summary>The bores for <see cref="Method"/> (or the boring machine's when none).</summary>
        public TunnelSection Section;

        public TunnelEquipment Equipment;

        /// <summary>The form of the bores (#1679): the one asked for, or the one the game picks.</summary>
        public TunnelForm Form;

        /// <summary>What holds a floating tunnel; None for the others.</summary>
        public TunnelMooring Mooring;

        /// <summary>Digging plus equipment, cents.</summary>
        public long CostCents;

        /// <summary>Days of works: digging, then a quarter of that again (at least 60 days) for the fit-out (<see cref="TunnelConstruction"/>).</summary>
        public int Days;

        /// <summary>Why it cannot be built, in English (translated when shown), or null.</summary>
        public string Problem;
    }

    /// <summary>
    /// Designs a tunnel along a route: sizes its bores for each dig method,
    /// prices the digging (<see cref="DigPlanner"/>), picks the method, and
    /// equips it (<see cref="TunnelSafety"/>). Roads and railways share it.
    /// </summary>
    public static class TunnelDesigner
    {
        /// <summary>The section each method would build, indexed by <see cref="DigMethod"/>.</summary>
        public delegate TunnelSection SectionFor(TunnelShape shape, DigClass ground);

        /// <summary>The dig shapes of the sections, indexed by <see cref="DigMethod"/>.</summary>
        public static DigShape[] Shapes(TunnelSection[] sections)
        {
            var shapes = new DigShape[DigRates.Methods];
            for (int m = 0; m < shapes.Length; m++)
            {
                shapes[m] = ShapeOf(sections[m]);
            }

            return shapes;
        }

        /// <summary>The dig shape of one section.</summary>
        public static DigShape ShapeOf(in TunnelSection s) => s.Shape == TunnelShape.Box
            ? new DigShape(s.TotalWidth, s.OuterHeight, 1, s.CentreAbove)   // one box with a cell per bore
            : new DigShape(s.OuterWidth, s.OuterHeight, s.Bores, s.CentreAbove);

        /// <summary>A mouth counts as dug from the surface when the box reaches at least this far in, metres (#1679).</summary>
        public const float BoxMouth = 50f;

        /// <summary>The ground's slope at a mouth is read this far in, metres.</summary>
        const float SlopeReach = 20f;

        /// <summary>
        /// How far below the ground the road surface or the rails must run to be
        /// in a tunnel (#1096): the top of the box dug from the surface where the
        /// ground over a tunnel is thin (<see cref="DigPlanner"/> judges the route
        /// out of the ground by it) plus <paramref name="minCover"/> of ground over
        /// it. That box is sized for what runs inside, so it counts a railway's
        /// overhead line or a road's tram wires. Each of <paramref name="layouts"/>
        /// (one bore, twin bores) is sized and the tallest box counts, so the
        /// depth holds whichever layout the tunnel ends up with.
        /// </summary>
        public static float TunnelFrom(float minCover, params SectionFor[] layouts)
        {
            float top = 0f;
            foreach (SectionFor sections in layouts)
            {
                top = Math.Max(top, ShapeOf(sections(TunnelShape.Box, DigClass.Soil)).Top);
            }

            return top + minCover;
        }

        /// <summary>
        /// Designs a tunnel. <paramref name="route"/> runs along the road
        /// surface or the rails (absolute heights); <paramref name="surface"/>
        /// is the ground (the bed under water) and <paramref name="water"/> the
        /// open water's surface (NaN where dry, or null). <paramref name="wish"/> is
        /// what the player asks of it besides (#1679); for two decks the
        /// <paramref name="sections"/> given have them already
        /// (<see cref="TunnelProfiles.DoubleDeck"/>). <paramref name="joinedStart"/>
        /// and <paramref name="joinedEnd"/>: that end goes on into a tunnel already there. <paramref name="mouthStart"/> and
        /// <paramref name="mouthEnd"/>: how its mouths were placed (#1763, <see cref="TunnelMouthPlacing"/>); left out, both are in a cutting.
        /// <paramref name="limits"/>: how steep it may be (#1763), the rules' for the use when left out.
        /// </summary>
        public static TunnelDesign Design(IReadOnlyList<Vector3> route, SectionFor sections, DigMethod? method, bool rail, bool twoWayBore,
            bool hardShoulder, IGroundModel ground, Func<float, float, float> surface, Func<float, float, float> water,
            DigRates rates = null, TunnelRules rules = null, TunnelUse use = TunnelUse.Road, float speedKmh = 0f,
            in TunnelWish wish = default, bool joinedStart = false, bool joinedEnd = false, in MouthPlace mouthStart = default, in MouthPlace mouthEnd = default,
            GradeLimits limits = default)
        {
            rules ??= TunnelRules.Current;
            ground ??= GroundModel.Current;
            var design = new TunnelDesign();

            // The ground most of it runs through decides the pillar between twin bores.
            DigClass main = MainGround(route, ground, surface);
            var all = new TunnelSection[DigRates.Methods];
            var forms = new TunnelForm[all.Length];
            var refused = new string[all.Length];
            float along = FlatLength(route);
            TunnelUse inside = rail && TunnelUses.IsRoad(use) ? TunnelUse.MainLine : use;
            for (int m = 0; m < all.Length; m++)
            {
                var dig = (DigMethod)m;
                forms[m] = TunnelForms.Resolve(wish.Form, inside, dig, along, rules);
                all[m] = sections(TunnelForms.ShapeOf(dig, forms[m]), main);
                var site = new FormSite { Use = inside, Method = dig, Section = all[m], Divided = all[m].Decks > 1 };
                refused[m] = TunnelForms.Problem(forms[m], site, rules);
                if (refused[m] == null) all[m] = TunnelForms.Dress(all[m], forms[m], main, rules);
            }

            DigShape[] shapes = Shapes(all);
            if (all[(int)DigMethod.DrillAndBlast].Shape == TunnelShape.FlatArch) shapes[(int)DigMethod.DrillAndBlast].PremiumBp = rules.FlatArchPremiumBp;
            design.Dig = DigPlanner.Plan(route, shapes, ground, surface, water, rates, rules, wish.Mooring, mouthStart.BuiltOut, mouthEnd.BuiltOut);
            for (int m = 0; m < all.Length; m++)
            {
                if (refused[m] != null) design.Dig.Refuse((DigMethod)m, refused[m]);
            }

            design.Method = method ?? design.Dig.Recommended;
            design.Form = forms[(int)(design.Method ?? DigMethod.TunnelBoring)];
            design.Mooring = design.Method == DigMethod.Floating ? design.Dig.Mooring : TunnelMooring.None;
            design.Section = all[(int)(design.Method ?? DigMethod.TunnelBoring)];

            // Length, depth and grade, as the equipment rules read them.
            var brief = new TunnelBrief
            {
                Length = design.Dig.Length,
                UnderWater = design.Dig.LengthUnderWater,
                Section = design.Section,
                Rail = rail,
                Use = use,
                SpeedKmh = speedKmh,
                TwoWayBore = twoWayBore && design.Section.Bores < 2 && design.Section.Decks < 2,
                HardShoulder = hardShoulder,
                Grade = SteepestGrade(route),
                Limits = limits.Known ? limits : TunnelGrades.For(inside, 0f, rules),
                Fittings = wish.Fittings,
                Afloat = design.Method == DigMethod.Floating ? design.Dig.LengthAfloat : 0f,
                HasEnds = true,
            };
            if (brief.Limits.Known) brief.SteeperLength = TunnelGrades.LongestSteeper(route, brief.Limits.Normal);
            int by = (int)(design.Method ?? DigMethod.TunnelBoring);
            float crown = ShapeOf(design.Section).Top;
            brief.Start = End(route, false, design.Dig.BoxFromStart[by], crown, mouthStart, ground, surface);
            brief.End = End(route, true, design.Dig.BoxFromEnd[by], crown, mouthEnd, ground, surface);
            brief.Start.Joined = joinedStart;
            brief.End.Joined = joinedEnd;
            brief.Start.InStreet = wish.InStreetStart;
            brief.End.InStreet = wish.InStreetEnd;
            brief.Start.Asked = wish.PortalStart;
            brief.End.Asked = wish.PortalEnd;
            brief.Start.AskedHood = wish.HoodStart;
            brief.End.AskedHood = wish.HoodEnd;
            Depths(route, surface, water, out brief.MeanDepth, out brief.MaxDepth);
            design.Equipment = TunnelSafety.Equip(brief, rules);

            if (design.Method == null)
            {
                // A form no method can build says why itself; else what stops the boring machine, the method for most ground.
                design.Problem = OneReason(refused) ?? design.Dig.Estimate(DigMethod.TunnelBoring).Reason
                    ?? Translations.Mark("No dig method can build this tunnel here.");
                return design;
            }

            DigEstimate e = design.Dig.Estimate(design.Method.Value);
            design.CostCents = e.CostCents + design.Equipment.CostCents;
            design.Days = TunnelConstruction.TotalDays(e.Days);
            design.Problem = !e.Feasible ? e.Reason : design.Equipment.Problem;
            return design;
        }

        /// <summary>The ground, the slope and the digging at one end of a route.</summary>
        static TunnelEnd End(IReadOnlyList<Vector3> route, bool atEnd, float box, float crown, in MouthPlace mouthPlace, IGroundModel ground, Func<float, float, float> surface)
        {
            var end = new TunnelEnd();
            if (route.Count < 2) return end;
            int i = atEnd ? route.Count - 1 : 0, step = atEnd ? -1 : 1;
            Vector3 mouth = route[i], inward = mouth;
            float left = SlopeReach;
            for (int k = i + step; k >= 0 && k < route.Count && left > 1e-3f; k += step)
            {
                float piece = new Vector2(route[k].X - inward.X, route[k].Z - inward.Z).Length();
                inward = piece > left ? Vector3.Lerp(inward, route[k], left / piece) : route[k];
                left -= Math.Min(piece, left);
            }

            float top = surface != null ? surface(mouth.X, mouth.Z) : 0f;
            float run = SlopeReach - left;
            if (run > 1f && surface != null) end.GroundSlope = (surface(inward.X, inward.Z) - top) / run;
            // The face the mouth stands in counts as much as the ground beyond it: a cliff is one however low it is and however flat its top (#1763).
            bool placed = mouthPlace.Approach != MouthApproach.Auto;
            if (surface != null) end.GroundSlope = Math.Max(end.GroundSlope, placed ? mouthPlace.FaceSlope : TunnelMouthPlacing.FaceSlope(route, atEnd, crown, surface));
            end.Straight = mouthPlace.Approach == MouthApproach.Straight;
            // At the foot of the hill the face is judged by what it is made of a little further in.
            if (end.Straight && surface != null)
            {
                float deep = Math.Max(0f, surface(inward.X, inward.Z) - inward.Y) * 0.5f;
                end.Ground = ground.DigClassAt(inward.X, inward.Z, deep);
                end.Box = box >= Math.Min(BoxMouth, FlatLength(route) * 0.5f);
                return end;
            }

            end.Ground = ground.DigClassAt(mouth.X, mouth.Z, Math.Max(0f, top - mouth.Y));
            end.Box = box >= Math.Min(BoxMouth, FlatLength(route) * 0.5f);
            return end;
        }

        static float FlatLength(IReadOnlyList<Vector3> route)
        {
            float length = 0f;
            for (int i = 1; i < route.Count; i++) length += new Vector2(route[i].X - route[i - 1].X, route[i].Z - route[i - 1].Z).Length();
            return length;
        }

        /// <summary>The boring machine's reason (the most general) when every method is refused for the form.</summary>
        static string OneReason(string[] refused) => Array.TrueForAll(refused, r => r != null) ? refused[(int)DigMethod.TunnelBoring] : null;

        static DigClass MainGround(IReadOnlyList<Vector3> route, IGroundModel ground, Func<float, float, float> surface)
        {
            var count = new int[3];
            foreach (Vector3 p in route)
            {
                float top = surface != null ? surface(p.X, p.Z) : 0f;
                count[(int)ground.DigClassAt(p.X, p.Z, Math.Max(0f, top - p.Y))]++;
            }

            int best = 0;
            for (int i = 1; i < 3; i++) if (count[i] > count[best]) best = i;
            return (DigClass)best;
        }

        public static float SteepestGrade(IReadOnlyList<Vector3> route)
        {
            float steepest = 0f;
            for (int i = 1; i < route.Count; i++)
            {
                float run = new Vector2(route[i].X - route[i - 1].X, route[i].Z - route[i - 1].Z).Length();
                if (run > 1e-3f)
                {
                    steepest = Math.Max(steepest, Math.Abs(route[i].Y - route[i - 1].Y) / run);
                }
            }

            return steepest;
        }

        /// <summary>Mean and greatest depth of the route below the surface where it is not under open water.</summary>
        static void Depths(IReadOnlyList<Vector3> route, Func<float, float, float> surface, Func<float, float, float> water, out float mean, out float max)
        {
            mean = max = 0f;
            int n = 0;
            foreach (Vector3 p in route)
            {
                float top = surface != null ? surface(p.X, p.Z) : 0f;
                float w = water != null ? water(p.X, p.Z) : float.NaN;
                if (!float.IsNaN(w) && w - top > 0.5f)
                {
                    continue;
                }

                float d = Math.Max(0f, top - p.Y);
                mean += d;
                max = Math.Max(max, d);
                n++;
            }

            mean = n > 0 ? mean / n : 0f;
        }
    }
}
