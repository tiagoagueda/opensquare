using System.Collections.Generic;
using OpenSquare.Core.Freight;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>What a track segment is used for in freight (#1363); on the segment itself, and only when it is not <see cref="FreightTrackRole.None"/>.</summary>
    public struct FreightTrack : IComponentData
    {
        public FreightTrackRole Role;
    }

    /// <summary>
    /// A freight terminal (#1363): the places, stores and parts that name it, and the tracks with a role joined to them; or a sorting yard (#1364), tracks alone.
    /// Saved by <see cref="FreightTerminalSaveSection"/>.
    /// </summary>
    public struct FreightTerminal : IComponentData
    {
        /// <summary>From 1, never used again (<see cref="FreightNumbers"/>): its trains' line number is made of it.</summary>
        public int Number;
        public FixedString64Bytes Name;

        /// <summary>The old yard it was made from; <see cref="Entity.Null"/> for one drawn from parts.</summary>
        public Entity Facility;

        /// <summary>Its lorry gate on the map, metres.</summary>
        public int GateX, GateZ;
        public YardConnection Connection;

        /// <summary>1: its trains still reach it as they reached the old yard, without track of its own to the line.</summary>
        public byte LegacyAccess;

        /// <summary>Opening and closing minute of the day, and the days it opens (a bit a day).</summary>
        public ushort OpenMinute, CloseMinute;
        public byte Days;

        /// <summary>The persistent id of the building of the firm whose siding it is; 0 for a public terminal.</summary>
        public long FirmBuilding;

        /// <summary>Who runs it, an organisation's id as a line's operator (#1407); empty: the game, by its rules. Saved and carried over, never read by the freight rules.</summary>
        public FixedString32Bytes Operator;

        /// <summary>1: wagons are sorted there (#1364), the player's switch (<see cref="TerminalModel.Sorts"/>).</summary>
        public byte Sorts;

        /// <summary>1: a sorting yard, which needs no part: it is found by <see cref="YardTrack"/>, whose middle is <see cref="YardAt"/> (<see cref="FreightEditor.FollowYards"/>).</summary>
        public byte Yard;
        public Entity YardTrack;
        public float2 YardAt;
    }

    /// <summary>The train a terminal sends: the chosen type's id, and whether the game picks one by itself.</summary>
    public struct FreightTerminalTrain : IComponentData
    {
        public FixedString512Bytes Train;
        public byte Automatic;
    }

    /// <summary>A place where goods change between train and road (#1363): along a track, on the ground by a road, or on a drawn platform.</summary>
    public struct LoadingPlace : IComponentData
    {
        public LoadingPlaceKind Kind;
        public PlaceFlags Flags;
        public TankProduct Product;
        public LoadingHost Host;
        public Entity Terminal;

        /// <summary>The track it is beside, its ends in metres along it and its side (+1 right, -1 left, 0 both); null on the ground.</summary>
        public Entity Segment;
        public float From, To;
        public sbyte Side;
        public float Width;

        /// <summary>On the ground: its centre, size and yaw (degrees).</summary>
        public float2 Centre, Size;
        public float Yaw;

        /// <summary>
        /// On a drawn platform (#1346): the platform, and the place's two ends on the map. An edit of the track may give the
        /// platform another segment, other ends or the other side, so <see cref="From"/> and <see cref="To"/> are worked out
        /// from these points again whenever the platform's own differ.
        /// </summary>
        public Entity Platform;
        public float2 EndA, EndB;

        /// <summary>How many positions it works at once; 0: from its length.</summary>
        public ushort Positions;

        /// <summary>What it is worth and what was paid for it, cents.</summary>
        public long ValueCents, PaidCents;
    }

    /// <summary>Where goods wait at a terminal (#1363): a stack, a pile, a silo, a tank, a shed.</summary>
    public struct FreightStorage : IComponentData
    {
        public FreightStorageKind Kind;
        public PlaceFlags Flags;
        public TankProduct Product;
        public Entity Terminal;
        public float2 Centre, Size;
        public float Yaw;

        /// <summary>A silo's tonnes or a tank's cubic metres, as chosen; 0 for one with an area.</summary>
        public int Step;

        /// <summary>What it holds, tonnes; 0: from its size.</summary>
        public int CapTonnes;
        public long ValueCents, PaidCents;
    }

    /// <summary>Another part of a terminal (#1363): its lorry gate.</summary>
    public struct TerminalPart : IComponentData
    {
        public TerminalPartKind Kind;
        public Entity Terminal;
        public float2 Centre;
        public float Yaw;
        public byte Lanes;
        public long ValueCents, PaidCents;
    }

    /// <summary>What an edit takes off a segment that is about to be split, joined or rebuilt, to put back on what it becomes (<see cref="FreightEditor.TakeFrom"/>).</summary>
    public sealed class FreightTaken
    {
        public FreightTrackRole Role;

        /// <summary>The persistent id of the loading place that gave the role (<see cref="FreightRoleFromPlace"/>); 0: the player did.</summary>
        public ulong RoleFrom;
        public readonly List<LoadingPlace> Places = new List<LoadingPlace>();

        /// <summary>The persistent id of each of <see cref="Places"/>: the places keep it.</summary>
        public readonly List<ulong> Ids = new List<ulong>();

        /// <summary>The places themselves, without a track until they are put back.</summary>
        public readonly List<Entity> Entities = new List<Entity>();

        /// <summary>The changes of role its undo may still take back.</summary>
        public readonly List<FreightRoleChange> Changes = new List<FreightRoleChange>();
    }

    /// <summary>Singleton: the number the next terminal gets. Saved with the terminals.</summary>
    public struct FreightTerminalCounter : IComponentData
    {
        public int Next;

        /// <summary>1: the yards there are were in a save from before they had terminals (#1364): those they get now are switched off.</summary>
        public byte OldYards;
    }

    /// <summary>Terminal numbers (#1363): handed out in order and never again, for a train's line number, its goods and its jobs are found by them.</summary>
    public static class FreightNumbers
    {
        /// <summary>The next terminal's number, or 0 when all <see cref="FreightRouting.MaxTerminalNumber"/> are used up.</summary>
        public static int Take(EntityManager em)
        {
            int next = PeekNext(em);
            if (next > FreightRouting.MaxTerminalNumber) return 0;
            SetNext(em, next + 1);
            return next;
        }

        public static int PeekNext(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminalCounter>());
            return query.TryGetSingleton(out FreightTerminalCounter c) ? c.Next : 1;
        }

        /// <summary>Whether yards without a terminal are from an old save (<see cref="FreightTerminalCounter.OldYards"/>).</summary>
        public static bool OldYards(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminalCounter>());
            return query.TryGetSingleton(out FreightTerminalCounter c) && c.OldYards != 0;
        }

        /// <summary>Sets the next number, and for the first time makes the counter.</summary>
        public static void SetNext(EntityManager em, int next) => Set(em, next, OldYards(em));

        /// <summary>Sets the counter whole, when a save is loaded.</summary>
        internal static void Set(EntityManager em, int next, bool oldYards)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<FreightTerminalCounter>());
            if (!query.TryGetSingletonEntity<FreightTerminalCounter>(out Entity counter))
            {
                counter = em.CreateEntity(typeof(FreightTerminalCounter));
                em.SetName(counter, "FreightTerminalCounter");
            }

            em.SetComponentData(counter, new FreightTerminalCounter { Next = math.max(1, next), OldYards = (byte)(oldYards ? 1 : 0) });
        }
    }
}
