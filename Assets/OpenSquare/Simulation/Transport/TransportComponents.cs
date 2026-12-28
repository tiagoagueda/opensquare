using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Singleton for car parks, depots, stops and bus lines as a whole.
    /// <see cref="Version"/> changes on every edit, so traffic knows to
    /// rebuild the parking supply and the bus runs.
    /// </summary>
    public struct TransportNetworks : IComponentData
    {
        public uint Version;

        /// <summary>Number the next bus line gets (1, 2, 3...).</summary>
        public int NextLineNumber;
    }

    /// <summary>A placed car park, bus or tram depot, or stop.</summary>
    public struct TransportFacility : IComponentData
    {
        /// <summary>Type id from <see cref="TransportCatalog"/>.</summary>
        public FixedString64Bytes Type;

        /// <summary>Centre of the footprint, on the ground.</summary>
        public float3 Position;

        /// <summary>Rotation about the vertical, radians; the front (the entrance) faces the rotated +Z.</summary>
        public float Yaw;

        /// <summary>Car parks: levels as built (basement levels for an underground car park).</summary>
        public byte Levels;

        /// <summary>What it cost to build, cents (0 when the editor placed it).</summary>
        public long CostCents;

        public readonly float2 Forward => new float2(math.sin(Yaw), math.cos(Yaw));

        /// <summary>The footprint on the map.</summary>
        public readonly Rect2 Footprint(TransportFacilityType type) =>
            new Rect2(Position.xz, Forward, new float2(type.Width, type.Depth) * 0.5f);

        /// <summary>Where vehicles and people go in and out: the middle of the front edge.</summary>
        public readonly float2 Entrance(TransportFacilityType type) => Position.xz + Forward * (type.Depth * 0.5f);

        /// <summary>Freight yards (#208): where lorries go in and out, the middle of the back edge (the front faces the railway).</summary>
        public readonly float2 LorryGate(TransportFacilityType type) => Position.xz - Forward * (type.Depth * 0.5f);
    }

    /// <summary>
    /// A freight yard's own train (#919, <see cref="Core.Transit.FreightTrains"/>):
    /// the full asset ids of the freight locomotive and of the wagons it hauls.
    /// A yard without it sends out the container train (<see cref="Core.Transit.RailFreight.Train"/>).
    /// Set by <c>SetFreightYardTrainCommand</c>, saved with the facilities.
    /// </summary>
    public struct FreightYardTrain : IComponentData
    {
        public FixedString512Bytes Locomotive;
        public FixedString512Bytes Wagons;
    }

    /// <summary>
    /// The gauge and power a freight yard's trains work on, as the player set
    /// them on its card (#919). A yard without it takes the track nearest it
    /// (<c>TransportSystem.TrackAt</c>). They limit the trains it may send out.
    /// Set by <c>SetFreightYardTrackCommand</c>, saved with the facilities.
    /// </summary>
    public struct FreightYardTrack : IComponentData
    {
        public int GaugeMm;
        public bool Wired;
        public bool ThirdRail;

        public Core.Transit.YardTrack Track => new Core.Transit.YardTrack(GaugeMm, Wired, ThirdRail);
    }

    /// <summary>
    /// A line of buses, trolleybuses or trams (its vehicle type decides; a
    /// tram line starts from a tram depot): vehicles leave a depot and run through its stops in order,
    /// either round and round (<see cref="LineShape.Loop"/>, the default:
    /// from the last stop back to the first) or out and back
    /// (<see cref="LineShape.TwoWay"/>: through the stops, then back through
    /// them in reverse). The player sets how many buses run, the timetable,
    /// the bus type and who operates it; see docs/TRANSIT.md.
    /// </summary>
    public struct BusLine : IComponentData
    {
        /// <summary>Shown to the player: line 1, line 2...</summary>
        public int Number;

        public Entity Depot;

        /// <summary>Buses the line runs, at most what its depot has free.</summary>
        public int Buses;

        /// <summary>A <see cref="LineShape"/>.</summary>
        public byte Shape;

        /// <summary><see cref="TransitVehicleType.Id"/>; empty means the city bus.</summary>
        public FixedString32Bytes VehicleType;

        /// <summary><see cref="TransitOperator.Id"/>; empty means the rules' default for buses.</summary>
        public FixedString32Bytes Operator;

        /// <summary>
        /// The timetable: minutes between buses in the weekday peaks (7-10,
        /// 16-20) and at other times (6 to midnight, and all weekend). Both 0:
        /// the standard urban timetable (<see cref="Timetable.UrbanDefault"/>).
        /// </summary>
        public ushort PeakMinutes;
        public ushort OffPeakMinutes;

        /// <summary>
        /// The colour the player chose, 0xRRGGBB; 0 for none, when the line
        /// takes its number's (<see cref="LineColours"/>).
        /// </summary>
        public int Colour;

        /// <summary>
        /// Lines that leave the map: coaches by a road (issue #185), commuter,
        /// intercity and high-speed trains by a railway (#211). Where on the map
        /// edge (the road or railway end nearest it, within <see cref="CoachLinks.SnapMetres"/>)
        /// and how many km beyond it the town at the other end is. 0 km: the
        /// line stays in town. See <see cref="OutsideLinks"/>.
        /// </summary>
        public float2 OutsideAt;
        public ushort OutsideKm;

        /// <summary>
        /// The other end of a train line with both ends beyond the map (#1414, <see cref="Core.Transit.ThroughLines"/>):
        /// where it comes in, and how many km beyond that the town there is. 0 km: every other line. Such a line has no
        /// <see cref="Depot"/> (its trains are kept beyond the map) and may have no stops.
        /// </summary>
        public float2 NearAt;
        public ushort NearKm;

        /// <summary>
        /// Train lines: the top speed the player set for its trains, km/h (#1002,
        /// <see cref="Core.Rail.RailSpeedLimits.TopSpeed"/>), below what they can do;
        /// 0 for none, when they run as fast as they and the track allow.
        /// </summary>
        public ushort TopSpeedKmh;

        /// <summary>
        /// Whether the player turned headway holding off for the line (#718,
        /// <see cref="Core.Transit.HeadwayBalancing"/>): 0, the default for new lines
        /// and for every line of an older save, holds a vehicle close behind another;
        /// 1 lets each run on its own.
        /// </summary>
        public byte HoldingOff;

        /// <summary>Whether its vehicles are held to spread out (#718): <see cref="HoldingOff"/> is not set.</summary>
        public readonly bool HoldsHeadways => HoldingOff == 0;

        /// <summary>Whether the line runs out of the map through an external connection.</summary>
        public readonly bool LeavesMap => OutsideKm > 0;

        /// <summary>Whether both its ends are beyond the map (#1414).</summary>
        public readonly bool IsThrough => LeavesMap && NearKm > 0;

        /// <summary>The line's colour on the map and in the lines panel, 0xRRGGBB.</summary>
        public readonly int ColourRgb => LineColours.Of(Colour, Number);

        public readonly string VehicleTypeId => VehicleType.IsEmpty ? "bus.city" : VehicleType.ToString();

        public readonly string OperatorId => Operator.IsEmpty ? TransitRules.Current.DefaultOperatorFor(Mode).Id : Operator.ToString();

        /// <summary>Bus, trolleybus or tram, from the vehicle type.</summary>
        public readonly TransitMode Mode => TransitVehicleCatalog.Type(VehicleTypeId)?.Mode ?? TransitMode.Bus;

        /// <summary>The line's timetable.</summary>
        public readonly Timetable MakeTimetable()
        {
            if (PeakMinutes == 0 && OffPeakMinutes == 0)
            {
                return Timetable.UrbanDefault();
            }

            int peak = (PeakMinutes > 0 ? PeakMinutes : OffPeakMinutes) * 60;
            int off = (OffPeakMinutes > 0 ? OffPeakMinutes : PeakMinutes) * 60;
            var t = new Timetable();
            t.SetPeriods(ServiceDay.Weekday, new[]
            {
                new ServicePeriod(6 * 60, 7 * 60, off),
                new ServicePeriod(7 * 60, 10 * 60, peak),
                new ServicePeriod(10 * 60, 16 * 60, off),
                new ServicePeriod(16 * 60, 20 * 60, peak),
                new ServicePeriod(20 * 60, 24 * 60, off),
            });
            t.SetPeriods(ServiceDay.Saturday, new[] { new ServicePeriod(6 * 60, 24 * 60, off) });
            t.SetPeriods(ServiceDay.Sunday, new[] { new ServicePeriod(6 * 60, 24 * 60, off) });
            return t;
        }
    }

    /// <summary>
    /// A line's own timetable, one element per service period (see
    /// <see cref="ServicePeriod"/>), set in the lines panel. A line with none
    /// uses <see cref="BusLine.PeakMinutes"/> and <see cref="BusLine.OffPeakMinutes"/>
    /// (or the standard timetable); with any, days without periods have no service.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct BusLinePeriod : IBufferElementData
    {
        /// <summary>A <see cref="ServiceDay"/>.</summary>
        public byte Day;

        /// <summary>Clock-face departures (<see cref="TimetableKind.ClockFace"/>) rather than a headway; the same on every element.</summary>
        public bool ClockFace;

        public ushort StartMinute;
        public ushort EndMinute;
        public int HeadwaySeconds;

        /// <summary>
        /// A line's timetable from its periods, or null when it has none, or
        /// when they do not make a timetable (issue #1055: overlapping periods
        /// from an older build, which the line then runs as standard rather
        /// than stopping the transport system on every tick).
        /// </summary>
        public static Timetable ToTimetable(DynamicBuffer<BusLinePeriod> periods)
        {
            if (periods.Length == 0)
            {
                return null;
            }

            var byDay = new[] { new System.Collections.Generic.List<ServicePeriod>(), new System.Collections.Generic.List<ServicePeriod>(), new System.Collections.Generic.List<ServicePeriod>() };
            var t = new Timetable();
            foreach (BusLinePeriod p in periods)
            {
                if (p.Day < 3)
                {
                    byDay[p.Day].Add(new ServicePeriod(p.StartMinute, p.EndMinute, p.HeadwaySeconds));
                }

                if (p.ClockFace)
                {
                    t.Kind = TimetableKind.ClockFace;
                }
            }

            try
            {
                for (int d = 0; d < 3; d++)
                {
                    t.SetPeriods((ServiceDay)d, byDay[d]);
                }
            }
            catch (System.ArgumentException)
            {
                return null;
            }

            return t;
        }

        /// <summary>Writes a timetable into a line's periods (empty for null).</summary>
        public static void Write(DynamicBuffer<BusLinePeriod> periods, Timetable t)
        {
            periods.Clear();
            if (t == null)
            {
                return;
            }

            for (int d = 0; d < 3; d++)
            {
                foreach (ServicePeriod p in t.Periods((ServiceDay)d))
                {
                    periods.Add(new BusLinePeriod
                    {
                        Day = (byte)d, ClockFace = t.Kind == TimetableKind.ClockFace,
                        StartMinute = (ushort)p.StartMinute, EndMinute = (ushort)p.EndMinute, HeadwaySeconds = p.HeadwaySeconds,
                    });
                }
            }

            // A timetable with no service at all still needs one element to say so.
            if (periods.Length == 0)
            {
                periods.Add(new BusLinePeriod { Day = 255 });
            }
        }
    }

    /// <summary>The stops of a <see cref="BusLine"/>, in order.</summary>
    [InternalBufferCapacity(8)]
    public struct BusLineStop : IBufferElementData
    {
        public Entity Stop;
    }

    /// <summary>Which of a <see cref="LineCall"/>'s platforms the player pinned (A1). Saved as a byte: append only.</summary>
    [System.Flags]
    public enum LineCallFlags : byte
    {
        None = 0,
        /// <summary>The player chose <see cref="LineCall.Platform"/>: the game keeps it even where it refuses (the line says why).</summary>
        Pinned = 1,
        /// <summary>The player chose <see cref="LineCall.PlatformBack"/>.</summary>
        PinnedBack = 2,
    }

    /// <summary>
    /// The platform a <see cref="BusLine"/> calls at at each of its stops (#1392, plan P6), beside <see cref="BusLineStop"/>
    /// and in the same order (each names its stop): a call still names a station (or an old station's facility), and this says which of its
    /// drawn platforms the trains stand at. The game picks a free one that fits the train and lies on the route, and
    /// keeps it; the player may pin another (A1). <see cref="Platform"/> serves the way there and the termini,
    /// <see cref="PlatformBack"/> the way back of a line there and back (null: the same). Null for a stop without drawn
    /// platforms, or none chosen yet (an older save: chosen when the lines are next built).
    /// <c>Simulation.Stations.LinePlatforms</c> keeps it; saved with the lines (<c>transport.facilities</c> version 19).
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct LineCall : IBufferElementData
    {
        /// <summary>The stop this call is at (the <see cref="BusLineStop"/> it goes with: a changed list of stops keeps the platforms of the stops still on it).</summary>
        public Entity Stop;
        public Entity Platform;
        public Entity PlatformBack;
        public LineCallFlags Flags;

        public readonly bool Pinned => (Flags & LineCallFlags.Pinned) != 0;
        public readonly bool PinnedBack => (Flags & LineCallFlags.PinnedBack) != 0;
    }

    /// <summary>
    /// A <see cref="BusLine"/>'s own stops for its way back (#1321), from its far end to its first stop, where they are
    /// known (an imported line's); without it the line uses the stops across the street it finds
    /// (<see cref="TransportEditor.SetLineReturnStops"/>).
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct BusLineReturnStop : IBufferElementData
    {
        public Entity Stop;
    }

    /// <summary>
    /// A mixed fleet (issue #190): the other vehicle types a <see cref="BusLine"/>
    /// runs besides its own (<see cref="BusLine.VehicleType"/>) and how many of
    /// each, in order; its own type runs the rest of <see cref="BusLine.Buses"/>
    /// (<see cref="Core.Transit.FleetMix.Split"/>). None: all of its own type.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct BusLineVehicleMix : IBufferElementData
    {
        public FixedString32Bytes VehicleType;
        public int Count;

        /// <summary>A line's mix as the fleet takes it, or null when it has none.</summary>
        public static Core.Transit.FleetShare[] ToShares(DynamicBuffer<BusLineVehicleMix> mix)
        {
            if (mix.Length == 0)
            {
                return null;
            }

            var shares = new Core.Transit.FleetShare[mix.Length];
            for (int i = 0; i < mix.Length; i++)
            {
                shares[i] = new Core.Transit.FleetShare(mix[i].VehicleType.ToString(), mix[i].Count);
            }

            return shares;
        }
    }
}
