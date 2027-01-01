using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// A freight terminal and its parts as records (#1363), entities named by persistent id: what the save writes
    /// (<see cref="FreightTerminalSaveSection"/>), and what puts back a part the area bulldozer took
    /// (<see cref="Taken"/>, <see cref="PutBack"/>).
    /// </summary>
    public static partial class FreightRecords
    {
        internal static FreightTerminalState.Terminal OfTerminal(EntityManager em, Entity e)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
            FreightTerminalTrain train = em.HasComponent<FreightTerminalTrain>(e) ? em.GetComponentData<FreightTerminalTrain>(e) : new FreightTerminalTrain { Automatic = 1 };
            return new FreightTerminalState.Terminal
            {
                Id = PersistentIds.Of(em, e), Number = t.Number, Name = t.Name.ToString(), Facility = PersistentIds.Of(em, t.Facility), GateX = t.GateX, GateZ = t.GateZ,
                Connection = t.Connection, LegacyAccess = t.LegacyAccess != 0, OpenMinute = t.OpenMinute, CloseMinute = t.CloseMinute, Days = t.Days,
                FirmBuilding = (ulong)t.FirmBuilding, Train = train.Train.ToString(), Automatic = train.Automatic != 0, Operator = t.Operator.ToString(),
                Sorts = t.Sorts != 0, Yard = t.Yard != 0, YardTrack = PersistentIds.Of(em, t.YardTrack), YardX = t.YardAt.x, YardZ = t.YardAt.y,
            };
        }

        internal static FreightTerminalState.Place OfPlace(EntityManager em, Entity e)
        {
            LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
            return new FreightTerminalState.Place
            {
                Id = PersistentIds.Of(em, e), Terminal = PersistentIds.Of(em, p.Terminal), Segment = PersistentIds.Of(em, p.Segment), Kind = p.Kind, Flags = p.Flags, Product = p.Product, Host = p.Host,
                From = p.From, To = p.To, Side = p.Side, Width = p.Width, CentreX = p.Centre.x, CentreZ = p.Centre.y, SizeX = p.Size.x, SizeZ = p.Size.y, Yaw = p.Yaw,
                Platform = PersistentIds.Of(em, p.Platform), EndAX = p.EndA.x, EndAZ = p.EndA.y, EndBX = p.EndB.x, EndBZ = p.EndB.y,
                Positions = p.Positions, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
            };
        }

        internal static FreightTerminalState.Store OfStore(EntityManager em, Entity e)
        {
            FreightStorage p = em.GetComponentData<FreightStorage>(e);
            return new FreightTerminalState.Store
            {
                Id = PersistentIds.Of(em, e), Terminal = PersistentIds.Of(em, p.Terminal), Kind = p.Kind, Flags = p.Flags, Product = p.Product, CentreX = p.Centre.x, CentreZ = p.Centre.y,
                SizeX = p.Size.x, SizeZ = p.Size.y, Yaw = p.Yaw, Step = p.Step, CapTonnes = p.CapTonnes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
            };
        }

        internal static FreightTerminalState.Part OfPart(EntityManager em, Entity e)
        {
            TerminalPart p = em.GetComponentData<TerminalPart>(e);
            return new FreightTerminalState.Part
            {
                Id = PersistentIds.Of(em, e), Terminal = PersistentIds.Of(em, p.Terminal), Kind = p.Kind, CentreX = p.Centre.x, CentreZ = p.Centre.y, Yaw = p.Yaw, Lanes = p.Lanes,
                ValueCents = p.ValueCents, PaidCents = p.PaidCents,
            };
        }

        internal static (FreightTerminal terminal, FreightTerminalTrain train) ToTerminal(in FreightTerminalState.Terminal t, Entity facility, Entity yardTrack)
        {
            var name = default(FixedString64Bytes);
            name.CopyFromTruncated(t.Name);
            var train = default(FixedString512Bytes);
            train.CopyFromTruncated(t.Train);
            var by = default(FixedString32Bytes);
            by.CopyFromTruncated(t.Operator);
            return (new FreightTerminal
            {
                Number = t.Number, Name = name, Facility = facility, GateX = t.GateX, GateZ = t.GateZ, Connection = t.Connection,
                LegacyAccess = (byte)(t.LegacyAccess ? 1 : 0), OpenMinute = t.OpenMinute, CloseMinute = t.CloseMinute, Days = t.Days, FirmBuilding = (long)t.FirmBuilding, Operator = by,
                Sorts = (byte)(t.Sorts ? 1 : 0), Yard = (byte)(t.Yard ? 1 : 0), YardTrack = yardTrack, YardAt = new float2(t.YardX, t.YardZ),
            }, new FreightTerminalTrain { Train = train, Automatic = (byte)(t.Automatic ? 1 : 0) });
        }

        internal static LoadingPlace ToPlace(in FreightTerminalState.Place p, Entity terminal, Entity segment, Entity platform) => new LoadingPlace
        {
            Kind = p.Kind, Flags = p.Flags, Product = p.Product, Host = p.Host, Terminal = terminal, Segment = segment, From = p.From, To = p.To, Side = p.Side, Width = p.Width,
            Centre = new float2(p.CentreX, p.CentreZ), Size = new float2(p.SizeX, p.SizeZ), Yaw = p.Yaw,
            Platform = platform, EndA = new float2(p.EndAX, p.EndAZ), EndB = new float2(p.EndBX, p.EndBZ),
            Positions = p.Positions, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
        };

        internal static FreightStorage ToStore(in FreightTerminalState.Store p, Entity terminal) => new FreightStorage
        {
            Kind = p.Kind, Flags = p.Flags, Product = p.Product, Terminal = terminal, Centre = new float2(p.CentreX, p.CentreZ), Size = new float2(p.SizeX, p.SizeZ), Yaw = p.Yaw,
            Step = p.Step, CapTonnes = p.CapTonnes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
        };

        internal static TerminalPart ToPart(in FreightTerminalState.Part p, Entity terminal) => new TerminalPart
        {
            Kind = p.Kind, Terminal = terminal, Centre = new float2(p.CentreX, p.CentreZ), Yaw = p.Yaw, Lanes = p.Lanes, ValueCents = p.ValueCents, PaidCents = p.PaidCents,
        };

        // ---------------------------------------------------------------- one part taken, and put back

        /// <summary>
        /// A place, a store or a gate as it stands, with its terminal, and the old yard that was made from. The gate point of a
        /// drawn terminal follows from its parts, so it is left out: the record is the same whichever part goes first.
        /// </summary>
        public static FreightTerminalState Taken(EntityManager em, Entity part, out TransportFacility yard)
        {
            var one = new FreightTerminalState { NextNumber = FreightTerminalState.MaxNumber + 1 };
            Entity terminal = FreightQueries.TerminalOf(em, part);
            FreightTerminalState.Terminal t = OfTerminal(em, terminal);
            yard = t.Facility != 0 ? em.GetComponentData<TransportFacility>(em.GetComponentData<FreightTerminal>(terminal).Facility) : default;
            if (t.Facility == 0) t.GateX = t.GateZ = 0;
            one.Terminals.Add(t);
            if (em.HasComponent<LoadingPlace>(part)) one.Places.Add(OfPlace(em, part));
            else if (em.HasComponent<FreightStorage>(part)) one.Stores.Add(OfStore(em, part));
            else one.Parts.Add(OfPart(em, part));
            return one;
        }

        /// <summary>Where the parts of a record stand on the map, with the lots of firms' sidings, as for drawing one; one beside track that is gone is left out.</summary>
        public static List<float2> PointsOf(EntityManager em, FreightTerminalState record)
        {
            var points = new List<float2>();
            foreach (FreightTerminalState.Place p in record.Places)
            {
                if (p.Host == LoadingHost.Ground) points.Add(new float2(p.CentreX, p.CentreZ));
                else if (p.Host == LoadingHost.Platform) points.Add(new float2(p.EndAX + p.EndBX, p.EndAZ + p.EndBZ) * 0.5f);
                else if (TrackOf(em, p, out _) is PlatformTrack track) points.Add(track.Curve.Position(track.Arc.TAt((p.From + p.To) * 0.5f)).xz);
            }

            AddLots(em, record, points);
            foreach (FreightTerminalState.Store s in record.Stores) points.Add(new float2(s.CentreX, s.CentreZ));
            foreach (FreightTerminalState.Part p in record.Parts) points.Add(new float2(p.CentreX, p.CentreZ));
            return points;
        }

        /// <summary>The track a place stood beside, while it is still there and as long as the place needs.</summary>
        static PlatformTrack TrackOf(EntityManager em, in FreightTerminalState.Place p, out Entity segment)
        {
            segment = FreightQueries.ById<RoadSegment>(em, (long)p.Segment);
            PlatformTrack track = segment != Entity.Null ? StationQueries.Track(em, segment) : null;
            return track != null && p.To <= track.Length + 0.05f ? track : null;
        }

        /// <summary>
        /// Puts one part back as <see cref="Taken"/> found it, for nothing: in its terminal if that still stands, else in the
        /// same one again, with its number and persistent id, which nothing else ever has. False when the part stands there
        /// already, and, with the reason, when its track is gone or its ground is taken.
        /// </summary>
        /// <param name="yard">The old yard the terminal was made from; its type is empty for none.</param>
        public static bool PutBack(EntityManager em, FreightTerminalState one, in TransportFacility yard, out string reason)
        {
            reason = null;
            if (one.Terminals.Count != 1 || one.Places.Count + one.Stores.Count + one.Parts.Count != 1) return false;
            FreightTerminalState.Terminal t = one.Terminals[0];
            Entity terminal = FreightQueries.ById<FreightTerminal>(em, (long)t.Id);
            if (one.Places.Count > 0)
            {
                FreightTerminalState.Place p = one.Places[0];
                if (FreightQueries.ById<LoadingPlace>(em, (long)p.Id) != Entity.Null) return false;
                Entity lot = LotFor(em, p, ref t);
                reason = Refusal(em, p, terminal, lot, out Entity segment, out Entity platform);
                if (reason != null) return false;
                if ((p.Flags & PlaceFlags.FirmOwned) != 0) terminal = SidingFor(em, terminal, t);
                terminal = Again(em, terminal, t, yard);
                FreightEditor.Again(em, ToPlace(p, terminal, segment, platform), p.Id, "Loading place");
                if (p.Host == LoadingHost.Track && FreightQueries.RoleOf(em, segment) == FreightTrackRole.None) FreightEditor.PutRole(em, segment, FreightTrackRole.Loading);
            }
            else if (one.Stores.Count > 0)
            {
                FreightTerminalState.Store s = one.Stores[0];
                if (FreightQueries.ById<FreightStorage>(em, (long)s.Id) != Entity.Null) return false;
                if (s.Kind != FreightStorageKind.Shed && FreightQueries.IsOther(em, terminal, false)) reason = FreightPartChecks.NotHere;
                if (reason != null) return false;
                var ground = new List<Rect2> { FreightQueries.GroundOf(new float2(s.CentreX, s.CentreZ), new float2(s.SizeX, s.SizeZ), s.Yaw) };
                reason = FreightQueries.SiteRefusal(em, ground, null, Entity.Null, Entity.Null, FreightQueries.HeightOf(s.Kind), false, terminal: Among(s.Flags, terminal))
                    ?? FreightQueries.BackRefusal(em, FreightQueries.SiteLike(em, ToStore(s, terminal)), ground, s.Flags);
                if (reason != null) return false;
                terminal = Again(em, terminal, t, yard);
                FreightEditor.Again(em, ToStore(s, terminal), s.Id, "Freight store");
            }
            else
            {
                FreightTerminalState.Part p = one.Parts[0];
                if (FreightQueries.ById<TerminalPart>(em, (long)p.Id) != Entity.Null) return false;
                TerminalPart gate = ToPart(p, Entity.Null);
                var ground = new List<Rect2> { FreightPartChecks.GateGround(gate.Centre, FreightQueries.GroundOf(gate.Centre, default, gate.Yaw).Forward, gate.Lanes) };
                // A converted yard's gate stands on its old edge, where the road comes in: nothing was asked of its ground.
                if (t.Facility == 0) reason = FreightQueries.SiteRefusal(em, ground, null, Entity.Null, Entity.Null, 5f, false);
                if (reason != null) return false;
                gate.Terminal = terminal = Again(em, terminal, t, yard);
                FreightEditor.Again(em, gate, p.Id, "Freight terminal part");
            }

            FreightEditor.Refresh(em, terminal);
            return true;
        }

        /// <summary>A converted yard's parts stand closer than drawn ones may: the other parts of its terminal are not in the way.</summary>
        static Entity Among(PlaceFlags flags, Entity terminal) => (flags & PlaceFlags.Exempt) != 0 ? terminal : Entity.Null;

        static string Refusal(EntityManager em, in FreightTerminalState.Place p, Entity terminal, Entity lot, out Entity segment, out Entity platform)
        {
            segment = platform = Entity.Null;
            // Its terminal may have become one of the other sort since: goods and parcels are never worked at one.
            if (p.Kind != LoadingPlaceKind.GoodsDockRoad && FreightQueries.IsOther(em, terminal, p.Kind == LoadingPlaceKind.ParcelPlatform)) return LoadingPlaceChecks.NotHere;
            float height = FreightQueries.HeightOf(p.Kind);
            var ground = new List<Rect2>();
            if (p.Host == LoadingHost.Ground)
            {
                ground.Add(FreightQueries.GroundOf(new float2(p.CentreX, p.CentreZ), new float2(p.SizeX, p.SizeZ), p.Yaw));
                return FreightQueries.SiteRefusal(em, ground, null, Entity.Null, Entity.Null, height, false, terminal: Among(p.Flags, terminal))
                    ?? FreightQueries.BackRefusal(em, FreightQueries.SiteLike(em, ToPlace(p, terminal, Entity.Null, Entity.Null)), ground, p.Flags);
            }

            if (p.Host == LoadingHost.Platform)
            {
                // It comes back with its platform gone too, and is closed until there is one.
                segment = FreightQueries.ById<RoadSegment>(em, (long)p.Segment);
                platform = FreightQueries.ById<Platform>(em, (long)p.Platform);
                return FreightQueries.ParcelRefusal(em, ToPlace(p, terminal, segment, platform), Entity.Null);
            }

            PlatformTrack track = TrackOf(em, p, out segment);
            if (track == null) return FreightQueries.NoTrack;
            FreightTrackRole role = FreightQueries.RoleOf(em, segment);
            if (role != FreightTrackRole.None && role != FreightTrackRole.Loading && role != FreightTrackRole.Siding) return LoadingPlaceChecks.OtherUse;
            // Track may have been built on from its end since.
            if (p.Kind == LoadingPlaceKind.RollingRoadRamp && !LoadingPlaceChecks.AtDeadEnd(track, p.From, p.To)) return LoadingPlaceChecks.NeedsEnd;
            if (FreightQueries.Overlapping(em, segment, p.Side, p.From, p.To, Entity.Null) != Entity.Null) return FreightQueries.PlaceThere;
            if (FreightQueries.PlatformOn(em, segment, p.Side, p.From, p.To)) return FreightQueries.PlatformThere;
            FreightQueries.Strip(track, p.From, p.To, p.Side, p.Width, ground);
            return FreightQueries.SiteRefusal(em, ground, FreightQueries.NodesOf(em, segment), segment, Entity.Null, height, p.Kind == LoadingPlaceKind.ContainerGantry, terminal: Among(p.Flags, terminal), lot: lot)
                ?? FreightQueries.BackRefusal(em, FreightQueries.SiteLike(em, ToPlace(p, terminal, segment, Entity.Null)), ground, p.Flags);
        }

        /// <summary>The terminal a part goes back to: itself, or built again with the yard it was made from when they went with their last part.</summary>
        internal static Entity Again(EntityManager em, Entity terminal, in FreightTerminalState.Terminal t, in TransportFacility yard)
        {
            if (terminal != Entity.Null) return terminal;
            Entity facility = t.Facility != 0 ? FreightQueries.ById<TransportFacility>(em, (long)t.Facility) : Entity.Null;
            if (t.Facility != 0 && facility == Entity.Null && TransportCatalog.Type(yard.Type.ToString()) != null)
            {
                TransportFacility f = yard;
                f.CostCents = 0;
                facility = FreightEditor.Again(em, f, t.Facility, "Transport facility");
                TransportEditor.Bump(em);
            }

            // Another terminal has taken the yard over since (#2123): goods and trains know a terminal by its yard, so no two have one.
            if (facility != Entity.Null && YardConversion.ConvertedFacilities(em).Contains(facility)) facility = Entity.Null;
            (FreightTerminal data, FreightTerminalTrain train) = ToTerminal(t, facility, t.YardTrack != 0 ? FreightQueries.ById<RoadSegment>(em, (long)t.YardTrack) : Entity.Null);
            if (facility == Entity.Null) data.LegacyAccess = 0;
            Entity e = FreightEditor.Again(em, data, t.Id, "Freight terminal");
            em.AddComponentData(e, train);
            return e;
        }
    }
}
