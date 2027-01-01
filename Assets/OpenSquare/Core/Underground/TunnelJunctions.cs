using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>What encloses a junction below ground.</summary>
    public enum ChamberKind : byte
    {
        /// <summary>Nothing: the tubes run straight on through the node, or only one meets there.</summary>
        None,

        /// <summary>A cavern mined round the junction (the arms were bored or blasted), its roof arched.</summary>
        Cavern,

        /// <summary>A widened box dug from the surface (the arms were cut and cover or immersed tubes), its roof flat.</summary>
        Box,
    }

    /// <summary>One tunnel arm meeting at an underground junction, as the chamber sees it.</summary>
    public struct ChamberArm
    {
        /// <summary>The arm's direction away from the node, a unit vector on the ground plane (x, z).</summary>
        public Vector2 Direction;

        /// <summary>Half the outside width of the arm's works (all its bores).</summary>
        public float HalfWidth;

        /// <summary>The outside height of the arm's works, and how far their centre stands above the road or rails.</summary>
        public float Height, CentreAbove;

        /// <summary>How far along the arm the chamber may reach at most (part of the arm's length; 0 or less: no limit).</summary>
        public float MaxReach;

        /// <summary>Whether the arm was dug from the surface (cut and cover, an immersed tube's land part).</summary>
        public bool FromSurface;

        /// <summary>
        /// The arm's middle line on the ground plane (x, z) from the node on, as far as the chamber may follow it;
        /// null when not known. With it a slip road that leaves at a narrow angle gets a cavern that narrows with the
        /// tubes until they part (#1679), not one rectangle round both.
        /// </summary>
        public Vector2[] Path;
    }

    /// <summary>What stands in the middle of a roundabout below ground (#1679).</summary>
    public enum ChamberCore : byte
    {
        /// <summary>Nothing: not a roundabout.</summary>
        None,

        /// <summary>The rock left standing, which carries the roof: Eysturoyartunnilin and Karmøy's tunnels.</summary>
        RockPillar,

        /// <summary>The ground left standing inside a round wall, which carries the roof slab.</summary>
        Island,

        /// <summary>Dug out whole: columns round the island carry the roof slab.</summary>
        Columns,
    }

    /// <summary>One straight part of a chamber that is not a plain rectangle: level, from <see cref="A"/> to <see cref="B"/> on the ground plane (x, z).</summary>
    public struct ChamberSlice
    {
        public Vector2 A, B;
        public float HalfWidth;

        /// <summary>Absolute elevation of its roof, or its crown.</summary>
        public float Roof;

        public ChamberSlice(Vector2 a, Vector2 b, float halfWidth, float roof)
        {
            A = a;
            B = b;
            HalfWidth = halfWidth;
            Roof = roof;
        }

        public readonly bool Covers(Vector2 p, float margin)
        {
            Vector2 ab = B - A;
            float length = ab.Length();
            Vector2 along = length > 1e-4f ? ab / length : Vector2.UnitY, d = p - (A + B) * 0.5f;
            return Math.Abs(Vector2.Dot(d, along)) <= length * 0.5f + margin
                && Math.Abs(along.X * d.Y - along.Y * d.X) <= HalfWidth + margin;
        }
    }

    /// <summary>
    /// The structure round an underground junction: a level box on the ground
    /// plane (<see cref="Centre"/>, <see cref="Forward"/>, <see cref="Length"/>
    /// along it, <see cref="Width"/> across), from <see cref="Floor"/> to
    /// <see cref="Roof"/>. Each arm's tube stops <see cref="Reach"/> from the
    /// node, inside it.
    /// </summary>
    public struct JunctionChamber
    {
        public ChamberKind Kind;

        /// <summary>The node the arms meet at, on the ground plane (x, z).</summary>
        public Vector2 Node;

        public Vector2 Centre;
        public Vector2 Forward;
        public float Length, Width;

        /// <summary>Absolute elevations of the bottom of the floor slab and the top of the roof (a cavern's crown).</summary>
        public float Floor, Roof;

        /// <summary>Per arm, in the order given: metres from the node where its tube starts (0: the tube is not cut back).</summary>
        public float[] Reach;

        /// <summary>
        /// Its parts, for one that is not the plain rectangle (#1679): a roundabout's ring, a slip road's cavern that
        /// narrows as the tubes part. The rectangle then only encloses them. Null for a plain one.
        /// </summary>
        public ChamberSlice[] Slices;

        /// <summary>The plan's area when it has <see cref="Slices"/>, square metres.</summary>
        public float SliceArea;

        /// <summary>A roundabout's cavern: what stands in its middle, out to <see cref="CoreRadius"/> metres, and its outer wall's radius. 0 for any other.</summary>
        public ChamberCore Core;
        public float CoreRadius, OuterRadius;

        public bool Exists => Kind != ChamberKind.None;

        /// <summary>A roundabout's (<see cref="Core"/>).</summary>
        public bool IsRing => Exists && Core != ChamberCore.None;

        /// <summary>Area of its plan, square metres.</summary>
        public float PlanArea => Slices != null ? SliceArea : Length * Width;

        /// <summary>Whether a point on the ground plane lies inside the plan, <paramref name="margin"/> metres grown.</summary>
        public bool Covers(Vector2 p, float margin = 0f)
        {
            if (!Exists)
            {
                return false;
            }

            if (Slices != null)
            {
                foreach (ChamberSlice s in Slices)
                {
                    if (s.Covers(p, margin)) return true;
                }

                return false;
            }

            Vector2 d = p - Centre;
            Vector2 across = new Vector2(Forward.Y, -Forward.X);
            return Math.Abs(Vector2.Dot(d, Forward)) <= Length * 0.5f + margin && Math.Abs(Vector2.Dot(d, across)) <= Width * 0.5f + margin;
        }

        /// <summary>Its clearance envelope for the underground index, owner detail <see cref="TunnelJunctions.Detail"/> plus its kind.</summary>
        public UndergroundVolume Volume(UndergroundKind kind, long owner) =>
            UndergroundVolume.Box(new UndergroundOwner(kind, owner, TunnelJunctions.Detail + (int)Kind), Centre.X, Centre.Y, Forward, Length, Width, Roof, Floor);

        /// <summary>Every part's envelope for the underground index: one box for a plain chamber, one for each of its <see cref="Slices"/>, all with the owner detail its kind has.</summary>
        public void Volumes(UndergroundKind kind, long owner, List<UndergroundVolume> into)
        {
            if (!Exists)
            {
                return;
            }

            if (Slices == null)
            {
                into.Add(Volume(kind, owner));
                return;
            }

            var id = new UndergroundOwner(kind, owner, TunnelJunctions.Detail + (int)Kind + (IsRing ? TunnelJunctions.RingDetail : 0));
            foreach (ChamberSlice s in Slices)
            {
                float mid = (s.Roof + Floor) * 0.5f;
                into.Add(new UndergroundVolume(id, new Vector3(s.A.X, mid, s.A.Y), new Vector3(s.B.X, mid, s.B.Y), s.HalfWidth, Math.Abs(s.Roof - Floor) * 0.5f));
            }
        }
    }

    /// <summary>What digging a junction's chamber adds to its tunnels.</summary>
    public struct ChamberPrice
    {
        /// <summary>Digging and lining, cents.</summary>
        public long CostCents;

        /// <summary>Lighting, ventilation and the safety fit-out of the chamber, cents (not in <see cref="CostCents"/>).</summary>
        public long EquipmentCents;

        /// <summary>Days of works.</summary>
        public int Days;

        /// <summary>Spoil carted away, cubic metres.</summary>
        public float Spoil;

        public long TotalCents => CostCents + EquipmentCents;
    }

    /// <summary>
    /// The structure round a junction below ground (#1153): where tunnel arms meet
    /// at a node, their tubes would overlap at the inside corners and leave the
    /// junction itself open. Instead the junction is enclosed by one chamber, a
    /// mined cavern or a cut-and-cover box, the smallest rectangle round every
    /// arm's tube up to where the tubes part; each tube stops inside it. Pure and
    /// deterministic: the underground index, the tunnel presenter and the road
    /// tool's price all read it, and nothing about it is saved.
    /// </summary>
    public static class TunnelJunctions
    {
        /// <summary>The owner detail of a chamber's volume is this plus its <see cref="ChamberKind"/> (bores use 0 and their number, works <see cref="TunnelWorks.Detail"/> and up).</summary>
        public const int Detail = 200;

        /// <summary>Added to that for a roundabout's.</summary>
        public const int RingDetail = 10;

        /// <summary>Two arms closer to a straight line than this (degrees between them) run on through each other: no chamber for them.</summary>
        public const float StraightOn = 150f;

        /// <summary>The chamber reaches this much beyond where two tubes part.</summary>
        public const float Margin = 1f;

        /// <summary>A cavern's arched crown rises this share of its span over the tubes' tops, at most <see cref="MaxCrownRise"/>.</summary>
        public const float CrownRiseShare = 0.15f, MaxCrownRise = 5f;

        /// <summary>The name of a kind of chamber, in English, marked for translation.</summary>
        public static string ChamberName(ChamberKind kind) => kind == ChamberKind.Box
            ? Translations.Mark("Tunnel junction box")
            : Translations.Mark("Tunnel junction cavern");

        /// <summary>Whether an owner detail of a tunnel volume is a junction's chamber, and which kind.</summary>
        public static bool IsChamber(int detail, out ChamberKind kind)
        {
            int of = IsRing(detail) ? detail - RingDetail : detail;
            kind = of > Detail && of <= Detail + (int)ChamberKind.Box ? (ChamberKind)(of - Detail) : ChamberKind.None;
            return kind != ChamberKind.None;
        }

        /// <summary>Whether an owner detail of a tunnel volume is a roundabout's cavern or box.</summary>
        public static bool IsRing(int detail) => detail > Detail + RingDetail && detail <= Detail + RingDetail + (int)ChamberKind.Box;

        /// <summary>
        /// How far along arm <paramref name="a"/> its tube overlaps arm
        /// <paramref name="b"/>'s, both running from the node: where a's edge
        /// nearer b and its far edge clear b's tube. 0 when they run on straight
        /// through each other (<see cref="StraightOn"/>).
        /// </summary>
        public static float Overlap(in ChamberArm a, in ChamberArm b)
        {
            float cos = Math.Clamp(Vector2.Dot(a.Direction, b.Direction), -1f, 1f);
            if (cos <= (float)Math.Cos(StraightOn * Math.PI / 180.0))
            {
                return 0f;
            }

            float sin = (float)Math.Sqrt(Math.Max(0f, 1f - cos * cos));
            if (sin < 1e-3f)
            {
                // The same way: the tubes lie on each other as far as either goes.
                return float.PositiveInfinity;
            }

            return (b.HalfWidth + a.HalfWidth * Math.Abs(cos)) / sin;
        }

        /// <summary>
        /// The chamber at a node at <paramref name="node"/> (the road surface or
        /// rails, absolute) where <paramref name="arms"/> meet below ground:
        /// none for fewer than two arms or two running straight on; a box when
        /// any arm was dug from the surface, else a cavern.
        /// </summary>
        public static JunctionChamber Plan(Vector3 node, IReadOnlyList<ChamberArm> arms)
        {
            var chamber = new JunctionChamber { Reach = new float[arms?.Count ?? 0] };
            if (arms == null || arms.Count < 2)
            {
                return chamber;
            }

            if (Flare(node, arms, ref chamber))
            {
                return chamber;
            }

            bool any = false, fromSurface = false;
            for (int i = 0; i < arms.Count; i++)
            {
                float reach = 0f;
                for (int j = 0; j < arms.Count; j++)
                {
                    if (j != i)
                    {
                        reach = Math.Max(reach, Overlap(arms[i], arms[j]));
                    }
                }

                if (reach > 0f)
                {
                    any = true;
                    reach += Margin;
                    if (arms[i].MaxReach > 0f) reach = Math.Min(reach, arms[i].MaxReach);
                }

                chamber.Reach[i] = float.IsInfinity(reach) ? 0f : reach;
                fromSurface |= arms[i].FromSurface;
            }

            if (!any)
            {
                return chamber;
            }

            // The plan: each arm's tube from the node to its reach, all inside one rectangle.
            var points = new List<Vector2>(arms.Count * 4);
            var at = new Vector2(node.X, node.Z);
            float floor = float.PositiveInfinity, top = float.NegativeInfinity;
            for (int i = 0; i < arms.Count; i++)
            {
                ChamberArm a = arms[i];
                Vector2 d = a.Direction, side = new Vector2(d.Y, -d.X) * a.HalfWidth;
                Vector2 end = at + d * chamber.Reach[i];
                points.Add(at - side);
                points.Add(at + side);
                points.Add(end - side);
                points.Add(end + side);
                float centre = node.Y + a.CentreAbove;
                floor = Math.Min(floor, centre - a.Height * 0.5f);
                top = Math.Max(top, centre + a.Height * 0.5f);
            }

            Enclose(ConvexHull(points), out chamber.Centre, out chamber.Forward, out chamber.Length, out chamber.Width);
            chamber.Node = at;
            chamber.Kind = fromSurface ? ChamberKind.Box : ChamberKind.Cavern;
            chamber.Floor = floor;
            chamber.Roof = chamber.Kind == ChamberKind.Cavern ? top + CrownRise(chamber.Width) : top;
            return chamber;
        }

        /// <summary>Two arms closer than this (degrees) part slowly: a slip road's, or a railway branch's.</summary>
        public const float SlipAngle = 30f;

        /// <summary>A slip road's cavern reaches no further than this, metres; tubes still together there go on touching.</summary>
        public const float LongestFlare = 250f;

        /// <summary>A slip road's cavern costs this share of digging it anew on top of the two tubes in it: a wide roof held up in stages (estimate).</summary>
        public const float WideSpanShare = 0.5f;

        /// <summary>
        /// Whether two arms leave the node side by side at a narrow angle, every other arm coming straight on to them,
        /// and their lines are known: <paramref name="a"/> and <paramref name="b"/> are the two.
        /// </summary>
        static bool Slip(IReadOnlyList<ChamberArm> arms, out int a, out int b)
        {
            a = b = -1;
            float narrow = (float)Math.Cos(SlipAngle * Math.PI / 180.0), straight = (float)Math.Cos(StraightOn * Math.PI / 180.0);
            for (int i = 0; i < arms.Count; i++)
            {
                for (int j = i + 1; j < arms.Count; j++)
                {
                    float cos = Vector2.Dot(arms[i].Direction, arms[j].Direction);
                    if (cos <= straight) continue;
                    if (cos < narrow || a >= 0) return false;
                    (a, b) = (i, j);
                }
            }

            return a >= 0 && arms[a].Path != null && arms[a].Path.Length > 1 && arms[b].Path != null && arms[b].Path.Length > 1;
        }

        /// <summary>The cavern or box of a slip road: pieces round both tubes from the node to where their walls part. False when the arms are not such a pair.</summary>
        static bool Flare(Vector3 node, IReadOnlyList<ChamberArm> arms, ref JunctionChamber chamber)
        {
            if (!Slip(arms, out int i, out int j))
            {
                return false;
            }

            ChamberArm a = arms[i], b = arms[j];
            float most = Math.Min(LongestFlare, Math.Min(LengthOf(a.Path), LengthOf(b.Path)));
            const float step = 2f;
            float reach = 0f;
            bool parts = false;
            while (!parts && reach < most)
            {
                reach = Math.Min(most, reach + step);
                parts = (PointAlong(a.Path, reach) - PointAlong(b.Path, reach)).Length() - a.HalfWidth - b.HalfWidth >= Margin;
            }

            if (reach < step)
            {
                return false;
            }

            bool fromSurface = false;
            float floor = float.PositiveInfinity, top = float.NegativeInfinity;
            foreach (ChamberArm arm in arms)
            {
                float centre = node.Y + arm.CentreAbove;
                floor = Math.Min(floor, centre - arm.Height * 0.5f);
                top = Math.Max(top, centre + arm.Height * 0.5f);
                fromSurface |= arm.FromSurface;
            }

            chamber.Kind = fromSurface ? ChamberKind.Box : ChamberKind.Cavern;
            int pieces = Math.Max(1, Math.Min(12, (int)Math.Ceiling(reach / 12f)));
            var slices = new ChamberSlice[pieces];
            var hull = new List<Vector2>(pieces * 4);
            Vector2 from = Middle(a, b, 0f, out float wide);
            chamber.Roof = top;
            for (int k = 0; k < pieces; k++)
            {
                Vector2 to = Middle(a, b, reach * (k + 1) / pieces, out float wider);
                float half = Math.Max(wide, wider);
                float roof = fromSurface ? top : top + CrownRise(half * 2f);
                slices[k] = new ChamberSlice(from, to, half, roof);
                chamber.Roof = Math.Max(chamber.Roof, roof);
                chamber.SliceArea += (to - from).Length() * half * 2f;
                Vector2 d = to - from;
                d = d.LengthSquared() > 1e-6f ? Vector2.Normalize(d) : a.Direction;
                var side = new Vector2(d.Y, -d.X) * half;
                hull.Add(from - side);
                hull.Add(from + side);
                hull.Add(to - side);
                hull.Add(to + side);
                (from, wide) = (to, wider);
            }

            Enclose(ConvexHull(hull), out chamber.Centre, out chamber.Forward, out chamber.Length, out chamber.Width);
            chamber.Node = new Vector2(node.X, node.Z);
            chamber.Floor = floor;
            chamber.Slices = slices;
            chamber.Reach[i] = chamber.Reach[j] = reach;
            return true;
        }

        /// <summary>The middle of two tubes a way along both, and half the width across both.</summary>
        static Vector2 Middle(in ChamberArm a, in ChamberArm b, float along, out float half)
        {
            Vector2 p = PointAlong(a.Path, along), q = PointAlong(b.Path, along), d = q - p;
            float apart = d.Length();
            // The tubes' outer walls, on the line through both: from p - a.HalfWidth to q + b.HalfWidth, or the wider tube alone.
            float low = Math.Min(-a.HalfWidth, apart - b.HalfWidth), high = Math.Max(a.HalfWidth, apart + b.HalfWidth);
            half = (high - low) * 0.5f;
            return apart > 1e-4f ? p + d / apart * ((low + high) * 0.5f) : p;
        }

        static float LengthOf(Vector2[] path)
        {
            float length = 0f;
            for (int i = 1; i < path.Length; i++) length += (path[i] - path[i - 1]).Length();
            return length;
        }

        /// <summary>The point <paramref name="s"/> metres along a line, its end when it is shorter.</summary>
        public static Vector2 PointAlong(Vector2[] path, float s)
        {
            for (int i = 1; i < path.Length; i++)
            {
                float piece = (path[i] - path[i - 1]).Length();
                if (s <= piece && piece > 1e-5f) return Vector2.Lerp(path[i - 1], path[i], s / piece);
                s -= piece;
            }

            return path[path.Length - 1];
        }

        /// <summary>
        /// What digging the chamber adds to its arms' tunnels, in ground of
        /// <paramref name="ground"/>, its floor <paramref name="floorDepth"/> under
        /// the surface: the volume beyond the tubes it replaces, mined (blasted in
        /// rock, dug and sprayed in soil) for a cavern or dug from the surface
        /// between walls, with a floor and roof slab, for a box; and the fit-out of
        /// that much more tunnel. <paramref name="before"/>, when it exists, is the
        /// chamber already there (an arm added to a built junction): only the
        /// growth is priced.
        /// </summary>
        public static ChamberPrice Price(in JunctionChamber chamber, IReadOnlyList<ChamberArm> arms, DigClass ground, float floorDepth,
            in JunctionChamber before = default, DigRates rates = null, TunnelRules rules = null)
        {
            var price = new ChamberPrice();
            if (!chamber.Exists || arms == null || arms.Count == 0)
            {
                return price;
            }

            // The tubes inside it are dug with their tunnels already.
            float width = 0f;
            foreach (ChamberArm arm in arms) width += arm.HalfWidth * 2f;
            float area = chamber.Slices != null ? chamber.SliceArea * WideSpanShare : Beyond(chamber, chamber, arms);
            if (before.Exists && chamber.Slices != null)
            {
                area = Math.Max(0f, area - before.PlanArea * WideSpanShare);
            }
            else if (before.Exists)
            {
                area = Math.Max(0f, area - Beyond(before, chamber, arms));
            }

            return PriceOf(chamber, area, width / arms.Count, ground, floorDepth, rates, rules);
        }

        /// <summary>How much an arched crown <paramref name="span"/> metres wide rises over the tubes' tops, metres.</summary>
        public static float CrownRise(float span) => Math.Min(MaxCrownRise, span * CrownRiseShare);

        /// <summary>
        /// What digging <paramref name="area"/> square metres of a chamber's plan costs, beyond the tubes it takes the
        /// place of, and its fit-out as that much more tunnel <paramref name="tubeWidth"/> metres wide. Its floor is
        /// <paramref name="floorDepth"/> under the surface.
        /// </summary>
        public static ChamberPrice PriceOf(in JunctionChamber chamber, float area, float tubeWidth, DigClass ground, float floorDepth, DigRates rates = null, TunnelRules rules = null)
        {
            var price = new ChamberPrice();
            if (!chamber.Exists || area <= 0f)
            {
                return price;
            }

            rates ??= DigRates.Current;
            rules ??= TunnelRules.Current;
            int c = (int)ground;
            float height = Math.Max(0.1f, chamber.Roof - chamber.Floor);
            float depth = Math.Max(height, floorDepth);
            float span = Math.Max(chamber.Width, 1f);
            double cents;
            float perDay;
            if (chamber.Kind == ChamberKind.Box)
            {
                // Dug from the surface down to its floor, walled round and slabbed.
                price.Spoil = area * depth;
                float perimeter = 2f * (chamber.Length + chamber.Width) * area / Math.Max(1f, chamber.PlanArea);
                cents = (double)price.Spoil * rates.CutAndCoverExcavationPerCubicMetreCents[c]
                    + (double)area * rates.CutAndCoverSlabPerSquareMetreCents
                    + (double)perimeter * depth * rates.CutAndCoverWallPerSquareMetreCents;
                perDay = rates.CutAndCoverMetresPerDay[c];
            }
            else
            {
                // Mined: blasted in rock; in soil dug in stages behind sprayed concrete, at a bored tunnel's rate.
                price.Spoil = area * height;
                long blast = rates.DrillAndBlastPerCubicMetreCents[c];
                cents = (double)price.Spoil * (blast > 0 ? blast : rates.TunnelBoringPerCubicMetreCents[c]);
                perDay = rates.DrillAndBlastMetresPerDay[c] > 0f ? rates.DrillAndBlastMetresPerDay[c] : rates.CutAndCoverMetresPerDay[c];
            }

            price.CostCents = (long)Math.Round(cents);

            // A face as wide as the chamber, advancing through it.
            float advance = area / span;
            price.Days = Math.Max(1, (int)Math.Ceiling(advance / Math.Max(0.1f, perDay)));

            // Lighting, ventilation and safety fit-out: as much as that much more tunnel of the arms' width.
            float meanWidth = Math.Max(1f, tubeWidth);
            price.EquipmentCents = (long)Math.Round((double)area / meanWidth * rules.FitOutPerMetreCents);
            return price;
        }

        /// <summary>
        /// The plan area of <paramref name="rect"/> outside every arm's tube (as
        /// <paramref name="chamber"/> cuts them back), square metres: counted on a
        /// grid of at most 100 by 100 points, the same on every machine.
        /// </summary>
        static float Beyond(in JunctionChamber rect, in JunctionChamber chamber, IReadOnlyList<ChamberArm> arms)
        {
            if (rect.Length <= 0f || rect.Width <= 0f)
            {
                return 0f;
            }

            float step = Math.Max(0.5f, Math.Max(rect.Length, rect.Width) / 100f);
            int nu = Math.Max(1, (int)Math.Ceiling(rect.Length / step)), nv = Math.Max(1, (int)Math.Ceiling(rect.Width / step));
            float du = rect.Length / nu, dv = rect.Width / nv;
            Vector2 across = new Vector2(rect.Forward.Y, -rect.Forward.X);
            int outside = 0;
            for (int i = 0; i < nu; i++)
            {
                for (int j = 0; j < nv; j++)
                {
                    Vector2 p = rect.Centre + rect.Forward * ((i + 0.5f) * du - rect.Length * 0.5f) + across * ((j + 0.5f) * dv - rect.Width * 0.5f);
                    bool inTube = false;
                    for (int k = 0; k < arms.Count && k < chamber.Reach.Length && !inTube; k++)
                    {
                        Vector2 d = p - chamber.Node;
                        float along = Vector2.Dot(d, arms[k].Direction);
                        float side = Math.Abs(arms[k].Direction.X * d.Y - arms[k].Direction.Y * d.X);
                        inTube = along >= 0f && along <= chamber.Reach[k] && side <= arms[k].HalfWidth;
                    }

                    if (!inTube) outside++;
                }
            }

            return outside * du * dv;
        }

        /// <summary>The convex hull of the points, anticlockwise from the lowest x (then z); deterministic for the same input.</summary>
        public static List<Vector2> ConvexHull(List<Vector2> points)
        {
            var sorted = new List<Vector2>(points);
            sorted.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            if (sorted.Count < 3)
            {
                return sorted;
            }

            var hull = new List<Vector2>(sorted.Count * 2);
            static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
            foreach (Vector2 p in sorted)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }

            int lower = hull.Count + 1;
            for (int i = sorted.Count - 2; i >= 0; i--)
            {
                Vector2 p = sorted[i];
                while (hull.Count >= lower && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 0f) hull.RemoveAt(hull.Count - 1);
                hull.Add(p);
            }

            hull.RemoveAt(hull.Count - 1);
            return hull;
        }

        /// <summary>
        /// The smallest rectangle round a convex polygon (one of its sides lies
        /// on a side of the polygon): its centre, its longer side's direction and
        /// its length along and width across that.
        /// </summary>
        public static void Enclose(List<Vector2> hull, out Vector2 centre, out Vector2 forward, out float length, out float width)
        {
            centre = hull.Count > 0 ? hull[0] : Vector2.Zero;
            forward = Vector2.UnitY;
            length = width = 0f;
            float best = float.PositiveInfinity;
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 edge = hull[(i + 1) % hull.Count] - hull[i];
                if (edge.LengthSquared() < 1e-8f)
                {
                    continue;
                }

                Vector2 u = Vector2.Normalize(edge), v = new Vector2(-u.Y, u.X);
                float minU = float.PositiveInfinity, maxU = float.NegativeInfinity, minV = float.PositiveInfinity, maxV = float.NegativeInfinity;
                foreach (Vector2 p in hull)
                {
                    float a = Vector2.Dot(p, u), b = Vector2.Dot(p, v);
                    minU = Math.Min(minU, a);
                    maxU = Math.Max(maxU, a);
                    minV = Math.Min(minV, b);
                    maxV = Math.Max(maxV, b);
                }

                float area = (maxU - minU) * (maxV - minV);
                if (area < best - 1e-4f)
                {
                    best = area;
                    centre = u * ((minU + maxU) * 0.5f) + v * ((minV + maxV) * 0.5f);
                    bool alongU = maxU - minU >= maxV - minV;
                    forward = alongU ? u : v;
                    length = alongU ? maxU - minU : maxV - minV;
                    width = alongU ? maxV - minV : maxU - minU;
                }
            }
        }
    }
}
