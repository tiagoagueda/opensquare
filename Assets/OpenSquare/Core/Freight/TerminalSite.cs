using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>A loading place or store as its paving needs it (#2068): a stretch beside a track, or a rectangle on the ground.</summary>
    public sealed class PavedPart
    {
        /// <summary>A key of <see cref="Surfaces.SurfaceMaterials"/>.</summary>
        public string Surface;

        /// <summary>The track it is beside, its ends in metres along it, its side (+1 right, -1 left, 0 both) and its width; null on the ground.</summary>
        public PlatformTrack Track;
        public float From, To, Width;
        public int Side;

        /// <summary>On the ground: its rectangle, its front the way it points.</summary>
        public Rect2 Ground;

        /// <summary>Lorries drive onto it (<see cref="TerminalPaving.IsOpen(LoadingPlaceKind)"/>).</summary>
        public bool Open;

        /// <summary>A building with lorry doors: beside a track, lorries come to it only from the side away from that (<see cref="TerminalPaving.HasDoors(LoadingPlaceKind)"/>).</summary>
        public bool Doors;

        /// <summary>The lorries' way goes there.</summary>
        public bool Served;

        /// <summary>Lorries come to it from the road in front, which the paving runs on to.</summary>
        public bool FacesRoad;

        /// <summary>A rolling road's ramp: it lies on its track, and lorries come to it from behind the track's end.</summary>
        public bool Ramp;

        /// <summary>Metres from the track's middle to the near edge of the place; NaN for the usual ones. Asked of the railway's rules where the site is made, which a worker must not read.</summary>
        public float Edge = float.NaN;

        /// <summary>The ground it covers, in pieces that follow its track's bends; filled by <see cref="TerminalGround"/>.</summary>
        internal readonly List<Rect2> Rects = new List<Rect2>();

        /// <summary>A ramp with paved ground behind its track: the way goes there instead.</summary>
        internal bool HasApron;
    }

    /// <summary>A road or track on the ground near a terminal (#2068), as points along its middle.</summary>
    public sealed class SiteLine
    {
        public float3[] Points;
        public float HalfWidth;

        /// <summary>A track lorries may cross on the level: one of a terminal's own, never a running line.</summary>
        public bool Crossable;

        /// <summary>The stretch of it where they may, metres from its start: away from its points and its buffer stop.</summary>
        public float CrossFrom, CrossTo;
    }

    /// <summary>
    /// A goods terminal and what stands round it, as <see cref="TerminalGround"/> needs it (#2068). Unity-free: the game fills
    /// one from the built city, tests by hand. It is handed to a worker whole: nothing in it is shared with the city.
    /// </summary>
    public sealed class TerminalSite
    {
        public readonly List<PavedPart> Parts = new List<PavedPart>();

        /// <summary>The ground of the lorry gates, each looking at its road.</summary>
        public readonly List<Rect2> Gates = new List<Rect2>();

        /// <summary>What no way may cross: buildings, other terminals' parts, platforms, whatever else stands there.</summary>
        public readonly List<Rect2> Blocks = new List<Rect2>();

        public readonly List<SiteLine> Roads = new List<SiteLine>(), Tracks = new List<SiteLine>();

        /// <summary>The ground it was filled from (min x, min z, max x, max z): nothing is known beyond it.</summary>
        public float4 Box;

        /// <summary>The ground's height; null: 0 everywhere.</summary>
        public Func<float2, float> Height;

        /// <summary>Whether no lorry can drive there: water, or off the map; null: nowhere.</summary>
        public Func<float2, bool> Closed;

        /// <summary>Puts it on a copy of the ground, which a worker may read.</summary>
        public void StandOn(GroundSnapshot ground)
        {
            Height = ground.HeightAt;
            Closed = ground.IsClosed;
        }

        internal float HeightAt(float2 p) => Height?.Invoke(p) ?? 0f;

        /// <summary>Changes with anything in it but the ground: what is drawn stays as it is while this does.</summary>
        public ulong Key()
        {
            ulong h = 14695981039346656037UL;
            void Add(float v) => h = (h ^ math.asuint(v)) * 1099511628211UL;
            void AddRect(in Rect2 r)
            {
                Add(r.Centre.x);
                Add(r.Centre.y);
                Add(r.Forward.x);
                Add(r.Forward.y);
                Add(r.HalfSize.x);
                Add(r.HalfSize.y);
            }

            void AddPoint(float3 p)
            {
                Add(p.x);
                Add(p.y);
                Add(p.z);
            }

            foreach (PavedPart p in Parts)
            {
                foreach (char c in p.Surface ?? string.Empty) Add(c);
                Add((p.Open ? 1 : 0) + (p.Served ? 2 : 0) + (p.FacesRoad ? 4 : 0) + (p.Ramp ? 8 : 0) + (p.Doors ? 16 : 0));
                if (p.Track == null)
                {
                    AddRect(p.Ground);
                    continue;
                }

                AddPoint(p.Track.Curve.A);
                AddPoint(p.Track.Curve.B);
                AddPoint(p.Track.Curve.C);
                AddPoint(p.Track.Curve.D);
                Add((p.Track.StartDeadEnd ? 1 : 0) + (p.Track.EndDeadEnd ? 2 : 0));
                Add(p.From);
                Add(p.To);
                Add(p.Width);
                Add(p.Side);
                Add(p.Edge);
            }

            Add(Gates.Count);
            foreach (Rect2 r in Gates) AddRect(r);
            Add(Blocks.Count);
            foreach (Rect2 r in Blocks) AddRect(r);
            foreach (List<SiteLine> lines in new[] { Roads, Tracks })
            {
                Add(lines.Count);
                foreach (SiteLine l in lines)
                {
                    Add(l.HalfWidth);
                    Add(l.Crossable ? 1 : 0);
                    Add(l.CrossFrom);
                    Add(l.CrossTo);
                    foreach (float3 p in l.Points) AddPoint(p);
                }
            }

            return h;
        }
    }
}
