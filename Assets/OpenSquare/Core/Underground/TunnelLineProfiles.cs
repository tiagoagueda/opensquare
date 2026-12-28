using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Underground
{
    /// <summary>What a canal tunnel is sized for: the largest boat it takes.</summary>
    public struct CanalBoatSize
    {
        /// <summary>The boat's width, its depth below the water and its height above it, metres.</summary>
        public float Beam, Draught, AirDraught;

        public CanalBoatSize(float beam, float draught, float airDraught)
        {
            Beam = beam;
            Draught = draught;
            AirDraught = airDraught;
        }
    }

    /// <summary>
    /// Bore sizes of the lines that are neither roads nor railways (#1679): monorails, funiculars, foot and
    /// cycle tunnels, canals. Metres; heights are above the running surface: a monorail's beam top (the rail
    /// in the beam for a suspended line), a funicular's rails, a path's paving, a canal's water. The line
    /// runs down the middle of its bore. The walls come from <see cref="TunnelProfiles"/>, thinner for the
    /// small boxes of foot tunnels.
    /// </summary>
    public static class TunnelLineProfiles
    {
        // ---- foot and cycle ------------------------------------------------
        // CD 143 (UK, 2021), tables E/4.9, E/4.11 and E/4.12: subways shorter than 23 m 2.3 m high for people on foot and
        // 2.4 m with cyclists, longer ones 2.6 and 2.7 m; at least 2.3 m wide, 3.0 m where shared (4.0 m wanted), and
        // 0.5 m between a cycle lane and the wall.

        /// <summary>From this length a foot or cycle tunnel is higher.</summary>
        public const float LongPathFrom = 23f;
        public const float FootHeight = 2.3f, LongFootHeight = 2.6f, CycleHeight = 2.4f, LongCycleHeight = 2.7f;
        public const float FootLeastWidth = 2.3f, SharedLeastWidth = 3f, CycleWallGap = 0.5f;

        /// <summary>Lamps and signs under the roof (estimate: slim fittings), the paving's bed, and the walls of a precast box this wide (estimate).</summary>
        public const float PathFittings = 0.15f, PathBed = 0.2f, PathWall = 0.35f;

        /// <summary>Least ground over a path's box: a road's surfacing and base (estimate). Other tunnels keep the general 2 m.</summary>
        public const float PathCover = 0.6f;

        /// <summary>
        /// A foot, cycle or shared tunnel: the walkway's and the cycle lanes' widths as laid outside, never less than the
        /// guide's; 0 for the one it has not got.
        /// </summary>
        public static TunnelSection Path(float walkWidth, float cycleWidth, TunnelShape shape, float length, TunnelRules rules = null)
        {
            bool cycles = cycleWidth > 0f, walks = walkWidth > 0f;
            bool isLong = length >= LongPathFrom;
            float height = (cycles ? (isLong ? LongCycleHeight : CycleHeight) : isLong ? LongFootHeight : FootHeight) + PathFittings;
            float width = Math.Max(cycles && walks ? SharedLeastWidth : FootLeastWidth, walkWidth + cycleWidth + (cycles ? (walks ? 1f : 2f) * CycleWallGap : 0f));
            float half = width * 0.5f;
            TunnelSection s = TunnelProfiles.Build(shape, new List<(float x, float y)> { (half, height), (half, -PathBed) }, 0f, rules ?? TunnelRules.Current);
            s.PerBore = 1;
            return shape == TunnelShape.Box ? Walled(s, PathWall) : s;
        }

        // ---- funicular -----------------------------------------------------
        // One reference: the glacier funicular at Kaprun ran in a bore 3.6 m across, with narrow cars and a narrow stair beside
        // them. The clearances and the stairs here are estimates.

        /// <summary>A hill funicular's car as the game draws it, over the rails.</summary>
        public const float FunicularCarWidth = 2.6f, FunicularCarHeight = 3.2f;
        const float FunicularSway = 0.2f, FunicularRoofGap = 0.35f, FunicularBed = 0.6f;

        /// <summary>The stairs beside the track, and the headroom over them.</summary>
        public const float FunicularStairs = 0.7f, FunicularStairsHeadroom = 2f;

        /// <summary>A funicular's bore: one car and the stairs, or <paramref name="passing"/> two cars side by side, <paramref name="trackSpacing"/> apart.</summary>
        public static TunnelSection Funicular(float carWidth, float carHeight, TunnelShape shape, bool passing = false, float trackSpacing = 0f, TunnelRules rules = null)
        {
            float spacing = passing ? Math.Max(trackSpacing, carWidth + 2f * FunicularSway) : 0f;
            float half = spacing * 0.5f + carWidth * 0.5f + FunicularSway;
            float stairs = half + FunicularStairs;
            TunnelSection s = TunnelProfiles.Build(shape, new List<(float x, float y)>
            {
                (half - 0.3f, carHeight + FunicularRoofGap),
                (half, carHeight * 0.7f),
                (half, -FunicularBed),
                (stairs, FunicularStairsHeadroom),
                (stairs, 0f),
            }, 0f, rules ?? TunnelRules.Current);
            s.PerBore = passing ? 2 : 1;
            return s;
        }

        // ---- monorail ------------------------------------------------------
        // Reference: the Tokyo monorail's tube under the Ebitori river at Haneda (ITA case 60), one box for two beams, 10.95 m
        // wide and 7.4 m high. The cars' and beams' own sizes are estimates after large straddle trains; suspended cars hang
        // 4.5 m below the rail as the game draws them, with room to swing.

        const float StraddleCarWidth = 3f, StraddleRoof = 4f, StraddleSkirt = 1.2f, StraddleBeamDepth = 1.5f, StraddleBeamFoot = 0.5f;
        const float SuspendedCarWidth = 2.6f, SuspendedBeamTop = 1.5f, SuspendedFloor = 4.5f, SuspendedUnder = 0.5f, SuspendedSwing = 0.35f;
        const float MonorailGap = 0.15f;

        /// <summary>The wider of the two kinds of monorail car, metres.</summary>
        public const float MonorailCarWidth = StraddleCarWidth;

        /// <summary>The escape walkway beside the train, at its floor.</summary>
        public const float MonorailWalkway = 0.8f;

        /// <summary>That walkway's height over the running surface of a suspended monorail, whose cars hang below it.</summary>
        public const float SuspendedWalkway = -SuspendedFloor;

        /// <summary>A monorail's tunnel: both beams in one bore <paramref name="beamGauge"/> apart, or a bore each.</summary>
        public static TunnelSection Monorail(bool suspended, float beamGauge, TunnelShape shape, TunnelLayout layout, DigClass ground, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            bool twin = layout == TunnelLayout.TwinBore;
            float offset = twin ? 0f : beamGauge * 0.5f;
            var points = new List<(float x, float y)>();
            if (suspended)
            {
                float side = offset + SuspendedCarWidth * 0.5f + SuspendedSwing;
                points.Add((offset + 1f, SuspendedBeamTop + MonorailGap));
                points.Add((side, -1f));
                points.Add((side, -SuspendedFloor - SuspendedUnder));
                points.Add((side + MonorailWalkway, -SuspendedFloor + rules.WalkwayHeadroom));
                points.Add((side + MonorailWalkway, -SuspendedFloor));
            }
            else
            {
                float side = offset + StraddleCarWidth * 0.5f + MonorailGap;
                points.Add((side - 0.4f, StraddleRoof + MonorailGap));
                points.Add((side, StraddleRoof * 0.7f));
                points.Add((side, -StraddleSkirt));
                points.Add((offset + 0.6f, -StraddleBeamDepth - StraddleBeamFoot));
                points.Add((side + MonorailWalkway, rules.WalkwayHeadroom));
                points.Add((side + MonorailWalkway, 0f));
            }

            TunnelSection s = TunnelProfiles.Build(shape, points, 0f, rules);
            s.PerBore = twin ? 1 : 2;
            return TunnelProfiles.Twin(s, twin ? 2 : 1, ground, rules);
        }

        /// <summary>Headroom over a station's platforms below ground, metres (an estimate: three metres and the lamps and signs).</summary>
        public const float MonorailStationHeadroom = 3.5f;

        /// <summary>A monorail's platforms over the running surface: at the floor of a car on its beam, or of one that hangs.</summary>
        public static float MonorailPlatform(bool suspended) => suspended ? -SuspendedFloor : StraddleFloor;

        const float StraddleFloor = 0.75f;

        /// <summary>
        /// A monorail station below ground (#1679): both beams and a platform outside each, <paramref name="width"/> from wall
        /// to wall; a concrete box, or in rock a cavern under a flat arch, whatever digs the tunnels either side.
        /// </summary>
        public static TunnelSection MonorailStation(bool suspended, float beamGauge, float width, TunnelShape shape, TunnelRules rules = null)
        {
            float half = width * 0.5f, offset = beamGauge * 0.5f, floor = MonorailPlatform(suspended);
            var points = new List<(float x, float y)>
            {
                (offset + 1.2f, (suspended ? SuspendedBeamTop : StraddleRoof) + MonorailGap),
                (half, floor + MonorailStationHeadroom),
                (half, floor),
                (offset + 0.6f, suspended ? -SuspendedFloor - SuspendedUnder : -StraddleBeamDepth - StraddleBeamFoot),
            };
            TunnelSection s = TunnelProfiles.Build(shape == TunnelShape.Box ? TunnelShape.Box : TunnelShape.FlatArch, points, 0f, rules ?? TunnelRules.Current);
            s.PerBore = 2;
            return s;
        }

        // ---- canal ---------------------------------------------------------
        // References: Standedge (one way, boats to 2.08 m wide and 1.88 m high, no towpath); Blisworth (4.6 m wide, two narrow
        // boats pass); Rove (22 m wide for two-way working, its first plan of 18 m one way). Boat sizes: narrow boats and the
        // European waterway classes (CEMT 1992).

        /// <summary>The boats a canal tunnel can be made for, smallest first; <see cref="CanalBoatNames"/> names them.</summary>
        public static readonly CanalBoatSize[] CanalBoats =
        {
            new CanalBoatSize(2.1f, 0.9f, 1.9f),     // narrow boat
            new CanalBoatSize(5.05f, 2.2f, 4f),      // CEMT I
            new CanalBoatSize(6.6f, 2.5f, 5f),       // CEMT II
            new CanalBoatSize(8.2f, 2.5f, 5f),       // CEMT III
            new CanalBoatSize(9.5f, 2.5f, 5.25f),    // CEMT IV
            new CanalBoatSize(11.4f, 2.8f, 7f),      // CEMT Va
        };

        /// <summary>The names of <see cref="CanalBoats"/> in commands: the waterway class, or narrow boats.</summary>
        public static readonly string[] CanalBoatNames = { "narrow", "1", "2", "3", "4", "5" };

        public const float OneWayBeams = 1.3f, TwoWayBeams = 2.3f, LeastSideGap = 0.25f;

        /// <summary>The towpath: wide enough to walk or lead a horse, over the water by this much.</summary>
        public const float TowpathWidth = 1.5f, TowpathAbove = 0.4f;

        /// <summary>Between a boat and the roof, and under its keel.</summary>
        public const float CanalAirGap = 0.5f, CanalKeelGap = 0.3f;

        /// <summary>Width of the water in a canal tunnel for this boat, one way at a time or two.</summary>
        public static float CanalWaterWidth(in CanalBoatSize boat, bool twoWay) =>
            Math.Max(boat.Beam * (twoWay ? TwoWayBeams : OneWayBeams), boat.Beam * (twoWay ? 2f : 1f) + (twoWay ? 3f : 2f) * LeastSideGap);

        /// <summary>Depth of the water in it.</summary>
        public static float CanalDepth(in CanalBoatSize boat) => boat.Draught + Math.Max(CanalKeelGap, boat.Draught * 0.1f);

        /// <summary>A canal tunnel's bore; a towpath widens it on both sides alike, so the water keeps to the line.</summary>
        public static TunnelSection Canal(in CanalBoatSize boat, bool twoWay, bool towpath, TunnelShape shape, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            float water = CanalWaterWidth(boat, twoWay) * 0.5f, roof = boat.AirDraught + CanalAirGap;
            var points = new List<(float x, float y)>
            {
                ((twoWay ? water : boat.Beam * 0.5f) * 0.85f, roof),
                (water, roof * 0.5f),
                (water, -CanalDepth(boat)),
            };
            if (towpath)
            {
                points.Add((water + TowpathWidth, TowpathAbove + rules.WalkwayHeadroom));
                points.Add((water + TowpathWidth, TowpathAbove));
            }

            TunnelSection s = TunnelProfiles.Build(shape, points, 0f, rules);
            s.PerBore = twoWay ? 2 : 1;
            return s;
        }

        /// <summary>A box with walls, roof and floor this thick instead of the usual ones.</summary>
        static TunnelSection Walled(TunnelSection s, float wall)
        {
            s.Lining = wall;
            s.OuterWidth = s.InnerWidth + 2f * wall;
            s.OuterHeight = s.InnerHeight + 2f * wall;
            return s;
        }
    }
}
