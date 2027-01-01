using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Takes drawn platforms of one station with the track beside them, in one go (#1580, the area bulldozer): each platform
    /// as <see cref="RemovePlatformCommand"/> would (its parts and its island's other face go with it, nothing is given
    /// back, and one lines stop at stays), then each piece of track as <see cref="BulldozeRoadCommand"/> would (its refund,
    /// its owner). What went is kept on the command (<see cref="Taken"/>), so <see cref="RestorePlatformsCommand"/> brings it
    /// back whole within the minute. Both are named by points, as those two commands name them.
    /// </summary>
    public sealed class ClearPlatformsCommand : ISimCommand, IValidatedCommand, IMultiGovernedCommand
    {
        /// <summary>How near its point a platform or a piece of track must be, m: the points lie on them.</summary>
        const float Reach = 0.1f;

        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's would go with the track.</summary>
        public bool AsState { get; set; }

        /// <summary>A point on each platform's deck.</summary>
        public readonly float3[] Platforms;

        /// <summary>A point on each piece of track to take once its platforms are gone.</summary>
        public readonly float3[] Tracks;

        /// <summary>How many platforms (an island is two faces) and pieces of track went.</summary>
        public int PlatformsRemoved { get; private set; }
        public int TracksRemoved { get; private set; }

        /// <summary>Money back to the track's owners (positive) or the demolition's price (negative), cents: in all, and piece by piece as <see cref="Taken"/> lists them.</summary>
        public long RefundCents { get; private set; }
        public long[] TrackRefundCents { get; private set; } = Array.Empty<long>();

        /// <summary>What went, for the undo (<see cref="ClearedPlatforms.Write"/>); null when nothing did. Every machine works it out for itself.</summary>
        public byte[] Taken { get; private set; }

        /// <summary>Why something stayed (marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public ClearPlatformsCommand(float3[] platforms, float3[] tracks)
        {
            Platforms = platforms ?? Array.Empty<float3>();
            Tracks = tracks ?? Array.Empty<float3>();
        }

        public string Validate()
        {
            if (Platforms == null || Tracks == null) return "The platforms' or the tracks' places are missing";
            return CommandLimits.First(CommandLimits.Count("Platforms", Platforms, AreaSelection.MaxItems), CommandLimits.Count("Tracks", Tracks, AreaSelection.MaxItems),
                Platforms.Length == 0 ? "No platform is named" : null, Places(Platforms), Places(Tracks));
        }

        static string Places(float3[] points)
        {
            foreach (float3 p in points)
            {
                if (!math.all(math.isfinite(p)) || !math.all(math.abs(p) < 1e7f)) return "A point is not a place";
            }

            return null;
        }

        /// <summary>Every point it names, the platforms' first.</summary>
        public IEnumerable<float3> Points()
        {
            foreach (float3 p in Platforms) yield return p;
            foreach (float3 p in Tracks) yield return p;
        }

        BulldozeRoadCommand Bulldoze(float3 point) => new BulldozeRoadCommand(point, Reach) { AsState = AsState };

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new HashSet<string> { Permissions.TransportRemove };
            yield return Permissions.TransportRemove;
            foreach (float3 point in Tracks)
            {
                foreach (string p in Bulldoze(point).PermissionsIn(em))
                {
                    if (p != null && seen.Add(p)) yield return p;
                }
            }
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var platforms = new List<Entity>();
            foreach (float3 point in Platforms)
            {
                Entity platform = StationQueries.PlatformAt(entityManager, point, Reach);
                if (platform == Entity.Null || platforms.Contains(platform)) continue;
                Platform p = entityManager.GetComponentData<Platform>(platform);
                if (p.Legacy || p.Exempt) continue;   // an old station's go with it, a landmark's with the landmark
                if (LinePlatforms.RemovalRefusal(entityManager, platform) is string lines)
                {
                    Reason ??= lines;
                    continue;
                }

                platforms.Add(platform);
                Entity other = IslandFaces.Other(entityManager, platform);
                if (other != Entity.Null && !platforms.Contains(other)) platforms.Add(other);
            }

            if (platforms.Count == 0)
            {
                Reason ??= Translations.Mark("There is no platform there.");
                return;
            }

            var tracks = new List<Entity>();
            var points = new List<float3>();
            foreach (float3 point in Tracks)
            {
                Entity track = RoadNetworkEditor.FindSegment(entityManager, point, Reach, out _);
                if (track == Entity.Null || tracks.Contains(track) || !CanGoWith(entityManager, track, platforms)) continue;
                if (!AsState && !GameSession.IsScenarioEditor &&
                    Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(SegmentCrossSection.Read(entityManager, track)) is string states)
                {
                    Reason ??= states;   // it stays, so it is not among what the undo lays again
                    continue;
                }

                if (Simulation.Freight.FreightGuard.RemovalRefusal(entityManager, track) is string goods)
                {
                    Reason ??= goods;   // #1363: it stays too
                    continue;
                }

                tracks.Add(track);
                points.Add(point);
            }

            Taken = ClearedPlatforms.Write(entityManager, platforms, tracks);
            foreach (Entity platform in platforms) StationEditor.RemovePlatform(entityManager, platform);   // the second face of an island is gone by its turn
            PlatformsRemoved = platforms.Count;

            TrackRefundCents = new long[tracks.Count];
            for (int i = 0; i < tracks.Count; i++)
            {
                BulldozeRoadCommand road = Bulldoze(points[i]);
                road.Apply(entityManager, tick);
                if (!road.Removed)
                {
                    Reason ??= road.Reason;
                    continue;
                }

                TracksRemoved++;
                TrackRefundCents[i] = road.RefundCents;
                RefundCents += road.RefundCents;
            }
        }

        /// <summary>
        /// Whether a piece of track can go together with <paramref name="going"/> and come back with them: nothing else keeps
        /// it (another platform, a landmark it belongs to), and nothing drawn on it would be lost for good (an old station's
        /// platforms, a street stop). Track that cannot is bulldozed on its own, as any road.
        /// </summary>
        public static bool CanGoWith(EntityManager em, Entity track, ICollection<Entity> going)
        {
            if (RoadNetworkEditor.IsLandmarkDeck(em, track)) return false;
            foreach (Entity p in StationQueries.PlatformsOn(em, track))
            {
                if (!going.Contains(p)) return false;
            }

            return Simulation.Transport.TransportEditor.StreetStopsOn(em, track).Count == 0;
        }
    }

    /// <summary>
    /// Undoes <see cref="ClearPlatformsCommand"/> (#1580, <see cref="UndoKind.AreaClearPlatforms"/>): the track is laid again as it
    /// was and the platforms, their parts and their station stand again, for what the clearing gave back. Refused where
    /// something was built in the track's place since, until that is gone (#2006). Proved from the undo proof every machine noted as they were
    /// cleared (<see cref="UndoLedger"/>): only its own player's, once, within the minute.
    /// </summary>
    public sealed class RestorePlatformsCommand : IUndoCommand, IValidatedCommand, IMultiGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        public readonly ulong BuiltTick;

        /// <summary>Where the platforms stood.</summary>
        public readonly float3[] Places;

        /// <summary>What went (<see cref="ClearPlatformsCommand.Taken"/>), and what each piece of track gave back, cents.</summary>
        public readonly byte[] Taken;
        public readonly long[] TrackRefundCents;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Platforms put back (an island is two faces).</summary>
        public int Undone { get; private set; }

        /// <summary>What was paid back of the clearing's refund, cents.</summary>
        public long ChargedCents { get; private set; }

        /// <summary>Why nothing was put back, marked for translation; null otherwise.</summary>
        public string Reason { get; private set; }

        /// <summary>What becomes of the player's step (#2006).</summary>
        public UndoAnswer Answer { get; private set; }

        public RestorePlatformsCommand(ulong builtTick, float3[] places, byte[] taken, long[] trackRefundCents)
        {
            BuiltTick = builtTick;
            Places = places ?? Array.Empty<float3>();
            Taken = taken ?? Array.Empty<byte>();
            TrackRefundCents = trackRefundCents ?? Array.Empty<long>();
        }

        public string Validate() => Places == null || Taken == null || TrackRefundCents == null
            ? "What was cleared is missing"
            : CommandLimits.First(CommandLimits.Count("Places", Places, AreaSelection.MaxItems), CommandLimits.Count("TrackRefundCents", TrackRefundCents, AreaSelection.MaxItems));

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Permissions.TransportFacilities;   // whether the track was theirs to take was asked as they cleared it: the proof says they did
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            foreach (float3 p in Places) yield return p.xz;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            ChargedCents = 0;
            Answer = UndoAnswer.Gone;
            if ((Reason = AreaRestoreRules.TooLate(BuiltTick, tick)) != null) return;
            if (!UndoLedger.Holds(entityManager, Issuer, tick, this, out UndoProof proof))
            {
                Reason = UndoLedger.NotYours;
                return;
            }

            var track = new List<Entity>();
            Reason = ClearedPlatforms.PutBack(entityManager, Taken, track, out int platforms);
            if (Reason != null)
            {
                Answer = UndoAnswer.Refused;
                return;
            }

            Undone = platforms;
            if (platforms > 0 || track.Exists(t => t != Entity.Null))
            {
                Answer = UndoAnswer.Applied;
                UndoLedger.Use(entityManager, proof);
            }

            // The clearing's refund goes back to where it came from (or its price is given back).
            for (int i = 0; i < track.Count && i < TrackRefundCents.Length; i++)
            {
                if (track[i] == Entity.Null || TrackRefundCents[i] == 0) continue;
                CrossSection section = SegmentCrossSection.Read(entityManager, track[i]);
                RoadCharges.Pay(RoadCosts.OwnerOf(section), TrackRefundCents[i], section);
                ChargedCents += TrackRefundCents[i];
            }

            if (Answer == UndoAnswer.Gone) Reason = Translations.Mark("Nothing of it is left to undo.");
        }
    }

    /// <summary>The undo of cleared platforms (#1580), registered with <see cref="BuildUndo"/>: one entry for each station's.</summary>
    public static class ClearPlatformsUndo
    {
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is ClearPlatformsCommand clear && clear.Taken != null
                ? new UndoEntry<ISimCommand>(UndoKind.AreaClearPlatforms, clear.PlatformsRemoved, now, 0,
                    new RestorePlatformsCommand(builtTick, clear.Platforms, clear.Taken, clear.TrackRefundCents))
                : null;
    }
}
