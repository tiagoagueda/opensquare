using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Surfaces
{
    /// <summary>What a kind of item does beyond being seen. The game asks for the effect, never for the kind.</summary>
    [Flags]
    public enum SurfaceEffects
    {
        None = 0,

        /// <summary>People walk across it (a plaza).</summary>
        Walkable = 1,

        /// <summary>Vehicles keep off it (a painted island), stop short of it (a box junction).</summary>
        NoDriving = 2,
        KeepClear = 4,

        /// <summary>It colours the lane it lies on (a bus or cycle lane).</summary>
        LaneTint = 8,
    }

    /// <summary>One polygon to draw, on the map (x, z).</summary>
    public readonly struct SurfacePolygon
    {
        public readonly float2[] Ring;

        /// <summary>A key of <see cref="SurfaceMaterials"/>.</summary>
        public readonly string Material;

        /// <summary>Which way its pattern runs, degrees clockwise from north.</summary>
        public readonly float Yaw;

        public SurfacePolygon(float2[] ring, string material, float yaw)
        {
            Ring = ring;
            Material = material;
            Yaw = yaw;
        }
    }

    /// <summary>One ground stamp to draw.</summary>
    public readonly struct SurfaceDecal
    {
        /// <summary>A key of <see cref="SurfaceStamps"/>.</summary>
        public readonly string Stamp;
        public readonly float2 Centre;
        public readonly float Yaw;

        /// <summary>Width and length, metres.</summary>
        public readonly float2 Size;

        public SurfaceDecal(string stamp, float2 centre, float yaw, float2 size)
        {
            Stamp = stamp;
            Centre = centre;
            Yaw = yaw;
            Size = size;
        }
    }

    /// <summary>What an item is drawn as: polygons and stamps laid flat on its surface.</summary>
    public sealed class SurfacePrimitives
    {
        public readonly List<SurfacePolygon> Polygons = new List<SurfacePolygon>();
        public readonly List<SurfaceDecal> Decals = new List<SurfaceDecal>();

        public void Clear()
        {
            Polygons.Clear();
            Decals.Clear();
        }
    }

    /// <summary>One kind of item: how it is drawn, how far it reaches, what it does.</summary>
    public sealed class SurfaceKindDef
    {
        public SurfaceKind Kind;
        public SurfaceEffects Effects;

        /// <summary>Adds what it is drawn as. The item's <see cref="SurfaceItem.World"/> is up to date; the frame is there for lines that must follow a road between their points.</summary>
        public Action<SurfaceItem, ISurfaceFrame, SurfacePrimitives> Build;

        /// <summary>How far it reaches beyond its points, metres; null for not at all.</summary>
        public Func<SurfaceItem, float> Reach;

        /// <summary>Whether it is under a place on the map, give or take a slack in metres.</summary>
        public Func<SurfaceItem, float2, float, bool> Hit;

        /// <summary>It lies along a line, cut where the line leaves one road for the next, as a strip is.</summary>
        public bool Line;

        /// <summary>The fewest and the most points an item has.</summary>
        public int MinPoints = 1, MaxPoints = SurfaceRules.MaxPoints;
    }

    /// <summary>
    /// The kinds the layer knows. A new kind appends to <see cref="SurfaceKind"/> and registers
    /// here: the layer, its saves, picking and drawing then take it with no other change.
    /// </summary>
    public static class SurfaceKinds
    {
        static readonly Dictionary<SurfaceKind, SurfaceKindDef> s_Kinds = new Dictionary<SurfaceKind, SurfaceKindDef>();

        static SurfaceKinds()
        {
            Register(new SurfaceKindDef { Kind = SurfaceKind.Area, MinPoints = 3, Build = BuildArea, Hit = HitArea });
            Register(new SurfaceKindDef
            {
                Kind = SurfaceKind.Plaza, MinPoints = 3, MaxPoints = PlazaRules.MaxCorners, Effects = SurfaceEffects.Walkable, Build = BuildArea, Hit = HitArea,
            });
            Register(new SurfaceKindDef
            {
                Kind = SurfaceKind.Strip, MinPoints = 2, Line = true, Build = BuildStrip, Reach = item => item.Width,
                Hit = (item, at, slack) =>
                {
                    SurfaceGeometry.NearestOn(item.World, false, at, out float off);
                    return off <= item.Width * 0.5f + slack;
                },
            });
            Register(new SurfaceKindDef
            {
                Kind = SurfaceKind.Stamp, MinPoints = 1, MaxPoints = 1, Build = BuildStamp, Reach = item => math.length(StampSize(item)) * 0.5f,
                Hit = (item, at, slack) => math.distance(item.World[0], at) <= math.cmin(StampSize(item)) * 0.5f + slack,
            });
            Roads.Paint.RoadPaint.Register(); // road markings (#1406)
        }

        public static void Register(SurfaceKindDef def)
        {
            if (def?.Build == null || def.Hit == null) throw new ArgumentException("A surface kind needs a way to draw it and to pick it.", nameof(def));
            s_Kinds[def.Kind] = def;
        }

        /// <summary>The kind, or null when nothing registered it.</summary>
        public static SurfaceKindDef Of(SurfaceKind kind) => s_Kinds.TryGetValue(kind, out SurfaceKindDef def) ? def : null;

        public static bool Has(SurfaceItem item, SurfaceEffects effect) => ((Of(item.Kind)?.Effects ?? 0) & effect) != 0;

        /// <summary>How far an item reaches beyond its points, metres.</summary>
        public static float Reach(SurfaceItem item) => Of(item.Kind)?.Reach?.Invoke(item) ?? 0f;

        public static float2 StampSize(SurfaceItem item) => (SurfaceStamps.Of(item.Material)?.Size ?? new float2(1f, 1f)) * item.Scale;

        static bool HitArea(SurfaceItem item, float2 at, float slack) => SurfaceGeometry.DistanceToArea(item.World, at) <= slack;

        static void BuildArea(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into) =>
            into.Polygons.Add(new SurfacePolygon(item.World, item.Material, item.WorldYaw));

        static void BuildStrip(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into)
        {
            foreach (float2[] quad in SurfaceGeometry.Band(Followed(item, frame), item.Width))
            {
                float2 along = (quad[2] + quad[3] - quad[0] - quad[1]) * 0.5f;
                into.Polygons.Add(new SurfacePolygon(quad, item.Material, math.degrees(math.atan2(along.x, along.y))));
            }
        }

        static void BuildStamp(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into) =>
            into.Decals.Add(new SurfaceDecal(item.Material, item.World[0], item.WorldYaw, StampSize(item)));

        /// <summary>The item's line on the map: following its road's curve between its points when it is anchored to one.</summary>
        public static List<float2> Followed(SurfaceItem item, ISurfaceFrame frame, float every = 2f)
        {
            var line = new List<float2>();
            if (item.Anchor.Kind != SurfaceAnchorKind.Segment || frame == null || !frame.Has(item.Anchor))
            {
                line.AddRange(item.World);
                return line;
            }

            line.Add(frame.ToWorld(item.Anchor, item.Points[0]));
            for (int i = 1; i < item.Points.Length; i++)
            {
                float2 a = item.Points[i - 1], b = item.Points[i];
                int steps = math.clamp((int)math.ceil(math.distance(a, b) / every), 1, 512);
                for (int s = 1; s <= steps; s++) line.Add(frame.ToWorld(item.Anchor, a + (b - a) * (s / (float)steps)));
            }

            return line;
        }
    }
}
