using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The inside outline of a bore across its running surface (#1679): x to the side, y above the road, rails, path
    /// or water. Upright sides, under a roof and over a floor that are each flat or half an ellipse: a circle is both
    /// at its radius, a box neither, a horseshoe a roof half as high as it is wide, a flattened arch a lower one.
    /// The same five figures cut the ground open in the terrain shader (TunnelHoles.hlsl), so any bore they can say needs no code of its own.
    /// </summary>
    public readonly struct BoreOutline
    {
        public readonly float HalfWidth;

        /// <summary>Lowest point of the floor and highest of the roof, metres above the running surface.</summary>
        public readonly float Floor, Roof;

        /// <summary>How far the roof's arch rises above its springing, and the floor's sags below its; 0 for flat.</summary>
        public readonly float RoofRise, FloorSag;

        public BoreOutline(float halfWidth, float floor, float roof, float roofRise = 0f, float floorSag = 0f)
        {
            HalfWidth = Math.Max(0.1f, halfWidth);
            Floor = floor;
            Roof = Math.Max(roof, floor + 0.2f);
            RoofRise = Math.Max(0f, Math.Min(roofRise, Roof - Floor));
            FloorSag = Math.Max(0f, Math.Min(floorSag, Roof - Floor - RoofRise));
        }

        public static BoreOutline Round(float radius, float centreAbove) => new BoreOutline(radius, centreAbove - radius, centreAbove + radius, radius, radius);

        public static BoreOutline Box(float width, float height, float floor) => new BoreOutline(width * 0.5f, floor, floor + height);

        /// <summary>Upright walls under an arch rising <paramref name="rise"/>: a horseshoe, a flattened arch, an old stone tunnel.</summary>
        public static BoreOutline Arched(float width, float height, float floor, float rise) => new BoreOutline(width * 0.5f, floor, floor + height, rise);

        /// <summary>Rise of a flattened arch as a share of its width.</summary>
        public const float FlatArchRise = 0.225f;

        /// <summary>One bore of a section.</summary>
        public static BoreOutline Of(in TunnelSection s)
        {
            float floor = s.CentreAbove - s.InnerHeight * 0.5f;
            switch (s.Shape)
            {
                case TunnelShape.Circular: return Round(s.InnerWidth * 0.5f, s.CentreAbove);
                case TunnelShape.Box: return Box(s.InnerWidth, s.InnerHeight, floor);
                case TunnelShape.FlatArch: return Arched(s.InnerWidth, s.InnerHeight, floor, s.ArchRise > 0f ? s.ArchRise : s.InnerWidth * FlatArchRise);
                default: return Arched(s.InnerWidth, s.InnerHeight, floor, s.ArchRise > 0f ? s.ArchRise : s.InnerWidth * 0.5f);
            }
        }

        public float SpringTop => Roof - RoofRise;
        public float SpringBottom => Floor + FloorSag;

        float Arc(float x)
        {
            float u = x / HalfWidth;
            return (float)Math.Sqrt(Math.Max(0f, 1f - u * u));
        }

        /// <summary>Height of the roof, and of the floor, <paramref name="x"/> metres to the side.</summary>
        public float TopAt(float x) => SpringTop + RoofRise * Arc(x);
        public float BottomAt(float x) => SpringBottom - FloorSag * Arc(x);

        /// <summary>Half the outline's width at a height; 0 above the roof and below the floor.</summary>
        public float HalfWidthAt(float y)
        {
            if (y > Roof || y < Floor) return 0f;
            float u = y > SpringTop && RoofRise > 0f ? (y - SpringTop) / RoofRise : y < SpringBottom && FloorSag > 0f ? (SpringBottom - y) / FloorSag : 0f;
            return HalfWidth * (float)Math.Sqrt(Math.Max(0f, 1f - u * u));
        }

        public bool Contains(float x, float y) => Math.Abs(x) <= HalfWidth && y <= TopAt(x) && y >= BottomAt(x);

        /// <summary>The outline <paramref name="by"/> metres further out all round (or in, when negative).</summary>
        public BoreOutline Grown(float by) => new BoreOutline(HalfWidth + by, Floor - by, Roof + by,
            RoofRise > 0f ? RoofRise + by : 0f, FloorSag > 0f ? FloorSag + by : 0f);

        /// <summary>
        /// The outline as a closed ring of points, counter-clockwise from the right springing (x to the right, y up):
        /// <paramref name="arc"/> pieces to an arch. The same number of points for the same kind of outline, however large.
        /// </summary>
        public List<Vector2> Ring(int arc = 12)
        {
            var ring = new List<Vector2>(2 * arc + 2);
            Half(ring, SpringTop, RoofRise, arc, 1f);
            Half(ring, SpringBottom, FloorSag, arc, -1f);
            return ring;
        }

        void Half(List<Vector2> ring, float spring, float rise, int arc, float up)
        {
            int n = rise > 0f ? arc : 1;
            // A circle's two halves meet at the springing: that point is given once.
            int last = SpringTop - SpringBottom < 1e-3f ? n - 1 : n;
            for (int i = 0; i <= last; i++)
            {
                double a = Math.PI * i / n;
                ring.Add(new Vector2(up * HalfWidth * (float)Math.Cos(a), i == 0 || i == n ? spring : spring + up * rise * (float)Math.Sin(a)));
            }
        }
    }

    /// <summary>One end of a bore.</summary>
    public struct TunnelMouth
    {
        /// <summary>Whether it opens to the daylight there; else the bore goes on (into the next one, a station or a chamber) or is blind.</summary>
        public bool Open;

        /// <summary>The entrance to draw; <see cref="TunnelPortalKind.Auto"/> is drawn as a headwall.</summary>
        public TunnelPortalKind Kind;

        /// <summary>Metres of hood standing out before the mouth, along the track.</summary>
        public float Hood;

        /// <summary>Metres of hood over the track before the mouth, dark as the bore; 0 for an entrance without one.</summary>
        public readonly float Covered => Kind == TunnelPortalKind.Hood || Kind == TunnelPortalKind.VentedHood ? Hood : 0f;

        public static TunnelMouth Opens(TunnelPortalKind kind, float hood = 0f) => new TunnelMouth { Open = true, Kind = kind, Hood = hood };
    }

    /// <summary>
    /// One bore, as it is drawn and as the camera moves in it (#1679). Whoever has tunnels makes these and hands them
    /// to <see cref="TunnelBoreRegistry"/> (<see cref="ITunnelBores"/>). Not to be changed once handed over: a changed bore is a new object.
    /// </summary>
    public sealed class TunnelBore
    {
        /// <summary>The bore's own running surface (road, top of rails, path, water), point by point, at least two. World metres, y up.</summary>
        public Vector3[] Path;

        public TunnelUse Use;
        public BoreOutline Outline;

        /// <summary>Thickness of the lining or wall round the outline.</summary>
        public float Lining = 0.4f;

        public TunnelMouth Start, End;

        /// <summary>Bores with the same number (not 0) share one entrance where they come out side by side: twin bores, a service bore. Use an id of your own system's.</summary>
        public long Tunnel;

        /// <summary>Level of the flat floor drawn between the walls, against the running surface: a little under a road, the canal's bed under water.</summary>
        public float FloorLevel = -0.15f;

        /// <summary>Raised walkways along the walls: which sides (seen from the start), how wide, how high above the running surface.</summary>
        public bool WalkwayLeft, WalkwayRight;
        public float WalkwayWidth = 0.9f, WalkwayHeight = 0.2f;

        /// <summary>Whether its lamps burn, and metres between them (0: it has none).</summary>
        public bool Lit = true;
        public float LampSpacing = 12f;

        /// <summary>A bored lining shows its rings, this many metres apart; 0 for a smooth wall.</summary>
        public float RingLength;

        /// <summary>A second deck in it: its underside and its road surface, metres above the running surface; 0 for none.</summary>
        public float DeckUnder, DeckTop;

        /// <summary>The stretch the second deck reaches across, metres along the path; <see cref="DeckTo"/> 0 for all of it.</summary>
        public float DeckFrom, DeckTo;

        /// <summary>Whether there is a deck across the bore at a place along it.</summary>
        public bool HasDeckAt(float along) => DeckTop > DeckUnder && DeckUnder > 0f && (!(DeckTo > 0f) || (along >= DeckFrom && along <= DeckTo));

        /// <summary>
        /// A chamber other bores run into (a junction, a cavern): its path is its middle line, its ends are walls, and all its
        /// walls are opened where another bore ends or runs on inside it. Those bores leave their part in it out (<see cref="Gaps"/>).
        /// </summary>
        public bool Room;

        /// <summary>Stretches without lining, metres along the path: where it runs through a station box or a junction's chamber, drawn by others.</summary>
        public (float From, float To)[] Gaps;

        float[] m_Along;

        /// <summary>Metres along the path to each of its points, on the ground plane.</summary>
        public float[] Along
        {
            get
            {
                if (m_Along != null) return m_Along;
                var along = new float[Path.Length];
                for (int i = 1; i < along.Length; i++)
                {
                    float dx = Path[i].X - Path[i - 1].X, dz = Path[i].Z - Path[i - 1].Z;
                    along[i] = along[i - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
                }

                return m_Along = along;
            }
        }

        public float Length => Along[Along.Length - 1];

        /// <summary>The path's point <paramref name="along"/> metres in, and which way it runs there (level, towards the end).</summary>
        public Vector3 At(float along, out Vector2 forward)
        {
            float[] a = Along;
            int k = 1;
            while (k < a.Length - 1 && along > a[k]) k++;
            float piece = Math.Max(1e-4f, a[k] - a[k - 1]);
            forward = Level(Path[k] - Path[k - 1]);
            return Vector3.Lerp(Path[k - 1], Path[k], Math.Max(0f, Math.Min(1f, (along - a[k - 1]) / piece)));
        }

        /// <summary>Whether two bores are drawn alike: the old object may then stay in use, with what is drawn of it.</summary>
        public static bool Same(TunnelBore a, TunnelBore b)
        {
            if (a == null || b == null) return false;
            if (a.Use != b.Use || a.Lining != b.Lining || a.Tunnel != b.Tunnel || a.FloorLevel != b.FloorLevel || a.WalkwayLeft != b.WalkwayLeft || a.WalkwayRight != b.WalkwayRight
                || a.WalkwayWidth != b.WalkwayWidth || a.WalkwayHeight != b.WalkwayHeight || a.Lit != b.Lit || a.LampSpacing != b.LampSpacing || a.RingLength != b.RingLength
                || a.DeckUnder != b.DeckUnder || a.DeckTop != b.DeckTop || a.DeckFrom != b.DeckFrom || a.DeckTo != b.DeckTo || a.Room != b.Room || !Same(a.Start, b.Start) || !Same(a.End, b.End)) return false;
            BoreOutline o = a.Outline, p = b.Outline;
            if (o.HalfWidth != p.HalfWidth || o.Floor != p.Floor || o.Roof != p.Roof || o.RoofRise != p.RoofRise || o.FloorSag != p.FloorSag || a.Path.Length != b.Path.Length) return false;
            for (int i = 0; i < a.Path.Length; i++)
            {
                if (a.Path[i] != b.Path[i]) return false;
            }

            int gaps = a.Gaps?.Length ?? 0;
            if (gaps != (b.Gaps?.Length ?? 0)) return false;
            for (int i = 0; i < gaps; i++)
            {
                if (a.Gaps[i] != b.Gaps[i]) return false;
            }

            return true;
        }

        static bool Same(in TunnelMouth a, in TunnelMouth b) => a.Open == b.Open && a.Kind == b.Kind && a.Hood == b.Hood;

        internal static Vector2 Level(Vector3 v)
        {
            float l = (float)Math.Sqrt(v.X * v.X + v.Z * v.Z);
            return l > 1e-5f ? new Vector2(v.X / l, v.Z / l) : new Vector2(0f, 1f);
        }
    }

    /// <summary>
    /// A system with bores to be drawn and entered: roads and railways, funiculars, monorails, paths, canals (#1679).
    /// Register one with <see cref="TunnelBoreRegistry.Register"/>. Main thread only.
    /// </summary>
    public interface ITunnelBores
    {
        /// <summary>A number that changes whenever <see cref="AddBores"/> would give something else. Read every frame: keep it cheap.</summary>
        uint BoresVersion { get; }

        /// <summary>Adds every bore there is now. Give the same object for a bore that has not changed: what is drawn of it is then kept.</summary>
        void AddBores(List<TunnelBore> into);
    }
}
