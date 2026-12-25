using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The parts of freight terminals that stood by a piece of track as it was taken up (#1646), noted for the undo that lays
    /// it again: they and the track stood side by side, closer than <see cref="FreightGuard.CrossingRefusal"/> lets either be
    /// built now (a yard's own parts, a gantry over its tracks), so they do not count against it. Only what the save keeps is
    /// written, by persistent id, for the undo command's bytes must be the same on every machine.
    /// </summary>
    public sealed class FreightStood
    {
        /// <summary>What a part is to the track that is laid again.</summary>
        public enum Part : byte
        {
            /// <summary>Built since, or made bigger or moved: asked as any.</summary>
            New,

            /// <summary>It stood there, and covers no more than it did.</summary>
            Stood,

            /// <summary>From before, but not there as the track went: cleared in the same drag and put back first. It may be near, not in the way.</summary>
            Back,
        }

        /// <summary>How far from the track's box the middle of a store, a gate or a place on the ground is noted, besides its own size, m.</summary>
        const float Near = 60f;

        /// <summary>How far a place that did not change may seem to have moved, measured along another piece of its track, m.</summary>
        const float Same = 0.2f;

        struct Place
        {
            public bool Ground;
            public float From, To, Width, Yaw;
            public sbyte Side;
            public float2 Centre, Size;
            public Bezier3 Curve;
        }

        ulong m_Next;   // the id the next thing built would get: what was built since has no lower one
        readonly HashSet<ulong> m_Fixed = new HashSet<ulong>();   // stores and gates: they cannot be moved or resized
        readonly Dictionary<ulong, Place> m_Places = new Dictionary<ulong, Place>();

        /// <summary>Notes the parts by <paramref name="segments"/>, still built, for <see cref="Read"/>.</summary>
        public static void Write(EntityManager em, IReadOnlyList<Entity> segments, BinaryWriter to)
        {
            to.Write(PersistentIds.PeekNext(em));
            var still = new List<ulong>();
            var places = new List<Entity>();
            if (segments.Count > 0 && FreightQueries.Any(em))
            {
                var boxes = new List<float4>();
                foreach (Entity s in segments) boxes.Add(em.GetComponentData<RoadSegment>(s).Curve.BoundsXZ());
                bool By(float2 centre, float size) => boxes.Exists(b => PlatformGeometry.Gap(b, new float4(centre, centre)) <= size + Near);
                foreach (Entity e in FreightQueries.All<FreightStorage>(em))
                {
                    FreightStorage s = em.GetComponentData<FreightStorage>(e);
                    if (By(s.Centre, s.Size.x + s.Size.y)) still.Add(PersistentIds.Of(em, e));
                }

                foreach (Entity e in FreightQueries.All<TerminalPart>(em))
                {
                    if (By(em.GetComponentData<TerminalPart>(e).Centre, 0f)) still.Add(PersistentIds.Of(em, e));
                }

                foreach (Entity e in FreightQueries.All<LoadingPlace>(em))
                {
                    LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                    if (p.Host == LoadingHost.Ground ? By(p.Centre, p.Size.x + p.Size.y) : boxes.Exists(b => FreightQueries.MayReach(em, e, b, Near))) places.Add(e);
                }
            }

            to.Write(still.Count);
            foreach (ulong id in still) to.Write(id);
            to.Write(places.Count);
            foreach (Entity e in places)
            {
                Place p = Of(em, em.GetComponentData<LoadingPlace>(e));
                to.Write(PersistentIds.Of(em, e));
                to.Write(p.Ground);
                to.Write(p.Width);
                if (p.Ground)
                {
                    Put(to, p.Centre);
                    Put(to, p.Size);
                    to.Write(p.Yaw);
                    continue;
                }

                to.Write(p.From);
                to.Write(p.To);
                to.Write(p.Side);
                foreach (float3 c in new[] { p.Curve.A, p.Curve.B, p.Curve.C, p.Curve.D })
                {
                    Put(to, c.xz);
                    to.Write(c.y);
                }
            }
        }

        public static FreightStood Read(BinaryReader from)
        {
            var stood = new FreightStood { m_Next = from.ReadUInt64() };
            int count = from.ReadInt32();
            for (int i = 0; i < count; i++) stood.m_Fixed.Add(from.ReadUInt64());
            count = from.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                ulong id = from.ReadUInt64();
                var p = new Place { Ground = from.ReadBoolean(), Width = from.ReadSingle() };
                if (p.Ground)
                {
                    p.Centre = Get(from);
                    p.Size = Get(from);
                    p.Yaw = from.ReadSingle();
                }
                else
                {
                    p.From = from.ReadSingle();
                    p.To = from.ReadSingle();
                    p.Side = from.ReadSByte();
                    p.Curve = new Bezier3(Point(from), Point(from), Point(from), Point(from));
                }

                stood.m_Places[id] = p;
            }

            return stood;
        }

        /// <summary>What a place, a store or a gate that stands now was as the track was taken up.</summary>
        public Part Of(EntityManager em, Entity e)
        {
            ulong id = PersistentIds.Of(em, e);
            if (id >= m_Next) return Part.New;
            if (m_Fixed.Contains(id)) return Part.Stood;
            if (!m_Places.TryGetValue(id, out Place was)) return Part.Back;
            return Within(Of(em, em.GetComponentData<LoadingPlace>(e)), was) ? Part.Stood : Part.New;
        }

        static Place Of(EntityManager em, in LoadingPlace p)
        {
            bool ground = p.Host == LoadingHost.Ground;
            return new Place
            {
                Ground = ground, From = p.From, To = p.To, Side = p.Side, Width = p.Width, Centre = p.Centre, Size = p.Size, Yaw = p.Yaw,
                Curve = !ground && p.Segment != Entity.Null && em.Exists(p.Segment) && em.HasComponent<RoadSegment>(p.Segment) ? em.GetComponentData<RoadSegment>(p.Segment).Curve : default,
            };
        }

        /// <summary>Whether a place covers no ground it did not; its track may have been cut or joined since, so it is measured along the old one.</summary>
        static bool Within(in Place now, in Place was)
        {
            if (now.Ground != was.Ground) return false;
            if (now.Ground)
            {
                Rect2 old = FreightQueries.GroundOf(was.Centre, was.Size, was.Yaw), r = FreightQueries.GroundOf(now.Centre, now.Size, now.Yaw);
                foreach (float2 corner in new[] { new float2(-1f, -1f), new float2(1f, -1f), new float2(1f, 1f), new float2(-1f, 1f) })
                {
                    if (!old.Contains(r.Point(corner * r.HalfSize), Same)) return false;
                }

                return true;
            }

            var span = new float2(now.From, now.To);
            int side = now.Side;
            Bezier3 a = now.Curve, b = was.Curve;
            if (!(a.A.Equals(b.A) && a.B.Equals(b.B) && a.C.Equals(b.C) && a.D.Equals(b.D)))
            {
                var arc = new ArcLength(a);
                foreach (float along in new[] { now.From, now.To })
                {
                    float3 p = a.Position(arc.TAt(along));
                    if (math.distance(b.Position(b.ClosestT(p, 64)).xz, p.xz) > Same) return false;
                }

                span = PlatformSpans.Onto(a, now.From, now.To, b, out bool reversed);
                if (reversed) side = -side;
            }

            return (was.Side == 0 || side == was.Side) && now.Width <= was.Width + Same && span.x >= was.From - Same && span.y <= was.To + Same;
        }

        static void Put(BinaryWriter to, float2 p)
        {
            to.Write(p.x);
            to.Write(p.y);
        }

        static float2 Get(BinaryReader from) => new float2(from.ReadSingle(), from.ReadSingle());

        static float3 Point(BinaryReader from)
        {
            float2 at = Get(from);
            return new float3(at.x, from.ReadSingle(), at.y);
        }
    }
}
