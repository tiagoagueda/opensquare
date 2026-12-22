using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// A runway part's own data beyond its two ends (issue #1419; docs/AVIATION.md
    /// "Several runways"): what it is used for, kept in <see cref="Value"/> (0:
    /// mixed, so every runway of an older save is mixed), and the heights of its
    /// two ends once surveyed, kept in <see cref="SizeX"/> and <see cref="SizeZ"/>
    /// (a runway has no footprint) and marked by <see cref="RunwayHeights"/>. The
    /// airport's first runway takes its heights from <see cref="Airport.Runway"/>,
    /// so only the runways added later need them. No change to the plan's format.
    /// </summary>
    public sealed partial class AirportPart
    {
        /// <summary>Flag: a runway whose end heights are in <see cref="SizeX"/> (end A) and <see cref="SizeZ"/> (end B).</summary>
        public const byte RunwayHeights = 128;

        /// <summary>A runway's use (mixed for any other part).</summary>
        public RunwayUse Use
        {
            get => Kind == AirportPartKind.Runway && Value >= 0 && Value <= (int)RunwayUse.Departures ? (RunwayUse)Value : RunwayUse.Mixed;
            set
            {
                if (Kind == AirportPartKind.Runway) Value = (int)value;
            }
        }

        /// <summary>Sets a runway's surveyed end heights (world Y).</summary>
        public void SetRunwayHeights(float elevationA, float elevationB)
        {
            SizeX = elevationA;
            SizeZ = elevationB;
            Set(RunwayHeights, true);
        }

        /// <summary>
        /// The runway as a runway on the map (<see cref="AirportRunway"/>): its
        /// two points' middle, heading from the first to the second and length,
        /// its letter's width (or its own), and its surveyed heights, else
        /// <paramref name="elevation"/> at both ends. Null for a part that is no
        /// runway or has not two points.
        /// </summary>
        public AirportRunway? RunwayGeometry(float elevation)
        {
            if (Kind != AirportPartKind.Runway || Points.Count < 2) return null;
            (float ax, float az) = Points[0];
            (float bx, float bz) = Points[1];
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!(length > 1f)) return null;
            float heading = (float)(Math.Atan2(dx, dz) * 180 / Math.PI);
            bool surveyed = Has(RunwayHeights);
            return new AirportRunway((ax + bx) * 0.5f, (az + bz) * 0.5f, heading, length, AirportPartCatalog.WidthOf(this, AerodromeCode.NumberOfLength(length)),
                surveyed ? SizeX : elevation, surveyed ? SizeZ : elevation);
        }
    }

    /// <summary>
    /// One end of a runway of an airport of parts (issue #1419): the runway's
    /// part id, which end (0: A, 1: B), where its threshold is on the centre line,
    /// the heading planes land and take off on from it, its designator (with L,
    /// C or R among parallels, <see cref="RunwayLayout.Designators"/>) and its
    /// approach. The one place a runway end's data lives, for the flights, the
    /// checks and the tools: what the approach categories and navaids of the
    /// air traffic control (#1418) add per end belongs here too. Worked out from
    /// the plan (<see cref="AirportLayout.RunwayEnds"/>), never saved itself.
    /// </summary>
    public readonly struct RunwayEnd
    {
        public readonly int PartId;

        /// <summary>0: end A, 1: end B.</summary>
        public readonly int End;

        /// <summary>The threshold, map metres.</summary>
        public readonly float X, Z;

        /// <summary>The heading of a landing or take-off from this end, degrees.</summary>
        public readonly float HeadingDeg;

        /// <summary>"09", "27R".</summary>
        public readonly string Designator;

        public readonly ApproachKind Approach;

        public RunwayEnd(int partId, int end, float x, float z, float headingDeg, string designator, ApproachKind approach)
        {
            PartId = partId;
            End = end;
            X = x;
            Z = z;
            HeadingDeg = headingDeg;
            Designator = designator ?? string.Empty;
            Approach = approach;
        }

        public override string ToString() => Designator;
    }
}
