using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// The shape of a maglev's guideway (issue #1178), after Transrapid (the
    /// Emsland test track, Shanghai): a slim concrete box beam with a T-shaped
    /// top the vehicle wraps round, the long-stator packs under the edges of
    /// the top and the side guidance rails on them. Where the line is
    /// elevated the beam stands on single piers about every 25 to 31 m, one
    /// shared pier with a crosshead under a double line; on the ground it lies
    /// on a low plinth. It banks into curves, up to 12 degrees. Heights are
    /// metres over the formation, the level the track's lanes are laid at;
    /// across, x is to the right of the track's middle.
    /// </summary>
    public static class MaglevGuideway
    {
        /// <summary>Half the width of the beam's top (2.8 m), and the running surface's height over the formation.</summary>
        public const float TopHalfWidth = 1.4f, RunningHeight = 1.3f;

        /// <summary>How deep the T top's lips hang at the edges, and half the box's width just under them.</summary>
        public const float LipDepth = 0.45f, WebHalfWidth = 0.75f;

        /// <summary>Half the box's width at its underside: it narrows downwards.</summary>
        public const float FootHalfWidth = 0.55f;

        /// <summary>The elevated beam's depth, from the running surface to its underside (Transrapid's are 1.5 to 2 m).</summary>
        public const float BeamDepth = 1.8f;

        /// <summary>The stator packs under the lips: from this far out to the lip's edge, and how deep.</summary>
        public const float StatorInner = 0.85f, StatorOuter = 1.3f, StatorDepth = 0.14f;

        /// <summary>The guidance rails on the lips' outer faces: how far they stand out.</summary>
        public const float GuidanceRailThickness = 0.04f;

        /// <summary>Piers never stand further apart than this, metres; about this far is the usual span.</summary>
        public const float MaxPierSpacing = 31f, UsualPierSpacing = 25f;

        /// <summary>Below this much room under the beam no pier is drawn: it rests on its plinth or the ground, metres.</summary>
        public const float MinPierHeight = 1f;

        /// <summary>How high an elevated line's ends are laid by default, metres over the ground (usually 5 to 20 m).</summary>
        public const float DefaultElevation = 10f;

        /// <summary>The usual range of an elevated beam's height over the ground, metres.</summary>
        public const float UsualLowest = 5f, UsualHighest = 20f;

        /// <summary>The steepest the beam banks into a curve (the rules' 12 degrees).</summary>
        public const float MaxBankRadians = (float)(12.0 * Math.PI / 180.0);

        /// <summary>A pier's column: half its depth along the line and half its width across, metres.</summary>
        public const float ColumnHalfAlong = 0.7f, ColumnHalfAcross = 1.0f;

        /// <summary>A double line's crosshead: how deep it is, how far it reaches past each beam's middle, half its depth along the line.</summary>
        public const float CrossheadDepth = 1.2f, CrossheadReach = 1.2f, CrossheadHalfAlong = 0.9f;

        /// <summary>
        /// The beam's outline across the track, up its left side, over the
        /// top and down its right side (clockwise, seen along the track),
        /// x to the right and y over the formation. Elevated, it is a box down
        /// to <see cref="BeamDepth"/> under the running surface; on the ground,
        /// it stands on the formation.
        /// </summary>
        public static (float X, float Y)[] Outline(bool elevated)
        {
            float bottom = elevated ? RunningHeight - BeamDepth : 0f;
            float lip = RunningHeight - LipDepth;
            return new[]
            {
                (-FootHalfWidth, bottom), (-WebHalfWidth, lip), (-TopHalfWidth, lip), (-TopHalfWidth, RunningHeight),
                (TopHalfWidth, RunningHeight), (TopHalfWidth, lip), (WebHalfWidth, lip), (FootHalfWidth, bottom),
            };
        }

        /// <summary>The height of the elevated beam's underside over the formation (negative: below the lanes' level).</summary>
        public static float UndersideHeight => RunningHeight - BeamDepth;

        /// <summary>Piers along a beam this long: never more than <see cref="MaxPierSpacing"/> apart, none on a very short piece.</summary>
        public static int PierCount(float length) => length < UsualPierSpacing * 0.5f ? 0 : Math.Max(1, (int)Math.Ceiling(length / MaxPierSpacing));

        /// <summary>
        /// Where pier <paramref name="i"/> of <paramref name="count"/> stands,
        /// metres along: evenly, half a span in from each end, so where two
        /// pieces of one line meet their piers stand about a span apart.
        /// </summary>
        public static float PierAlong(int i, int count, float length) => count <= 0 ? 0f : (i + 0.5f) * length / count;

        /// <summary>How tall a pier stands from the ground to the beam's underside, or 0 where there is no room for one.</summary>
        public static float PierHeight(float underside, float ground)
        {
            float h = underside - ground;
            return h >= MinPierHeight ? h : 0f;
        }

        /// <summary>
        /// The curvature of a line on the map from its first and second
        /// derivatives: 1 / radius, positive where it turns to the right
        /// (the right of (x, z) is (z, -x)), 0 where it runs straight.
        /// </summary>
        public static float Curvature(float dx, float dz, float ddx, float ddz)
        {
            double len2 = (double)dx * dx + (double)dz * dz;
            if (len2 < 1e-12)
            {
                return 0f;
            }

            return (float)((ddx * (double)dz - ddz * (double)dx) / (len2 * Math.Sqrt(len2)));
        }

        /// <summary>
        /// How far the beam banks where the line curves so (radians, positive:
        /// its right side lower, into a right-hand curve): as much as a train
        /// at <paramref name="speedMs"/> needs, tan a = v² / (g r), at most
        /// <see cref="MaxBankRadians"/>.
        /// </summary>
        public static float BankRadians(float curvature, float speedMs)
        {
            if (curvature == 0f || speedMs <= 0f)
            {
                return 0f;
            }

            double a = Math.Atan(speedMs * (double)speedMs * Math.Abs(curvature) / 9.81);
            return (float)(Math.Min(a, MaxBankRadians) * Math.Sign(curvature));
        }

        /// <summary>
        /// A point of the outline turned by the bank about the middle of the
        /// running surface: with a positive bank the right side goes down.
        /// </summary>
        public static void Bank(float x, float y, float bank, out float bx, out float by)
        {
            if (bank == 0f)
            {
                bx = x;
                by = y;
                return;
            }

            float c = (float)Math.Cos(bank), s = (float)Math.Sin(bank), h = y - RunningHeight;
            bx = x * c + h * s;
            by = RunningHeight - x * s + h * c;
        }

        // ------------------------------------------------------------ the trough (#1178)

        /// <summary>
        /// A trough guideway, after Japan's superconducting maglev (the Yamanashi line and the
        /// Chūō Shinkansen): a U-shaped concrete channel whose two side walls carry the
        /// levitation, guidance and propulsion coils, the train floating between them. Its
        /// floor is at <see cref="RunningHeight"/>, as the beam's running surface, so piers,
        /// decks and trains stand as they do for the beam. Half the width between the walls'
        /// inner faces and over their outer faces, metres.
        /// </summary>
        public const float TroughInnerHalfWidth = 1.75f, TroughOuterHalfWidth = 2.1f;

        /// <summary>How far the side walls rise over the trough's floor, metres.</summary>
        public const float TroughWallRise = 1.1f;

        /// <summary>The coil panels on the walls' inner faces: from this far over the floor to that far, and how far they stand off the wall, metres.</summary>
        public const float CoilLow = 0.25f, CoilHigh = 0.95f, CoilThickness = 0.03f;

        /// <summary>The top of the trough's walls over the formation.</summary>
        public static float TroughWallTop => RunningHeight + TroughWallRise;

        /// <summary>
        /// The trough's outline across the track, as <see cref="Outline"/>: up the left wall's
        /// outer face, over its top, down its inner face, across the floor, up the right wall's
        /// inner face, over its top and down its outer face. Elevated, a U-shaped box beam down
        /// to <see cref="BeamDepth"/> under the floor; on the ground, standing on the formation.
        /// </summary>
        public static (float X, float Y)[] TroughOutline(bool elevated)
        {
            float bottom = elevated ? RunningHeight - BeamDepth : 0f, top = TroughWallTop;
            return new[]
            {
                (-TroughOuterHalfWidth, bottom), (-TroughOuterHalfWidth, top), (-TroughInnerHalfWidth, top), (-TroughInnerHalfWidth, RunningHeight),
                (TroughInnerHalfWidth, RunningHeight), (TroughInnerHalfWidth, top), (TroughOuterHalfWidth, top), (TroughOuterHalfWidth, bottom),
            };
        }

        /// <summary>
        /// The coil panels on one wall's inner face (<paramref name="side"/> -1 left, 1 right),
        /// an open outline facing into the trough, as <see cref="Outline"/> runs.
        /// </summary>
        public static (float X, float Y)[] CoilPanel(int side)
        {
            float x = side * (TroughInnerHalfWidth - CoilThickness);
            return side < 0
                ? new[] { (x, RunningHeight + CoilHigh), (x, RunningHeight + CoilLow) }
                : new[] { (x, RunningHeight + CoilLow), (x, RunningHeight + CoilHigh) };
        }

        /// <summary>Half the guideway's width at its widest: the beam's T top or the trough's walls, metres.</summary>
        public static float HalfWidth(bool trough) => trough ? TroughOuterHalfWidth : TopHalfWidth;

        // ------------------------------------------------------------ platforms (#1178)

        /// <summary>
        /// A maglev car's floor over the track's line, where trains stand (the formation is
        /// <see cref="FormationOverLine"/> above it), and where the game lays a maglev station's
        /// platforms: just over the running surface (the cars' models are built to it,
        /// Tools/assets/country_vehicles.py MAGLEV_FLOOR), not a railway platform's height.
        /// </summary>
        public const float CarFloorHeight = 1.7f;

        /// <summary>How far the formation (the guideway's base) lies over the track's line, metres (the road meshes' asphalt level).</summary>
        public const float FormationOverLine = 0.25f;

        /// <summary>
        /// How much higher a platform stands beside maglev track than beside a railway's, metres:
        /// a railway platform's top is <paramref name="railPlatformTop"/> over the track's line.
        /// </summary>
        public static float PlatformLift(float railPlatformTop) => Math.Max(0f, CarFloorHeight - railPlatformTop);

        /// <summary>
        /// How far a platform's edge stands from a maglev track's middle, metres: clear of a
        /// T-beam train's skirts (a 3.7 m car wrapped round it) or of the trough's walls.
        /// </summary>
        public static float PlatformEdgeOffset(bool trough) => trough ? TroughOuterHalfWidth + 0.05f : 1.95f;

        // ------------------------------------------------------------ levels of detail (#1178)

        /// <summary>
        /// Far off, each beam is drawn as one plain box (<see cref="CoarseOutline"/>) swept in
        /// steps this long, metres, without its stators, guidance rails, joints, coils or drives.
        /// </summary>
        public const float CoarseStep = 12f;

        /// <summary>
        /// A beam or trough as one box across, for the far level of detail: as wide as its widest
        /// part, from its underside (or the formation, on the ground) to its running surface or
        /// the trough's walls.
        /// </summary>
        public static (float X, float Y)[] CoarseOutline(bool elevated, bool trough)
        {
            float bottom = elevated ? RunningHeight - BeamDepth : 0f, top = trough ? TroughWallTop : RunningHeight, w = HalfWidth(trough);
            return new[] { (-w, bottom), (-w, top), (w, top), (w, bottom) };
        }

        // ------------------------------------------------------------ switches and ends

        /// <summary>Two tracks through a junction whose ends come this close (metres, on the map) leave or meet at one switch.</summary>
        public const float SwitchEndMetres = 1.5f;

        /// <summary>
        /// A switch's beam is steel, not concrete, and stands on drives that
        /// bend it sideways: this many along it (Transrapid's 78 to 148 m
        /// switches stand on six to ten), at least <see cref="MinSwitchDrives"/>.
        /// </summary>
        public const float SwitchDriveSpacing = 15f;

        public const int MinSwitchDrives = 2;

        /// <summary>A drive: half its length along the beam and half its width across, and how tall where it stands on the ground beside the beam, metres.</summary>
        public const float DriveHalfAlong = 0.8f, DriveHalfAcross = 0.9f, DriveHeight = 0.6f;

        /// <summary>
        /// A dead end's closed end block (instead of a buffer stop): how long
        /// it is along the beam, how far it stands over the running surface,
        /// and how far past each side of the beam's top it reaches, metres.
        /// </summary>
        public const float EndBlockLength = 3f, EndBlockRise = 0.9f, EndBlockOverhang = 0.15f;

        /// <summary>One beam through a junction (<see cref="BeamsThrough"/>): which track it follows and whether it is a switch's bending beam.</summary>
        public struct ThroughBeam
        {
            public int Track;
            public bool Switch;
        }

        /// <summary>
        /// The beams drawn through a junction of guideway (issue #1178). A
        /// maglev switch is one long steel beam that bends to line up with one
        /// route or the other, not two beams lying over each other: of the
        /// tracks that leave or meet at the same end (within
        /// <see cref="SwitchEndMetres"/>), only the first is drawn, the
        /// straight road before the diverging one, as the switch's beam in its
        /// rest position. A crossover is then two switch beams, one on each
        /// track. A track run both ways (a lane each way) is drawn once
        /// (<see cref="SleeperLayout.Distinct"/>). Tracks that only cross, or
        /// run side by side, are each drawn whole.
        /// </summary>
        public static List<ThroughBeam> BeamsThrough(IReadOnlyList<SleeperTrack> tracks)
        {
            var beams = new List<ThroughBeam>();
            if (tracks == null)
            {
                return beams;
            }

            foreach (int i in SleeperLayout.Distinct(tracks))
            {
                IReadOnlyList<Vector3> path = tracks[i].Path;
                bool shares = false;
                for (int b = 0; b < beams.Count; b++)
                {
                    if (!ShareAnEnd(path, tracks[beams[b].Track].Path)) continue;
                    // The other road of a switch the beam already drawn bends to (a crossover's road: of both).
                    ThroughBeam kept = beams[b];
                    kept.Switch = true;
                    beams[b] = kept;
                    shares = true;
                }

                if (!shares) beams.Add(new ThroughBeam { Track = i });
            }

            return beams;
        }

        /// <summary>How many drives a switch's beam this long stands on, evenly along it.</summary>
        public static int SwitchDrives(float length) => Math.Max(MinSwitchDrives, (int)Math.Round(length / SwitchDriveSpacing));

        /// <summary>Where drive <paramref name="i"/> of <paramref name="count"/> stands, metres along the switch's beam: evenly, half a step in from each end.</summary>
        public static float DriveAlong(int i, int count, float length) => count <= 0 ? 0f : (i + 0.5f) * length / count;

        static bool ShareAnEnd(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b)
        {
            if (a == null || b == null || a.Count < 2 || b.Count < 2)
            {
                return false;
            }

            Vector3[] ends = { a[0], a[a.Count - 1] };
            Vector3[] others = { b[0], b[b.Count - 1] };
            foreach (Vector3 p in ends)
            {
                foreach (Vector3 q in others)
                {
                    float dx = p.X - q.X, dz = p.Z - q.Z;
                    if (dx * dx + dz * dz < SwitchEndMetres * SwitchEndMetres) return true;
                }
            }

            return false;
        }
    }
}
