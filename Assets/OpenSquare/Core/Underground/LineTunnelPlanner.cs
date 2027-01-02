using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// One tunnel piece of a line that is not a road: a funicular, a monorail, a canal (#1679). A tunnel is one
    /// piece, or several where its bore changes: a passing loop, a station.
    /// </summary>
    public sealed class LineTunnelPiece
    {
        /// <summary>Metres along the line (on the ground plane) where it begins and ends.</summary>
        public float From, To;

        /// <summary>The running surface, from <see cref="From"/> to <see cref="To"/>.</summary>
        public List<Vector3> Route;

        public TunnelUse Use;
        public TunnelSection Section;
        public DigMethod Method;

        /// <summary>The entrance where it comes to daylight; <see cref="TunnelPortalKind.Auto"/> where it goes on, or ends, below ground.</summary>
        public TunnelPortalKind PortalStart, PortalEnd;

        /// <summary>How the line comes to each entrance; <see cref="MouthApproach.Auto"/> where there is none.</summary>
        public MouthApproach ApproachStart, ApproachEnd;

        /// <summary>Metres of it standing out of the hillside behind a straight mouth (<see cref="MouthPlace.BuiltOut"/>).</summary>
        public float OutStart, OutEnd;

        /// <summary>A wider part: a passing loop or a station.</summary>
        public bool Wide;

        /// <summary>Its share of the price, and of that the equipment and the entrances, cents.</summary>
        public long CostCents, EquipmentCents, PortalsCents;

        public float LoadKw, UnderWaterShare;

        public float Length => To - From;

        /// <summary>What <see cref="TunnelUpkeep"/> works its yearly upkeep out from.</summary>
        public TunnelUpkeepBrief Upkeep(double perDay, double equipmentAge) => new TunnelUpkeepBrief
        {
            Use = Use, BoreLength = BoreMetres(Section, Length), UnderWaterShare = UnderWaterShare, PerDay = perDay,
            EquipmentCents = EquipmentCents, PortalsCents = PortalsCents, EquipmentAge = equipmentAge,
        };

        /// <summary>Metres of bore to keep in so many metres of tunnel: each bore, and a service bore's share.</summary>
        public static float BoreMetres(in TunnelSection section, float length) =>
            length * (Math.Max(1, section.Bores) + (section.HasService ? TunnelSafety.ServiceBoreUpkeep : 0f));
    }

    /// <summary>The tunnels of one line, planned (<see cref="LineTunnelPlanner"/>).</summary>
    public sealed class LineTunnelPlan
    {
        public readonly List<LineTunnelPiece> Pieces = new List<LineTunnelPiece>();

        /// <summary>Why they cannot be dug, in English (translated when shown), or null.</summary>
        public string Problem;

        /// <summary>What lies below ground in their way and cannot be moved, and where they meet it (#2006); null when nothing does.</summary>
        public List<InTheWay> Blocking;

        public long CostCents;

        /// <summary>Of <see cref="CostCents"/>, what laying the utility lines asked for costs.</summary>
        public long LinesCents;

        /// <summary>What was asked of them.</summary>
        public LineTunnelWish Wish;

        /// <summary>Days of works: the longest tunnel's.</summary>
        public int Days;

        /// <summary>Metres of line in tunnel, and the deepest it runs under the ground.</summary>
        public float Length, Deepest;

        /// <summary>Whether the line is in a tunnel at <paramref name="along"/> metres.</summary>
        public bool Holds(float along)
        {
            foreach (LineTunnelPiece p in Pieces)
            {
                if (along >= p.From - 1e-3f && along <= p.To + 1e-3f) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether the line is in a tunnel there with all its cover over it: what stands on the ground may stay. Not so where the
        /// tunnel stands out of a hillside behind a straight mouth (#1763).
        /// </summary>
        public bool Buried(float along)
        {
            foreach (LineTunnelPiece p in Pieces)
            {
                if (along >= p.From + p.OutStart - 1e-3f && along <= p.To - p.OutEnd + 1e-3f) return true;
            }

            return false;
        }

        /// <summary>Pieces that open to the daylight at one end at least.</summary>
        public int Entrances
        {
            get
            {
                int n = 0;
                foreach (LineTunnelPiece p in Pieces) n += (p.PortalStart != TunnelPortalKind.Auto ? 1 : 0) + (p.PortalEnd != TunnelPortalKind.Auto ? 1 : 0);
                return n;
            }
        }
    }

    /// <summary>
    /// Finds where a line runs deep enough for a tunnel, puts its entrances there, and designs and prices
    /// each tunnel with <see cref="TunnelDesigner"/> (#1679). For the lines the road network does not carry.
    /// </summary>
    public static class LineTunnelPlanner
    {
        /// <summary>A stretch whose bore is wider: a passing loop, a station.</summary>
        public struct Wide
        {
            /// <summary>Metres along the line.</summary>
            public float From, To;

            public TunnelDesigner.SectionFor Sections;
        }

        /// <summary>A tunnel shorter than this is left an open cutting, metres.</summary>
        public const float ShortestTunnel = 12f;

        /// <param name="route">The running surface, point by point, at most some 10 m apart.</param>
        /// <param name="from">Depth of the running surface under the ground from which it is a tunnel (<see cref="TunnelDesigner.TunnelFrom"/>).</param>
        /// <param name="wides">Where the bore is wider, in order along the line; null for nowhere.</param>
        /// <param name="method">How they are dug; null for what the <paramref name="wish"/> says, or the ground suggests.</param>
        /// <param name="wish">What the player asks of them (#1763). The bores of <paramref name="sections"/> have its layout already.</param>
        /// <param name="open">Stretches of the line that stay in the open, metres along: its stations above ground. No entrance goes into them.</param>
        public static LineTunnelPlan Plan(IReadOnlyList<Vector3> route, TunnelUse use, float speedKmh, float from, TunnelDesigner.SectionFor sections,
            IReadOnlyList<Wide> wides, DigMethod? method, IGroundModel ground, Func<float, float, float> surface, Func<float, float, float> water,
            DigRates rates = null, TunnelRules rules = null, LineTunnelWish wish = default, IReadOnlyList<(float from, float to)> open = null)
        {
            var plan = new LineTunnelPlan { Wish = wish };
            if (route == null || route.Count < 2) return plan;
            rules ??= TunnelRules.Current;
            plan.Problem = wish.Problem(use);
            if (plan.Problem != null) return plan;
            method ??= wish.Method;
            float[] along = Along(route);
            // The mouths as every tunnel's (#1763): straight into a steep hillside, down a cutting in open ground, or as asked. A canal's
            // way to the hill is water itself.
            List<MouthedRun> placed = TunnelMouthPlacing.PlaceAll(route, along, Runs(route, along, from, surface), from,
                TunnelPortals.ApproachFor(wish.ApproachStart, wish.PortalStart, false), TunnelPortals.ApproachFor(wish.ApproachEnd, wish.PortalEnd, false),
                method, surface, use == TunnelUse.Canal ? null : water, rules.Mouths, stays: open);
            foreach (MouthedRun mouthed in placed)
            {
                float a = mouthed.From, b = mouthed.To;
                List<Vector3> run = Cut(route, along, a, b);
                // An end that lies below ground (a station there) has no entrance: it is planned as one that goes on.
                bool opensAtStart = mouthed.Start.Approach != MouthApproach.Auto, opensAtEnd = mouthed.End.Approach != MouthApproach.Auto;
                TunnelDesign d = TunnelDesigner.Design(run, sections, method, rail: true, twoWayBore: false, hardShoulder: false,
                    ground, surface, water, rates, rules, use, speedKmh, wish.ForDesigner, joinedStart: !opensAtStart, joinedEnd: !opensAtEnd,
                    mouthStart: mouthed.Start, mouthEnd: mouthed.End);
                plan.Problem ??= d.Problem ?? mouthed.Start.Problem ?? mouthed.End.Problem;
                if (wish.Lines != BoreLineSet.None) plan.Problem ??= BoreLines.Refusal(wish.Lines, LineTunnelLines.Site(use, d.Section), rules.Lines);
                plan.Days = Math.Max(plan.Days, d.Days);
                plan.Length += b - a;
                foreach (Vector3 p in run) plan.Deepest = Math.Max(plan.Deepest, surface(p.X, p.Z) - p.Y);
                AddPieces(plan, route, along, mouthed, d, use, wides, opensAtStart, opensAtEnd, rules);
            }

            foreach (LineTunnelPiece p in plan.Pieces) plan.CostCents += p.CostCents;
            return plan;
        }

        static void AddPieces(LineTunnelPlan plan, IReadOnlyList<Vector3> route, float[] along, in MouthedRun mouthed, in TunnelDesign d, TunnelUse use,
            IReadOnlyList<Wide> wides, bool opensAtStart, bool opensAtEnd, TunnelRules rules)
        {
            float a = mouthed.From, b = mouthed.To;
            var cuts = new List<(float from, float to, TunnelDesigner.SectionFor wide)>();
            float at = a;
            if (wides != null)
            {
                foreach (Wide w in wides)
                {
                    float f = Math.Max(at, w.From), t = Math.Min(b, w.To);
                    if (t - f < 1f) continue;
                    if (f - at < 1f) f = at;
                    else cuts.Add((at, f, null));
                    if (b - t < 1f) t = b;
                    cuts.Add((f, t, w.Sections));
                    at = t;
                }
            }

            if (b - at > 0.01f) cuts.Add((at, b, null));
            float length = b - a;
            // Each end's own entrance at its own price; all but the entrances is shared out by length, with the lines laid through.
            long atStart = opensAtStart ? TunnelEntranceWorks.PriceCents(rules, use, d.Equipment.PortalStart, d.Equipment.HoodStart, d.Section.TotalWidth) : 0;
            long atEnd = opensAtEnd ? TunnelEntranceWorks.PriceCents(rules, use, d.Equipment.PortalEnd, d.Equipment.HoodEnd, d.Section.TotalWidth) : 0;
            long lines = LineTunnelLines.LayCents(plan.Wish.Lines, length);
            plan.LinesCents += lines;
            long rest = d.CostCents - d.Equipment.PortalsCents + lines;
            long dig = d.CostCents - d.Equipment.CostCents;
            DigMethod method = d.Method ?? DigMethod.TunnelBoring;
            float under = length > 0f ? d.Dig.LengthUnderWater / length : 0f;
            float area = d.Section.TotalWidth * d.Section.OuterHeight;
            long sharedOut = 0, equipmentOut = 0;
            for (int i = 0; i < cuts.Count; i++)
            {
                (float from, float to, TunnelDesigner.SectionFor wide) = cuts[i];
                bool first = i == 0, last = i == cuts.Count - 1;
                double share = length > 0f ? (to - from) / length : 0.0;
                var piece = new LineTunnelPiece
                {
                    From = from, To = to, Route = Cut(route, along, from, to), Use = use, Method = method, Section = d.Section,
                    PortalStart = first && opensAtStart ? d.Equipment.PortalStart : TunnelPortalKind.Auto,
                    PortalEnd = last && opensAtEnd ? d.Equipment.PortalEnd : TunnelPortalKind.Auto,
                    ApproachStart = first ? mouthed.Start.Approach : MouthApproach.Auto, ApproachEnd = last ? mouthed.End.Approach : MouthApproach.Auto,
                    OutStart = Math.Min(to - from, Math.Max(0f, mouthed.From + mouthed.Start.BuiltOut - from)),
                    OutEnd = Math.Min(to - from, Math.Max(0f, to - (mouthed.To - mouthed.End.BuiltOut))),
                    LoadKw = (float)(d.Equipment.LoadKw * share), UnderWaterShare = under,
                };
                long mine = last ? rest - sharedOut : (long)Math.Round(rest * share);
                piece.EquipmentCents = last ? d.Equipment.EquipmentCents - equipmentOut : (long)Math.Round(d.Equipment.EquipmentCents * share);
                sharedOut += mine;
                equipmentOut += piece.EquipmentCents;
                piece.PortalsCents = (first ? atStart : 0) + (last ? atEnd : 0);
                if (wide != null)
                {
                    // The wider part costs the digging of its extra cross-section (an estimate: caverns are dearer by the cubic metre, but need no second machine).
                    piece.Wide = true;
                    piece.Section = wide(TunnelForms.ShapeOf(method, d.Form), d.Dig.MainGround);
                    float more = area > 0f ? piece.Section.TotalWidth * piece.Section.OuterHeight / area - 1f : 0f;
                    mine += (long)Math.Round(dig * share * Math.Max(0f, more));
                }

                piece.CostCents = mine + piece.PortalsCents;
                plan.Pieces.Add(piece);
            }
        }

        /// <summary>Metres along the route to each point, on the ground plane.</summary>
        public static float[] Along(IReadOnlyList<Vector3> route)
        {
            var along = new float[route.Count];
            for (int i = 1; i < along.Length; i++)
            {
                float dx = route[i].X - route[i - 1].X, dz = route[i].Z - route[i - 1].Z;
                along[i] = along[i - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
            }

            return along;
        }

        /// <summary>The stretches at least <paramref name="from"/> under the ground, each end where the line reaches that depth.</summary>
        public static List<(float from, float to)> Runs(IReadOnlyList<Vector3> route, float[] along, float from, Func<float, float, float> surface)
        {
            var runs = new List<(float, float)>();
            float start = -1f, before = 0f;
            for (int i = 0; i < route.Count; i++)
            {
                float over = surface(route[i].X, route[i].Z) - route[i].Y - from;   // 0 or more: in the tunnel
                if (over >= 0f && start < 0f)
                {
                    start = i == 0 ? 0f : Cross(along[i - 1], along[i], before, over);
                }
                else if (over < 0f && start >= 0f)
                {
                    float end = Cross(along[i - 1], along[i], before, over);
                    if (end - start >= ShortestTunnel) runs.Add((start, end));
                    start = -1f;
                }

                before = over;
            }

            float last = along[along.Length - 1];
            if (start >= 0f && last - start >= ShortestTunnel) runs.Add((start, last));
            return runs;
        }

        static float Cross(float s0, float s1, float a, float b) => Math.Abs(b - a) > 1e-6f ? s0 + (s1 - s0) * Math.Max(0f, Math.Min(1f, -a / (b - a))) : s1;

        /// <summary>The route from <paramref name="a"/> to <paramref name="b"/> metres along it, its ends worked out between its points.</summary>
        public static List<Vector3> Cut(IReadOnlyList<Vector3> route, float[] along, float a, float b)
        {
            var cut = new List<Vector3> { At(route, along, a) };
            for (int i = 0; i < along.Length; i++)
            {
                if (along[i] > a + 0.05f && along[i] < b - 0.05f) cut.Add(route[i]);
            }

            cut.Add(At(route, along, b));
            return cut;
        }

        public static Vector3 At(IReadOnlyList<Vector3> route, float[] along, float s)
        {
            for (int i = 1; i < along.Length; i++)
            {
                if (s <= along[i] || i == along.Length - 1)
                {
                    float span = along[i] - along[i - 1];
                    return Vector3.Lerp(route[i - 1], route[i], span > 1e-6f ? Math.Max(0f, Math.Min(1f, (s - along[i - 1]) / span)) : 0f);
                }
            }

            return route[0];
        }
    }
}
