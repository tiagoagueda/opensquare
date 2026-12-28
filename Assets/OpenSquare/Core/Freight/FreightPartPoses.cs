using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>One model of a freight terminal where it stands on the map (#1363): its foot, its turn clockwise from north in degrees, and its stretch along its own axes.</summary>
    public struct PlacedPiece
    {
        public string Id;
        public float3 Position;
        public float Yaw;
        public float3 Scale;
    }

    /// <summary>
    /// Puts the pieces of <see cref="FreightPartModels"/> on the map (#1363): beside a track each piece follows its bends, on
    /// the ground they stand square to the front. Also how full a part looks. Unity-free.
    /// </summary>
    public static class FreightPartPoses
    {
        /// <summary>How many steps of fullness a part is drawn in: fewer than its goods change, so that it is seldom drawn again.</summary>
        public const int FillSteps = 16;

        /// <summary>Metres between the masts that light a gantry's rows, and how far in from its back they stand, clear of its rail and its containers.</summary>
        public const float MastPitch = 120f, MastInset = 1.5f;

        /// <summary>The narrowest gantry with room for masts at its back, metres.</summary>
        const float MastRoom = 20f;

        static float YawOf(float2 forward) => math.degrees(math.atan2(forward.x, forward.y));

        static PlacedPiece Placed(in PartPiece p, float2 at, float ground, float2 forward) => new PlacedPiece
        {
            Id = p.Id, Position = new float3(at.x, ground + p.Up, at.y), Yaw = YawOf(p.Turn ? -forward : forward), Scale = new float3(p.ScaleX, p.ScaleY, p.ScaleZ),
        };

        /// <summary>
        /// Pieces of a place beside a track, from <paramref name="from"/> to <paramref name="to"/> metres along it, on its
        /// <paramref name="side"/> (+1 right, -1 left, 0 both). Their +X looks at the track, so on its right they run
        /// against it.
        /// </summary>
        public static void Beside(PlatformTrack track, float from, float to, int side, float width, IReadOnlyList<PartPiece> pieces, List<PlacedPiece> into)
        {
            if (track == null || !(to > from)) return;
            int s = side > 0 ? 1 : side < 0 ? -1 : 0;
            float edge = s == 0 || track.Section == null ? float.NaN : PlatformGeometry.EdgeOffset(track.Section, s);
            float middle = (from + to) * 0.5f, off = s == 0 ? 0f : (float.IsNaN(edge) ? PlatformGeometry.TrackToEdge : edge) + width * 0.5f;
            foreach (PartPiece p in pieces)
            {
                float t = track.Arc.TAt(math.clamp(middle + (s > 0 ? -p.Along : p.Along), 0f, track.Length));
                float3 on = track.Curve.Position(t);
                float2 along = math.normalizesafe(track.Curve.Direction(t).xz, new float2(0f, 1f));
                float2 right = new float2(along.y, -along.x);
                // Towards the track is less far out; centred on it, right is the pieces' own +X.
                float across = s == 0 ? p.Across : s * (off - p.Across);
                into.Add(Placed(p, on.xz + right * across, on.y, s > 0 ? -along : along));
            }
        }

        /// <summary>Lifts the pieces placed from the <paramref name="first"/> on: those on the deck of a platform.</summary>
        public static void Raise(List<PlacedPiece> pieces, int first, float metres)
        {
            for (int i = first; i < pieces.Count; i++)
            {
                PlacedPiece p = pieces[i];
                p.Position.y += metres;
                pieces[i] = p;
            }
        }

        /// <summary>
        /// Pieces on a rectangle whose front, the way <see cref="Rect2.Forward"/> points, is their +X.
        /// <paramref name="height"/> gives the ground's height; each piece stands on it, or with <paramref name="level"/>
        /// (a building) all stand at the middle's.
        /// </summary>
        public static void OnGround(in Rect2 ground, bool level, Func<float2, float> height, IReadOnlyList<PartPiece> pieces, List<PlacedPiece> into)
        {
            float2 front = ground.Forward, along = new float2(-front.y, front.x);
            float middle = level ? height(ground.Centre) : 0f;
            foreach (PartPiece p in pieces)
            {
                float2 at = ground.Centre + front * p.Across + along * p.Along;
                into.Add(Placed(p, at, level ? middle : height(at), along));
            }
        }

        /// <summary>A lorry gate across its rectangle: one model for every two lanes, side by side.</summary>
        public static void Gate(in Rect2 ground, int lanes, Func<float2, float> height, List<PlacedPiece> into)
        {
            PartModel m = FreightPartModels.Gate;
            int n = math.max(1, (lanes + 1) / 2);
            float each = ground.HalfSize.x * 2f / n, y = height(ground.Centre);
            for (int i = 0; i < n; i++)
            {
                float2 at = ground.Centre + ground.Right * ((i + 0.5f) * each - ground.HalfSize.x);
                into.Add(new PlacedPiece
                {
                    Id = m.Id, Position = new float3(at.x, y, at.y), Yaw = YawOf(ground.Forward), Scale = new float3(each / m.Width, 1f, ground.HalfSize.y * 2f / m.Length),
                });
            }
        }

        /// <summary>The masts behind a gantry's containers; none on a narrow one.</summary>
        public static void Masts(LoadingPlaceKind kind, float length, float width, List<PartPiece> into)
        {
            if (kind != LoadingPlaceKind.ContainerGantry || width < MastRoom || !(length > 0f)) return;
            int n = math.max(1, (int)math.round(length / MastPitch));
            for (int i = 0; i < n; i++)
            {
                into.Add(new PartPiece { Id = FreightPartModels.Floodlight.Id, Across = MastInset - width * 0.5f, Along = ((i + 0.5f) / n - 0.5f) * length, ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f });
            }
        }

        /// <summary>Whether a kind is a ramp, which rises towards the end of its track.</summary>
        public static bool IsRamp(LoadingPlaceKind kind) => kind == LoadingPlaceKind.VehicleRamp || kind == LoadingPlaceKind.RollingRoadRamp;

        /// <summary>Whether the nearer dead end of the track is behind a ramp's pieces, so that they are turned to it (<see cref="TurnRound"/>); false without one.</summary>
        public static bool RampLooksAway(PlatformTrack track, float from, float to, int side)
        {
            if (track == null || (!track.StartDeadEnd && !track.EndDeadEnd)) return false;
            bool atStart = track.StartDeadEnd && (!track.EndDeadEnd || from < track.Length - to);
            // On the track's right the pieces run against it: their +Z is its start.
            return atStart != side > 0;
        }

        /// <summary>
        /// Puts a rolling road's ramp on its track, in line with the train (#1695), for <see cref="Beside"/> with side 0: over the
        /// middle of the track and rising away from the dead end, so that its head is at the wagons and lorries come from behind the
        /// end of the track.
        /// </summary>
        public static void InLine(PlatformTrack track, float from, float to, List<PartPiece> pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                PartPiece p = pieces[i];
                p.Across = 0f;
                pieces[i] = p;
            }

            if (track != null && track.EndDeadEnd && !RampLooksAway(track, from, to, 0)) TurnRound(pieces);
        }

        /// <summary>Turns a place's pieces end for end, each staying as far from the track.</summary>
        public static void TurnRound(List<PartPiece> pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                PartPiece p = pieces[i];
                p.Along = -p.Along;
                p.Turn = !p.Turn;
                pieces[i] = p;
            }
        }

        // ---- how full ------------------------------------------------------------------------

        /// <summary>How full a store looks, in steps of <see cref="FillSteps"/>: what lies at its terminal of the classes it keeps, against the room for them.</summary>
        public static int StoreFill(FreightStorageKind kind, TankProduct product, bool parcels, IReadOnlyList<TerminalUse> uses) =>
            FillOf(uses, s => FreightStorageKinds.Keeps(kind, product, s, parcels));

        /// <summary>The same for a place's own buffer: the classes it works.</summary>
        public static int PlaceFill(PlaceRule rule, TankProduct product, IReadOnlyList<TerminalUse> uses) => rule == null ? 0 : FillOf(uses, s => rule.Works(s, product));

        static int FillOf(IReadOnlyList<TerminalUse> uses, Func<StockClass, bool> counts)
        {
            double kg = 0, cap = 0, shared = 0;
            foreach (TerminalUse u in uses)
            {
                if (u.Stock == StockClass.None || !counts(u.Stock)) continue;
                kg += u.Kg;
                // Two classes in the same sheds: their room counts once (#1695).
                if (u.SharedCapKg > 0) shared = Math.Max(shared, u.SharedCapKg);
                else cap += u.CapKg;
            }

            cap += shared;

            if (kg <= 0) return 0;
            // Anything at all shows, and over the cap is full.
            return cap <= 0 ? FillSteps : (int)Math.Max(1, Math.Min(FillSteps, Math.Round(kg / cap * FillSteps)));
        }
    }
}
