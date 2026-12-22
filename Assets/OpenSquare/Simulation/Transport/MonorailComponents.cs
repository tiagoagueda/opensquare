using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Singleton for the monorails as a whole (issue #199). <see cref="Version"/>
    /// changes on every edit, so the journey planner and the view know to rebuild.
    /// </summary>
    public struct MonorailNetwork : IComponentData
    {
        public uint Version;

        /// <summary>Number the next monorail line gets (1, 2, 3...).</summary>
        public int NextNumber;

        /// <summary>The calendar month the riders, fares and costs this month are for (<see cref="Core.Calendar.GameCalendar.MonthNumber"/>).</summary>
        public long Month;

        /// <summary>Number the next monorail depot gets (1, 2, 3...; issue #1145).</summary>
        public int NextDepot;
    }

    /// <summary>
    /// A monorail line: its beam (stations, piers and the points of its curves,
    /// in a <see cref="MonorailBeamPoint"/> buffer, laid out when it was built
    /// and kept as built), its type, its trains and its riders. Trains run
    /// whenever it is open; where they are follows from the clock
    /// (<see cref="MonorailRun"/>).
    /// </summary>
    public struct MonorailLine : IComponentData
    {
        /// <summary>Shown to the player: monorail 1, 2...</summary>
        public int Number;

        /// <summary><see cref="MonorailType.Id"/>.</summary>
        public FixedString32Bytes Type;

        /// <summary>The line's colour, 0xRRGGBB; 0 for its number's.</summary>
        public int Colour;

        /// <summary>Trains the city owns for the line (at least one).</summary>
        public int Trains;

        /// <summary>What it cost to build, with its trains, cents (0 when the editor built it).</summary>
        public long CostCents;

        /// <summary>People who rode it this calendar month and last.</summary>
        public int RidersThisMonth;
        public int RidersLastMonth;

        /// <summary>Fares of journeys that started on it, this month and last, cents.</summary>
        public long FaresThisMonthCents;
        public long FaresLastMonthCents;

        /// <summary>The trains' running costs (power, crews), this month and last, cents.</summary>
        public long RunningThisMonthCents;
        public long RunningLastMonthCents;

        /// <summary>
        /// The line it starts on (issue #1145), by number, or 0 for a line on
        /// its own beams; its first <see cref="Shared"/> beam points are that
        /// line's (the station its trains start at and the beam to the switch),
        /// and <see cref="Join"/> holds <see cref="MonorailJunctions.JoinSwitch"/>
        /// and <see cref="MonorailJunctions.SharesCrossover"/>.
        /// </summary>
        public int Host;
        public int Shared;
        public byte Join;

        /// <summary>
        /// The line it ends on (issue #1145), by number, or 0: its last
        /// <see cref="EndShared"/> beam points are that line's (from the
        /// switch to the station its trains end at), joined as
        /// <see cref="EndJoin"/> says (the same flags as <see cref="Join"/>).
        /// </summary>
        public int EndHost;
        public int EndShared;
        public byte EndJoin;

        /// <summary>
        /// Built before depots (issue #1145; a line read from a save before
        /// <c>transport.monorails</c> version 4): it runs all its trains with no
        /// depot. Other lines run only the trains their depots have room for
        /// (<see cref="MonorailDepots.InService"/>).
        /// </summary>
        public bool NoDepot;

        public readonly string TypeId => Type.IsEmpty ? MonorailCatalog.Straddle : Type.ToString();

        public readonly int ColourRgb => LineColours.Of(Colour, Number);
    }

    /// <summary>
    /// A point of a <see cref="MonorailLine"/>'s beam, in order along it: a
    /// station, a pier, or a point of a curve. <see cref="Position"/>'s y is
    /// the running surface's height there.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct MonorailBeamPoint : IBufferElementData
    {
        public float3 Position;
        public bool Station;
        public bool Pier;
    }

    /// <summary>
    /// A monorail depot (issue #1145, <see cref="MonorailDepots"/>): a switch on a line's
    /// beam (or the beam carried on past its end station), an access beam ramping down
    /// (its points in a <see cref="MonorailDepotPoint"/> buffer) and a yard on the ground
    /// whose stabling beams hold <see cref="Bays"/> trains of the lines sharing that beam.
    /// </summary>
    public struct MonorailDepot : IComponentData
    {
        /// <summary>Shown to the player: depot 1, 2...</summary>
        public int Number;

        /// <summary><see cref="MonorailType.Id"/>.</summary>
        public FixedString32Bytes Type;

        /// <summary>The line whose beam it leaves, by number.</summary>
        public int Line;

        /// <summary>Whether it leaves at a switch (else straight on past an end station), where, which way and to which side (+1 right).</summary>
        public bool Switch;
        public float3 SwitchPosition;
        public float2 SwitchDirection;
        public float Side;

        /// <summary>The yard's middle on the ground (y the ground), its stabling beams' running surface, and the way along them.</summary>
        public float3 Yard;
        public float YardY;
        public float2 YardDirection;
        public float YardLength, YardWidth;

        /// <summary>The trains it holds.</summary>
        public int Bays;

        /// <summary>Metres of access beam, and its ramp's.</summary>
        public float AccessMetres, RampMetres;

        /// <summary>What it cost to build, cents (0 when the editor built it).</summary>
        public long CostCents;

        public readonly string TypeId => Type.IsEmpty ? MonorailCatalog.Straddle : Type.ToString();
    }

    /// <summary>A point of a <see cref="MonorailDepot"/>'s access beam, from the switch to the yard; y the running surface.</summary>
    [InternalBufferCapacity(0)]
    public struct MonorailDepotPoint : IBufferElementData
    {
        public float3 Position;
        public bool Pier;
    }
}
