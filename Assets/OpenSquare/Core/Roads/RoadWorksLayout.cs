using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>What stands at road works (issue #730).</summary>
    public enum RoadWorksPropKind
    {
        /// <summary>A traffic cone, marking off closed lanes.</summary>
        Cone,

        /// <summary>A barrier board 2 m wide, across a closed lane or road.</summary>
        Barrier,

        /// <summary>A 2 m barrier for people on foot, round a closed pavement.</summary>
        PedestrianBarrier,

        /// <summary>The warning sign of road works, for drivers coming in.</summary>
        WorksSign,

        /// <summary>No entry: the way that is closed while the other stays open.</summary>
        NoEntrySign,

        /// <summary>Closed to all vehicles, at both ends of a closed road.</summary>
        RoadClosedSign,
    }

    /// <summary>One thing standing at road works.</summary>
    public struct RoadWorksProp
    {
        public RoadWorksPropKind Kind;

        /// <summary>Metres along the road from its start, and across it from its centre line, to the right positive.</summary>
        public float Along, Across;

        /// <summary>
        /// Which way it faces: 1 on along the road, -1 back towards its start, 0 across it (a
        /// barrier standing lengthways).
        /// </summary>
        public sbyte Facing;
    }

    /// <summary>Strips next to each other that are closed: their edges across the road, and what is in them.</summary>
    public struct RoadWorksBand
    {
        public float Left, Right;

        /// <summary>Whether vehicles drive or park in it, and whether people walk in it.</summary>
        public bool Carriageway, Pavement;
    }

    /// <summary>
    /// How road works are marked off on a stretch of road (issue #730), after the common practice
    /// of European and North American traffic management: cones along the edge of the closed lanes,
    /// closer together on slower roads, drawn in across them over a taper that grows with the speed;
    /// barrier boards across the lanes behind the taper; barriers round a closed pavement; a warning
    /// sign for the drivers of each end, and where only one way stays open, no entry for the other;
    /// a closed road has boards from kerb to kerb at both ends. Pure: strips in, places out.
    /// </summary>
    public sealed class RoadWorksLayout
    {
        /// <summary>The road as the layout sees it.</summary>
        public sealed class Stretch
        {
            /// <summary>Its strips from left to right, looking from its start to its end.</summary>
            public IReadOnlyList<float> Widths;
            public IReadOnlyList<LaneType> Types;
            public IReadOnlyList<LaneDirection> Directions;

            /// <summary>The strips closed; null when the whole road is.</summary>
            public IReadOnlyList<bool> Closed;

            /// <summary>Metres between its junctions, and its speed limit, m/s.</summary>
            public float Length, SpeedLimit;

            public bool LeftHand;
        }

        /// <summary>Metres between cones on streets, and from <see cref="FastFrom"/> m/s on.</summary>
        public const float ConeSpacing = 9f, FastConeSpacing = 18f, FastFrom = 80f / 3.6f;

        /// <summary>A barrier's width, and how far in from the ends of the road the works start, metres.</summary>
        public const float BarrierWidth = 2f, EndSpace = 2f;

        /// <summary>The most barriers along one closed pavement; a longer one has them further apart.</summary>
        public const int MostAlong = 100;

        public readonly List<RoadWorksBand> Bands = new List<RoadWorksBand>();
        public readonly List<RoadWorksProp> Props = new List<RoadWorksProp>();

        /// <summary>
        /// The length of the taper closing <paramref name="width"/> metres of road, metres: about 1 in
        /// 13 at 50 km/h and 1 in 25 at 100 km/h, and never more than a quarter of the stretch.
        /// </summary>
        public static float Taper(float width, float speedLimit, float length)
        {
            float kmh = Math.Max(20f, Math.Min(130f, speedLimit * 3.6f));
            return Math.Min(Math.Max(3f, width * kmh * 0.25f), Math.Max(0f, length) * 0.25f);
        }

        public static RoadWorksLayout Of(Stretch road)
        {
            var layout = new RoadWorksLayout();
            int n = road?.Widths?.Count ?? 0;
            if (n == 0 || !(road.Length > 2f * EndSpace + 1f)) return layout;

            // The strips' edges, from the centre line.
            float total = 0f;
            foreach (float w in road.Widths) total += w;
            var left = new float[n + 1];
            left[0] = -total * 0.5f;
            for (int i = 0; i < n; i++) left[i + 1] = left[i] + road.Widths[i];

            for (int i = 0; i < n; i++)
            {
                if (!IsClosed(road, i)) continue;
                bool vehicles = Vehicles(road.Types[i]), people = road.Types[i] == LaneType.Sidewalk;
                // A pavement keeps a band of its own: it is fenced, not coned.
                if (i > 0 && IsClosed(road, i - 1) && layout.Bands.Count > 0 && layout.Bands[layout.Bands.Count - 1].Pavement == people)
                {
                    RoadWorksBand band = layout.Bands[layout.Bands.Count - 1];
                    band.Right = left[i + 1];
                    band.Carriageway |= vehicles;
                    layout.Bands[layout.Bands.Count - 1] = band;
                }
                else
                {
                    layout.Bands.Add(new RoadWorksBand { Left = left[i], Right = left[i + 1], Carriageway = vehicles, Pavement = people });
                }
            }

            if (layout.Bands.Count == 0) return layout;
            bool whole = true;
            for (int i = 0; i < n; i++) whole &= IsClosed(road, i) || !Vehicles(road.Types[i]) && road.Types[i] != LaneType.Sidewalk;

            foreach (RoadWorksBand band in layout.Bands)
            {
                if (band.Pavement) layout.Fence(road, band, whole);
                else if (band.Carriageway) layout.CloseLanes(road, band, whole, OpenBeside(road, left, band.Left, -1), OpenBeside(road, left, band.Right, 1), FlowIn(road, left, band));
            }

            layout.Signs(road, left, whole);
            return layout;
        }

        /// <summary>Cones along the edges open traffic passes, drawn in over a taper, and boards across.</summary>
        void CloseLanes(Stretch road, RoadWorksBand band, bool whole, bool openLeft, bool openRight, int flow)
        {
            float width = band.Right - band.Left;
            float start = EndSpace, end = road.Length - EndSpace;
            if (whole || !openLeft && !openRight)
            {
                Boards(RoadWorksPropKind.Barrier, band, start, -1);
                Boards(RoadWorksPropKind.Barrier, band, end, 1);
                return;
            }

            // The taper is long where the lane's traffic comes in and short where it goes out; both ways, long at both ends.
            float lead = Taper(width, road.SpeedLimit, road.Length), exit = Math.Min(lead, 5f);
            float first = flow >= 0 ? lead : exit, last = flow <= 0 ? lead : exit;
            float spacing = road.SpeedLimit >= FastFrom ? FastConeSpacing : ConeSpacing;
            foreach (int side in new[] { -1, 1 })
            {
                if (side < 0 ? !openLeft : !openRight) continue;
                float edge = side < 0 ? band.Left + 0.3f : band.Right - 0.3f;
                // From the far side of the lanes to the open one; between two open lanes, from their middle to both.
                float far = openLeft && openRight ? (band.Left + band.Right) * 0.5f : side < 0 ? band.Right - 0.3f : band.Left + 0.3f;
                Cones(start, far, start + first, edge, spacing * 0.5f, true);
                Cones(start + first, edge, end - last, edge, spacing, true);
                Cones(end - last, edge, end, far, spacing * 0.5f, true);
                Add(RoadWorksPropKind.Cone, end, far, -1);
            }

            Boards(RoadWorksPropKind.Barrier, band, start + first + 1f, -1);
            Boards(RoadWorksPropKind.Barrier, band, end - last - 1f, 1);
        }

        /// <summary>Barriers across a closed pavement at both ends, and along it, where people or cars pass beside it.</summary>
        void Fence(Stretch road, RoadWorksBand band, bool whole)
        {
            float start = EndSpace, end = road.Length - EndSpace;
            Boards(RoadWorksPropKind.PedestrianBarrier, band, start, -1);
            Boards(RoadWorksPropKind.PedestrianBarrier, band, end, 1);
            if (whole) return;
            // On the side of the road: towards the centre line.
            float edge = band.Left + band.Right < 0f ? band.Right - 0.15f : band.Left + 0.15f;
            float room = end - start;
            int count = Math.Min(MostAlong, (int)(room / (BarrierWidth + 0.1f)));
            for (int i = 0; i < count; i++) Add(RoadWorksPropKind.PedestrianBarrier, start + room * (i + 0.5f) / count, edge, 0);
        }

        /// <summary>The signs at each end drivers come in by.</summary>
        void Signs(Stretch road, float[] left, bool whole)
        {
            float edgeLeft = float.NaN, edgeRight = float.NaN;
            bool inOpen = false, inClosed = false, backOpen = false, backClosed = false;
            for (int i = 0; i < road.Widths.Count; i++)
            {
                if (!Vehicles(road.Types[i])) continue;
                if (float.IsNaN(edgeLeft)) edgeLeft = left[i];
                edgeRight = left[i + 1];
                if (!Driven(road.Types[i])) continue;
                bool closed = IsClosed(road, i);
                if (road.Directions[i] != LaneDirection.Backward) { inOpen |= !closed; inClosed |= closed; }
                if (road.Directions[i] != LaneDirection.Forward) { backOpen |= !closed; backClosed |= closed; }
            }

            if (float.IsNaN(edgeLeft)) return;
            // Drivers coming in at the start keep to the right of the road (the left, where they keep left); those at its end, to the other side.
            float atStart = road.LeftHand ? edgeLeft - 0.5f : edgeRight + 0.5f, atEnd = road.LeftHand ? edgeRight + 0.5f : edgeLeft - 0.5f;
            Sign(inOpen, inClosed, EndSpace - 1f, atStart, -1);
            Sign(backOpen, backClosed, road.Length - EndSpace + 1f, atEnd, 1);

            void Sign(bool open, bool closed, float along, float across, sbyte facing)
            {
                if (whole)
                {
                    // Both ends, whichever way the road went: nobody drives in.
                    Add(RoadWorksPropKind.RoadClosedSign, along, across, facing);
                    return;
                }

                if (open) Add(RoadWorksPropKind.WorksSign, along, across, facing);
                else if (closed) Add(RoadWorksPropKind.NoEntrySign, along, across, facing);
            }
        }

        void Cones(float along0, float across0, float along1, float across1, float spacing, bool fromFirst)
        {
            float dx = along1 - along0, dy = across1 - across0;
            float length = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dx <= 0f || length < 0.5f) return;
            int count = Math.Max(1, (int)Math.Ceiling(length / spacing));
            for (int i = fromFirst ? 0 : 1; i < count; i++) Add(RoadWorksPropKind.Cone, along0 + dx * i / count, across0 + dy * i / count, -1);
        }

        /// <summary>Boards side by side from edge to edge.</summary>
        void Boards(RoadWorksPropKind kind, in RoadWorksBand band, float along, sbyte facing)
        {
            float width = band.Right - band.Left;
            int count = Math.Max(1, (int)(width / BarrierWidth));
            for (int i = 0; i < count; i++) Add(kind, along, band.Left + width * (i + 0.5f) / count, facing);
        }

        void Add(RoadWorksPropKind kind, float along, float across, sbyte facing) =>
            Props.Add(new RoadWorksProp { Kind = kind, Along = along, Across = across, Facing = facing });

        static bool IsClosed(Stretch road, int i) => road.Closed == null || i < road.Closed.Count && road.Closed[i];

        /// <summary>Whether the strip at an edge of a band, on its outer side, is open to vehicles.</summary>
        static bool OpenBeside(Stretch road, float[] left, float edge, int side)
        {
            for (int i = 0; i < road.Widths.Count; i++)
            {
                float at = side < 0 ? left[i + 1] : left[i];
                if (Math.Abs(at - edge) < 1e-3f && road.Widths[i] > 0f) return !IsClosed(road, i) && Vehicles(road.Types[i]);
            }

            return false;
        }

        /// <summary>Which way a band's lanes go: 1 from start to end, -1 back, 0 both or neither.</summary>
        static int FlowIn(Stretch road, float[] left, RoadWorksBand band)
        {
            bool on = false, back = false;
            for (int i = 0; i < road.Widths.Count; i++)
            {
                if (left[i] < band.Left - 1e-3f || left[i + 1] > band.Right + 1e-3f || !Driven(road.Types[i])) continue;
                on |= road.Directions[i] != LaneDirection.Backward;
                back |= road.Directions[i] != LaneDirection.Forward;
            }

            return on == back ? 0 : on ? 1 : -1;
        }

        static bool Driven(LaneType type) => type == LaneType.Driving || type == LaneType.Bus;

        static bool Vehicles(LaneType type) =>
            Driven(type) || type == LaneType.Biking || type == LaneType.Parking || type == LaneType.SharedLeftTurn || type == LaneType.LightRail ||
            type == LaneType.Shoulder || type == LaneType.Rail || type == LaneType.Construction;
    }
}
