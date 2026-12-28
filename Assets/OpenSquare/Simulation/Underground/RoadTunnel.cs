using System;
using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// How a tunnelled road segment's tunnel was built: the dig method (which
    /// gives the bore's shape) and the bore layout. On segments whose vertical
    /// mode tunnels; saved in the <c>core.tunnels</c> section. Segments without
    /// it (older saves) are drawn and checked as recommended for their ground.
    /// </summary>
    public struct RoadTunnel : IComponentData
    {
        public DigMethod Method;
        public TunnelLayout Layout;

        /// <summary>
        /// This segment's share (by length) of the tunnel's yearly upkeep before
        /// energy: inspection, cleaning, lamps and the safety equipment, in euro
        /// cents. Added to the road's upkeep (<c>RoadUpkeepSystem</c>), booked to
        /// the road's owner. 0 in saves from before it was kept.
        /// </summary>
        public long UpkeepPerYearCents;

        /// <summary>This segment's share of the tunnel's mean electric load (lighting, ventilation duty), kW.</summary>
        public float LoadKw;

        /// <summary>
        /// The whole segment is in the tunnel: the road was split from its
        /// approaches at the portals when built, and the tunnel's limits (speed,
        /// no lane changes) hold on all of it. False in saves from before
        /// (<c>core.tunnels</c> v1-2), where the segment runs from portal to
        /// approach and its tunnel part is found from the ground above it.
        /// </summary>
        public bool Stretch;

        /// <summary>
        /// Construction (<see cref="TunnelConstruction"/>): the calendar time the
        /// works started, and how many days they take. 0 days once open (or built
        /// at once: the scenario editor, the instant-construction cheat, saves
        /// from before <c>core.tunnels</c> v4). While under construction the
        /// segment carries no traffic, and a cut and cover tunnel closes the
        /// roads over it (<see cref="TunnelConstructionSystem"/>).
        /// </summary>
        public long WorksStartMs;
        public int WorksDays;

        /// <summary>
        /// The tunnel's dangerous-goods category as set by the traffic office (issue #235,
        /// <see cref="TunnelDangerousGoods"/>); <see cref="TunnelAdr.Auto"/> to follow the
        /// tunnel rules by length and water (<see cref="TunnelOperationsSystem.CategoryOf"/>).
        /// The same on every segment of a tunnel. Saved in <c>core.tunnels</c> v5.
        /// </summary>
        public TunnelAdr Adr;

        /// <summary>
        /// A fire that closed the tunnel for hours (issue #235, <see cref="TunnelFires"/>): what
        /// it was, and the calendar time it opens again; 0 when open. A major fire closes it
        /// for repairs as road works instead (<c>RoadWorksKind.TunnelFireRepair</c>).
        /// Saved in <c>core.tunnels</c> v5.
        /// </summary>
        public TunnelFireKind Fire;
        public long ClosedUntilMs;

        /// <summary>
        /// The calendar day the tunnel's next maintenance closure is due
        /// (<see cref="TunnelMaintenance"/>, issue #235); 0 until the first is scheduled.
        /// Saved in <c>core.tunnels</c> v5.
        /// </summary>
        public long NextMaintenanceDay;

        // ---- core.tunnels v6 (#1679) ---------------------------------------

        /// <summary>
        /// The entrance at this segment's start and at its end, as built: only where the tunnel opens
        /// there. <see cref="TunnelPortalKind.Auto"/> where none was built, and in saves from before,
        /// which are drawn with the entrance the game would pick, without a hood.
        /// </summary>
        public TunnelPortalKind PortalStart, PortalEnd;

        /// <summary>Metres of entrance hood built at each end; 0 for none. Trains slow down to what it allows (<see cref="PressureWave"/>).</summary>
        public float HoodStart, HoodEnd;

        /// <summary>This segment's share of what the equipment, and the entrances with their hoods, cost, in euro cents; 0 in saves from before.</summary>
        public long EquipmentCents, PortalsCents;

        /// <summary>The calendar day the equipment was new or last renewed; 0 to be counted as new when next checked.</summary>
        public long EquipmentDay;

        /// <summary>The calendar day its renewal is planned to start; 0 when none is planned.</summary>
        public long RenewalDay;

        public TunnelForm Form;
        public TunnelMooring Mooring;
        public TunnelFittings Fittings;

        // ---- core.tunnels v7 (#1744) ---------------------------------------

        /// <summary>
        /// Whether the road's sidewalks go on through the tunnel: as the road, in a bore wide enough for them, or
        /// none, so nobody walks through. <see cref="TunnelSidewalks.Unchosen"/> in saves from before: people walk
        /// through as they did, and the bore stays as it was dug. The same on every segment of a tunnel.
        /// </summary>
        public TunnelSidewalks Sidewalks;

        // ---- core.tunnels v8 (#1745) ---------------------------------------

        /// <summary>
        /// The utility lines being laid through the tunnel (<see cref="TunnelOperationsSystem.SetLine"/>): paid for, and
        /// carrying nothing yet. They join the road's or track's own lines when the works that close the tunnel for
        /// them end (<see cref="TunnelOperationsSystem.FinishLines"/>). None in saves from before.
        /// </summary>
        public BoreLineSet LinesPending;

        // ---- core.tunnels v9 (#1757) ---------------------------------------

        /// <summary>
        /// How the overhead line is fixed to the roof now, and the design the bores were dug for: a railway's bore
        /// is as tall as that one needs, and can be fitted with any that needs no more. Both
        /// <see cref="TunnelOverhead.Unchosen"/> in saves from before, on a line without overhead wires and in works
        /// that have no choice: the bores stay as they were dug, a wired line is drawn with what fits them, and its
        /// trains keep their speed. The same on every segment of a tunnel.
        /// </summary>
        public TunnelOverhead Overhead, OverheadBore;

        // ---- core.tunnels v10 (#1745) --------------------------------------

        /// <summary>
        /// Those of <see cref="LinesPending"/> that are being laid in the service bore or in a box's gallery, apart
        /// from the traffic: their works close nothing, and they join the road's or track's own lines at
        /// <see cref="LinesApartDoneMs"/>, whatever works close the tunnel meanwhile. None in saves from before:
        /// there every line being laid waits for the tunnel to open.
        /// </summary>
        public BoreLineSet LinesPendingApart;

        /// <summary>
        /// The calendar time the works on lines in the service bore or the gallery end; 0 when there are none. Lines
        /// laid there or taken out of it one after another follow each other: each adds its days. The same on every
        /// segment of a tunnel.
        /// </summary>
        public long LinesApartDoneMs;

        // ---- core.tunnel-bores (#1758) -------------------------------------

        /// <summary>
        /// The bores as they were dug, where the road or track now needs less (<see cref="TunnelLaneChanges"/>): a
        /// change of lanes that makes it narrower leaves them, and one that needs more widens them as works. Unset on
        /// a tunnel whose bores are the ones its lanes need, which is every tunnel until its lanes are changed. Also
        /// the mark of a tunnel from a city saved before a bore was dug for every strip it carries (#1744,
        /// <see cref="TunnelDugBore.Pinned"/>): it stays as it was dug. Saved in a section of its own
        /// (<see cref="TunnelBoresSaveSection"/>), not in <c>core.tunnels</c>.
        /// </summary>
        public TunnelDugBore Dug;

        /// <summary>
        /// The part of this tunnel between two shares of its length (0 to 1), for a segment that is cut:
        /// upkeep, load and prices by length, so that neighbouring parts add up to the whole, and an
        /// entrance only on the part that still reaches that end.
        /// </summary>
        public readonly RoadTunnel Part(double from, double to)
        {
            static long Cut(long whole, double from, double to) => (long)Math.Round(whole * to) - (long)Math.Round(whole * from);
            RoadTunnel part = this;
            part.UpkeepPerYearCents = Cut(UpkeepPerYearCents, from, to);
            part.EquipmentCents = Cut(EquipmentCents, from, to);
            part.PortalsCents = Cut(PortalsCents, from, to);
            part.LoadKw = (float)(LoadKw * (to - from));
            if (from > 1e-6)
            {
                part.PortalStart = TunnelPortalKind.Auto;
                part.HoodStart = 0f;
            }

            if (to < 1.0 - 1e-6)
            {
                part.PortalEnd = TunnelPortalKind.Auto;
                part.HoodEnd = 0f;
            }

            return part;
        }

        /// <summary>Whether the tunnel is still being built (closed to traffic).</summary>
        public readonly bool UnderConstruction => WorksDays > 0;

        /// <summary>Whether a fire has closed it (for hours; a major fire's repairs are road works).</summary>
        public readonly bool ClosedByFire => ClosedUntilMs > 0;
    }
}
