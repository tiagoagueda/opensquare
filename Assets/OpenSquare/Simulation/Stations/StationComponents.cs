using System;
using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>What a platform is besides its place and shape (#1388). Saved as a byte: append only.</summary>
    [Flags]
    public enum PlatformFlags : byte
    {
        None = 0,
        /// <summary>A landmark preset's or an imported platform (X1, E4): its limits are not enforced, and the track under it cannot change (X2).</summary>
        Exempt = 1,
        /// <summary>An old station's platform, worked out at load (A4, X18): keeps today's step-free result until converted.</summary>
        Legacy = 2,
    }

    /// <summary>
    /// A drawn platform (#1346, #1388, plan section 2): a stretch beside one segment of track, metres along it from its
    /// start (<see cref="From"/> &lt; <see cref="To"/>, through <see cref="Core.Roads.ArcLength"/>), on one side (+1 right,
    /// −1 left looking from the segment's start to its end; islands come in phase 3). It reads its length, curve and
    /// grade from the track and never keeps a copy of them. Its ends are moved onto the pieces when its segment is split
    /// (<see cref="StationEditor.CarryOverSplit"/>), as bridge spans are. Saved by <c>transport.platforms</c>.
    /// </summary>
    public struct Platform : IComponentData
    {
        /// <summary>The segment of track it stands beside.</summary>
        public Entity Segment;

        /// <summary>Its ends, metres along <see cref="Segment"/> from the segment's start.</summary>
        public float From, To;

        /// <summary>+1 right, −1 left of the segment's direction.</summary>
        public sbyte Side;

        /// <summary>The kind its limits are set for: its track's when drawn (A6).</summary>
        public PlatformKind Kind;

        /// <summary>Width from the edge to the back, m, and at its ends (the taper; 0 for none).</summary>
        public float Width, EndWidth;

        /// <summary>Height of its top above the rails, mm (A5: one of the region's heights; 0 for the kind's default).</summary>
        public ushort HeightMm;

        public PlatformFlags Flags;

        /// <summary>The station it belongs to (each platform starts as its own, A2).</summary>
        public Entity Station;

        /// <summary>What it cost to build, cents (0 when free, an import or legacy).</summary>
        public long CostCents;

        /// <summary>
        /// For one face of an island platform (#1397): the other face, on the track across the island; null for a side
        /// platform. Each face is half the island wide (<see cref="Width"/>, from its edge to the island's middle) and is
        /// judged with the island's widths. Saved by the <c>platforms.island</c> block (<see cref="PlatformIslandBlock"/>).
        /// </summary>
        public Entity Island;

        public readonly float Length => To - From;
        public readonly bool IsIsland => Island != Entity.Null;

        /// <summary>
        /// How an island's face came to stand where it does (#1397, <see cref="IslandFaces.Moved"/>, <see cref="IslandFaces.Split"/>):
        /// its track was moved apart for it, or split from a double track. Resizing the island lays that track again.
        /// Saved by the <c>platforms.island</c> block (version 2).
        /// </summary>
        public byte IslandMade;
        public readonly bool Exempt => (Flags & PlatformFlags.Exempt) != 0;
        public readonly bool Legacy => (Flags & PlatformFlags.Legacy) != 0;
    }

    /// <summary>
    /// A station (#1362, #1388): what its platforms and parts belong to, and what lines call at (a line's call still names
    /// a station; the lines lane's <c>LineCall</c> picks its platform). Numbered in the order stations are made; the name is
    /// the player's (empty: shown as "Station {Number}" or after its street). <see cref="Kinds"/> is any mix (#1367): the
    /// kinds of its platforms, kept up to date by <see cref="StationEditor"/>. Saved by <c>transport.stations</c>.
    /// </summary>
    public struct Station : IComponentData
    {
        /// <summary>1, 2, 3… in the order made; a merged station keeps the lower.</summary>
        public int Number;

        public FixedString128Bytes Name;

        /// <summary>The kinds of service it has (bit per <see cref="PlatformKind"/>; later modules above).</summary>
        public uint KindMask;

        /// <summary>The accessibility mark on its card (the walk lane works it out).</summary>
        public StationAccess Access;

        /// <summary>Staffing state, a <see cref="StationStaffState"/> (#1377): worked out by <see cref="StationStaffSystem"/>; 0 none or no line calls.</summary>
        public byte Staffing;

        /// <summary>For an old station's legacy platforms (A4): the transport facility it stands for; null for a drawn station.</summary>
        public Entity Facility;

        public readonly StationKindSet Kinds => new StationKindSet(KindMask);
    }

    /// <summary>
    /// How one line's riders pay at a station (B4, plan section 2: "fare mode per line"): through gates or at validators.
    /// On the station; saved with it.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct StationLineFare : IBufferElementData
    {
        public Entity Line;
        public StationFare Mode;
    }

    /// <summary>
    /// A station part (#1362, #1388, plan section 2): a placed part (stairs, lift, footbridge, canopy…) or a pre-modelled
    /// unit of a preset (<see cref="StationPartKinds.IsUnit"/>). Its pose: <see cref="Position"/> (the middle of its
    /// footprint, at its floor), <see cref="Yaw"/> and <see cref="Level"/> (0 street level, below negative, above
    /// positive); its size; for a part laid along a platform (<see cref="StationPartKinds.IsAlongPlatform"/>) the platform
    /// and the stretch along its segment; for a unit its asset. What it links (platforms or other parts) is in
    /// <see cref="StationPartLink"/>. Its posts, upkeep and noise come from its kind's <c>station_part_costs</c>.
    /// Saved by <c>transport.parts</c>.
    /// </summary>
    public struct StationPart : IComponentData
    {
        public StationPartKind Kind;
        public Entity Station;
        public float3 Position;
        public float Yaw;
        public sbyte Level;

        /// <summary>Footprint along its yaw and across it, m; its rise (stairs, lifts, escalators), m.</summary>
        public float Length, Width, Rise;

        /// <summary>The platform it stands on or along (null for one that stands on its own: a building, an entrance).</summary>
        public Entity Platform;

        /// <summary>For a part along a platform: its stretch, metres along the platform's segment (as the platform's own ends).</summary>
        public float From, To;

        /// <summary>A pre-modelled unit's asset id; empty for a placed part.</summary>
        public FixedString64Bytes Unit;

        public long CostCents;
    }

    /// <summary>What a part links (B1, B7: stairs from a platform to a footbridge, a concourse onto two platforms): a platform or another part.</summary>
    [InternalBufferCapacity(2)]
    public struct StationPartLink : IBufferElementData
    {
        public Entity Target;
    }
}
