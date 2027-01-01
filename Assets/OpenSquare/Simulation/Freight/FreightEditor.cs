using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Changes to freight terminals (#1363): yards, roles, places, stores and parts, and what the road editor does to track
    /// that has them. The commands check first (<see cref="FreightQueries"/>); nothing here asks for money.
    /// </summary>
    public static partial class FreightEditor
    {
        // ---------------------------------------------------------------- tracks

        /// <summary>
        /// Lays the tracks of a checked yard and gives each its role; the segments, first track first. None when one of them
        /// cannot be built: those before it are taken up again.
        /// </summary>
        public static List<Entity> LayYard(EntityManager em, YardOffer offer, TerraformContext context, out string reason)
        {
            reason = null;
            var tracks = new List<Entity>();
            foreach (YardTrackPlan t in offer.Plan.Tracks)
            {
                var built = new List<Entity>();
                FreightQueries.WithYardLimits(t.Curve, t.Role, () => RoadNetworkEditor.OnOneSide(() => RoadNetworkEditor.BuildRoad(em, t.Curve, offer.Section, RoadVerticalMode.ConstantSlopeGraded, context, out _, out _, null,
                    TunnelLayout.Auto, FreightQueries.ShapeOf(offer, t.Curve), built)));   // #1729: a yard track is not cut at a boundary
                if (built.Count == 0)
                {
                    reason = RoadPlanText.Why(RoadNetworkEditor.LastRefusedPlan, offer.Section);
                    Zoning.WoodlandWorks.TakeBackOpen(em, () => // with the wood they felled (#1823)
                    {
                        foreach (Entity e in tracks) RoadNetworkEditor.Bulldoze(em, e);
                    });
                    return new List<Entity>();
                }

                foreach (Entity e in built) PutRole(em, e, t.Role);
                tracks.AddRange(built);
            }

            long now = Stations.PlatformBuilds.CalendarMs(em);
            foreach (Entity e in tracks) FreightBuilds.Note(em, e, new FreightRoleChange { CalendarMs = now, Laid = 1 });
            FreightQueries.Changed();
            return tracks;
        }

        /// <summary>Gives a track a role, or takes it away; false, with the reason, when the track may not have it.</summary>
        public static bool SetRole(EntityManager em, Entity segment, FreightTrackRole role, out string reason)
        {
            Judgement judged = FreightQueries.CheckRole(em, segment, role);
            reason = judged.IsRefused ? judged.Reason : null;
            if (judged.IsRefused) return false;
            PutRole(em, segment, role);
            FreightQueries.Changed();
            return true;
        }

        /// <summary>Gives a track back the role it had, as its undo does; false, with the reason, when a loading place needs the one it has.</summary>
        public static bool RestoreRole(EntityManager em, Entity segment, FreightTrackRole role, out string reason)
        {
            reason = FreightQueries.PlacesNeed(em, segment, role);
            if (reason != null) return false;
            PutRole(em, segment, role);
            FreightQueries.Changed();
            return true;
        }

        /// <param name="from">The persistent id of the loading place that gives it, whose undo takes it back (<see cref="FreightRoleFromPlace"/>); 0: the player does.</param>
        internal static void PutRole(EntityManager em, Entity segment, FreightTrackRole role, ulong from = 0)
        {
            if (from != 0 && role != FreightTrackRole.None)
            {
                if (em.HasComponent<FreightRoleFromPlace>(segment)) em.SetComponentData(segment, new FreightRoleFromPlace { Place = from });
                else em.AddComponentData(segment, new FreightRoleFromPlace { Place = from });
            }
            else if (em.HasComponent<FreightRoleFromPlace>(segment))
            {
                em.RemoveComponent<FreightRoleFromPlace>(segment);
            }

            if (role == FreightTrackRole.None)
            {
                if (em.HasComponent<FreightTrack>(segment)) em.RemoveComponent<FreightTrack>(segment);
            }
            else if (em.HasComponent<FreightTrack>(segment))
            {
                em.SetComponentData(segment, new FreightTrack { Role = role });
            }
            else
            {
                em.AddComponentData(segment, new FreightTrack { Role = role });
            }
        }

        // ---------------------------------------------------------------- places, stores, parts

        /// <summary>
        /// Builds a checked loading place; it joins the terminal near it, makes several near it one or starts one, makes ordinary track a loading track,
        /// and gives a terminal its first connection to the line (<see cref="FreightQueries.ConnectionToBuy"/>). A null
        /// segment for one on the ground.
        /// </summary>
        public static Entity AddPlace(EntityManager em, Entity segment, LoadingPlacePlan plan, long valueCents, long paidCents, long firmBuilding = 0) =>
            Ran(em, AddPlace(em, segment, plan, valueCents, paidCents, firmBuilding, out byte[] joined), joined);

        /// <param name="joined">What its undo needs when it made several terminals one (#2123, <see cref="TakeApart"/>); null otherwise. Then <see cref="RunNow"/> is the caller's, last of all.</param>
        public static Entity AddPlace(EntityManager em, Entity segment, LoadingPlacePlan plan, long valueCents, long paidCents, long firmBuilding, out byte[] joined)
        {
            joined = null;
            LoadingPlaceRequest r = plan.Request;
            var place = new LoadingPlace { Kind = r.Kind, Flags = r.Flags, Product = r.Product, Host = r.Host, ValueCents = valueCents, PaidCents = paidCents };
            var ground = new List<Rect2>();
            bool track = r.Host != LoadingHost.Ground;
            if (track)
            {
                place.Segment = segment;
                place.From = FreightSpans.Round(r.From);
                place.To = FreightSpans.Round(r.To);
                place.Side = r.Side;
                place.Width = FreightSpans.Round(r.Width);
                FreightQueries.Strip(Stations.StationQueries.Track(em, segment), r.From, r.To, r.Side, r.Width, ground);
                if (r.Host == LoadingHost.Platform) FreightQueries.PutOnPlatform(em, ref place, segment, r.Side);
            }
            else
            {
                (place.Centre, place.Size, place.Yaw) = Placed(r.Ground);
                ground.Add(r.Ground);
            }

            bool parcels = r.Kind == LoadingPlaceKind.ParcelPlatform;
            List<Entity> near = firmBuilding != 0 || parcels ? new List<Entity>()
                : track ? FreightQueries.JoinsBeside(em, ground, segment) : FreightQueries.JoinsAll(em, ground, FreightPartChecks.JoinReach, parcelsToo: true);
            Entity terminal = firmBuilding != 0 ? FirmsTerminal(em, firmBuilding) : parcels ? FreightQueries.JoinsParcels(em, ground) : FreightQueries.First(near);
            YardConnection connection = firmBuilding != 0 ? FreightQueries.SidingConnection(terminal) : track && !parcels ? FreightQueries.ConnectionToBuy(em, near, segment) : YardConnection.None;
            joined = Join(em, near);
            if (terminal == Entity.Null) terminal = NewTerminal(em, firmBuilding);
            if (terminal == Entity.Null) return Entity.Null;
            place.Terminal = terminal;
            Entity e = New(em, place, "Loading place");
            if (connection != YardConnection.None)
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
                t.Connection = connection;
                em.SetComponentData(terminal, t);
                em.AddComponentData(e, new FreightConnectionFromPlace { Connection = connection });
            }

            if (r.Host == LoadingHost.Track && FreightQueries.RoleOf(em, segment) == FreightTrackRole.None)
            {
                PutRole(em, segment, FreightTrackRole.Loading, PersistentIds.Of(em, e));
            }

            Refresh(em, terminal);
            return e;
        }

        /// <summary>Puts a place in the terminal it names as it is, joining and buying nothing: a declared yard's, or one an undo brings back.</summary>
        internal static Entity PutPlace(EntityManager em, in LoadingPlace place)
        {
            Entity e = New(em, place, "Loading place");
            Refresh(em, place.Terminal);
            return e;
        }

        /// <summary>
        /// Puts down a checked ready-made terminal, always one of its own: its tracks, then its parts, each with what was paid
        /// for it (nothing unless <paramref name="paid"/>). Null, with the reason and nothing built, when a track cannot be laid.
        /// </summary>
        public static List<(Entity part, long paidCents)> PlacePreset(EntityManager em, PresetOffer offer, TerraformContext context, bool paid, out List<Entity> tracks, out string reason)
        {
            tracks = LayYard(em, offer.Tracks, context, out reason);
            if (tracks.Count == 0) return null;
            Entity terminal = NewTerminal(em, 0);
            var parts = new List<(Entity, long)>();
            foreach (PresetOffer.Part part in offer.Parts)
            {
                DeclaredPart p = part.Declared;
                float2 centre = part.Ground.Centre, size = part.Ground.HalfSize * 2f;
                float yaw = offer.Ground.YawOf(p);
                long cents = paid ? part.CostCents : 0;
                Entity e;
                if (p.Place != LoadingPlaceKind.None)
                {
                    LoadingPlace place;
                    if (p.Track == 0) place = new LoadingPlace { Host = LoadingHost.Ground, Centre = Round(centre), Size = Round(size), Yaw = yaw };
                    else if (!offer.Ground.Beside(em, p, offer.DeclaredTracks[p.Track - 1], out place)) continue;
                    place.Kind = p.Place;
                    place.Flags = part.Flags;
                    place.Product = p.Product;
                    place.Terminal = terminal;
                    place.ValueCents = part.ValueCents;
                    place.PaidCents = cents;
                    e = PutPlace(em, place);
                }
                else if (p.IsGate)
                {
                    e = AddPart(em, new TerminalPart
                    {
                        Kind = TerminalPartKind.Gate, Terminal = terminal, Centre = centre, Yaw = yaw, Lanes = (byte)math.max(1, p.Count), ValueCents = part.ValueCents, PaidCents = cents,
                    });
                }
                else
                {
                    e = AddStorage(em, new FreightStorage
                    {
                        Kind = p.Store, Flags = part.Flags, Product = p.Product, Terminal = terminal, Centre = centre, Size = size, Yaw = yaw, Step = p.Size,
                        ValueCents = part.ValueCents, PaidCents = cents,
                    });
                }

                parts.Add((e, cents));
            }

            return parts;
        }

        /// <summary>Gives a place the ends, the width and the worth of a checked plan (<see cref="FreightQueries.CheckResize"/>). It takes the normal rules from now on, a converted yard's too.</summary>
        public static void Reshape(EntityManager em, Entity e, LoadingPlacePlan plan, long valueCents, long paidCents)
        {
            LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
            LoadingPlaceRequest r = plan.Request;
            p.Flags &= ~PlaceFlags.Exempt;
            p.Positions = 0;
            p.ValueCents = valueCents;
            p.PaidCents = paidCents;
            if (p.Host == LoadingHost.Ground)
            {
                (p.Centre, p.Size, p.Yaw) = Placed(r.Ground);
            }
            else
            {
                p.From = FreightSpans.Round(r.From);
                p.To = FreightSpans.Round(r.To);
                p.Width = FreightSpans.Round(r.Width);
                if (p.Host == LoadingHost.Platform) FreightQueries.PutOnPlatform(em, ref p, FreightQueries.TrackUnder(em, em.GetComponentData<LoadingPlace>(e)), r.Side);
            }

            Restore(em, e, p);
        }

        /// <summary>Puts a place back as it was; its track and terminal stay those it has now, and so does its mark for dangerous goods, which has an undo of its own (#1695).</summary>
        public static void RestoreSize(EntityManager em, Entity e, LoadingPlace place)
        {
            place.Flags = (place.Flags & ~PlaceFlags.DangerousGoods) | (em.GetComponentData<LoadingPlace>(e).Flags & PlaceFlags.DangerousGoods);
            Restore(em, e, place);
        }

        /// <summary>Puts a place back as it was; its track and terminal stay those it has now.</summary>
        public static void Restore(EntityManager em, Entity e, LoadingPlace place)
        {
            LoadingPlace now = em.GetComponentData<LoadingPlace>(e);
            place.Terminal = now.Terminal;
            if (place.Host == LoadingHost.Platform) Followed(em, ref place);
            else place.Segment = now.Segment;
            em.SetComponentData(e, place);
            Refresh(em, place.Terminal);
        }

        /// <summary>Builds a store; without a terminal named in it, it joins the one near it or starts one.</summary>
        public static Entity AddStorage(EntityManager em, in FreightStorage storage) => Ran(em, AddStorage(em, storage, out byte[] joined), joined);

        /// <param name="joined">As for a place (<see cref="AddPlace(EntityManager, Entity, LoadingPlacePlan, long, long, long, out byte[])"/>).</param>
        public static Entity AddStorage(EntityManager em, in FreightStorage storage, out byte[] joined)
        {
            joined = null;
            FreightStorage s = storage;
            s.Centre = Round(s.Centre);
            s.Size = Round(s.Size);
            s.Yaw = FreightSpans.Round(s.Yaw);
            if (s.Terminal == Entity.Null)
            {
                List<Entity> near = FreightQueries.JoinsAll(em, new List<Rect2> { FreightQueries.GroundOf(s.Centre, s.Size, s.Yaw) }, FreightPartChecks.JoinReach, parcelsToo: s.Kind == FreightStorageKind.Shed);
                joined = Join(em, near);
                s.Terminal = FreightQueries.First(near);
            }

            if (s.Terminal == Entity.Null) s.Terminal = NewTerminal(em, 0);
            if (s.Terminal == Entity.Null) return Entity.Null;
            Entity e = New(em, s, "Freight store");
            Refresh(em, s.Terminal);
            return e;
        }

        /// <summary>Builds a gate; without a terminal named in it, it joins the one near it or starts one.</summary>
        public static Entity AddPart(EntityManager em, in TerminalPart part) => Ran(em, AddPart(em, part, out byte[] joined), joined);

        /// <param name="joined">As for a place (<see cref="AddPlace(EntityManager, Entity, LoadingPlacePlan, long, long, long, out byte[])"/>).</param>
        public static Entity AddPart(EntityManager em, in TerminalPart part, out byte[] joined)
        {
            joined = null;
            TerminalPart p = part;
            p.Centre = Round(p.Centre);
            p.Yaw = FreightSpans.Round(p.Yaw);
            if (p.Terminal == Entity.Null)
            {
                Rect2 ground = FreightPartChecks.GateGround(p.Centre, FreightQueries.GroundOf(p.Centre, default, p.Yaw).Forward, p.Lanes);
                List<Entity> near = FreightQueries.JoinsAll(em, new List<Rect2> { ground }, FreightPartChecks.JoinReach, parcelsToo: true);
                joined = Join(em, near);
                p.Terminal = FreightQueries.First(near);
            }

            if (p.Terminal == Entity.Null) p.Terminal = NewTerminal(em, 0);
            if (p.Terminal == Entity.Null) return Entity.Null;
            Entity e = New(em, p, "Freight terminal part");
            Refresh(em, p.Terminal);
            return e;
        }

        /// <summary>Takes a place, a store or a part away; a terminal left with none goes too.</summary>
        public static void Remove(EntityManager em, Entity placeStorageOrPart)
        {
            Entity terminal = FreightQueries.TerminalOf(em, placeStorageOrPart);
            if (placeStorageOrPart == Entity.Null || !em.Exists(placeStorageOrPart) || placeStorageOrPart == terminal) return;
            em.DestroyEntity(placeStorageOrPart);
            Refresh(em, terminal);
        }

        /// <summary>
        /// Takes a place away as its undo does: track it made a loading track is ordinary again, in all the pieces it was cut
        /// into since, unless another place stands there or it was given another role; and the connection it brought is taken back. Returns the cents of its
        /// price that stay spent: the connection's, when another place beside a track uses it now.
        /// </summary>
        public static long UndoPlace(EntityManager em, Entity place)
        {
            LoadingPlace p = em.GetComponentData<LoadingPlace>(place);
            ulong id = PersistentIds.Of(em, place);
            YardConnection brought = em.HasComponent<FreightConnectionFromPlace>(place) ? em.GetComponentData<FreightConnectionFromPlace>(place).Connection : YardConnection.None;
            Remove(em, place);
            long kept = 0;
            if (brought != YardConnection.None && em.Exists(p.Terminal))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(p.Terminal);
                bool used = FreightQueries.Of<LoadingPlace>(em, p.Terminal).Exists(e => em.GetComponentData<LoadingPlace>(e).Host != LoadingHost.Ground);
                if (used || t.Connection != brought)
                {
                    kept = FreightPartChecks.ConnectionCents(brought);
                }
                else
                {
                    t.Connection = YardConnection.None;
                    em.SetComponentData(p.Terminal, t);
                }
            }

            TakeRoleBack(em, id);
            return kept;
        }

        static void TakeRoleBack(EntityManager em, ulong place)
        {
            var left = new List<Entity>();
            foreach (Entity segment in FreightQueries.All<FreightRoleFromPlace>(em))
            {
                if (em.GetComponentData<FreightRoleFromPlace>(segment).Place != place) continue;
                left.Clear();
                FreightQueries.PlacesOn(em, segment, left);
                // A place that stays needs the track now; its own undo gives it back.
                if (left.Count > 0) PutRole(em, segment, FreightQueries.RoleOf(em, segment), PersistentIds.Of(em, left[0]));
                else PutRole(em, segment, FreightTrackRole.None);
            }

            FreightQueries.Changed();
        }

        /// <summary>The terminal a part put at a point would join, or <see cref="Entity.Null"/> for a new one.</summary>
        public static Entity TerminalNear(EntityManager em, float2 at, float reach) =>
            FreightQueries.Joins(em, new List<Rect2> { new Rect2(at, new float2(0f, 1f), new float2(0.01f, 0.01f)) }, reach, parcelsToo: true);

        /// <summary>A new terminal, open the usual hours, its train the game's to pick; null when every number is used.</summary>
        internal static Entity NewTerminal(EntityManager em, long firmBuilding)
        {
            int number = FreightNumbers.Take(em);
            if (number == 0) return Entity.Null;
            OpeningHours hours = TerminalBudget.DefaultHours;
            Entity e = New(em, new FreightTerminal
            {
                Number = number, FirmBuilding = firmBuilding, OpenMinute = (ushort)hours.OpenMinute, CloseMinute = (ushort)hours.CloseMinute, Days = (byte)hours.Days,
                Connection = firmBuilding != 0 ? YardConnection.GroundFrame : YardConnection.None,
            }, "Freight terminal");
            em.AddComponentData(e, new FreightTerminalTrain { Automatic = 1 });
            return e;
        }

        /// <summary>The longest pair of ids <see cref="FreightTerminalTrain.Train"/> holds, with the bar between them, UTF-8 bytes.</summary>
        public const int MaxTrainBytes = 509;

        /// <summary>The train a terminal sends: a locomotive and a wagon by their full ids, kept as "locomotive|wagon"; both empty for the one the game picks.</summary>
        public static void SetTrain(EntityManager em, Entity terminal, string loco, string wagon)
        {
            bool automatic = string.IsNullOrEmpty(loco) || string.IsNullOrEmpty(wagon);
            var train = new FreightTerminalTrain { Automatic = (byte)(automatic ? 1 : 0) };
            if (!automatic) train.Train = loco + "|" + wagon;
            if (em.HasComponent<FreightTerminalTrain>(terminal)) em.SetComponentData(terminal, train);
            else em.AddComponentData(terminal, train);
            FreightQueries.Changed();
        }

        public static void SetHours(EntityManager em, Entity terminal, OpeningHours hours)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            t.OpenMinute = (ushort)hours.OpenMinute;
            t.CloseMinute = (ushort)hours.CloseMinute;
            t.Days = hours.Days;
            em.SetComponentData(terminal, t);
            FreightQueries.Changed();
        }

        public static void SetConnection(EntityManager em, Entity terminal, YardConnection connection)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            t.Connection = connection;
            em.SetComponentData(terminal, t);
            FreightQueries.Changed();
        }

        public static void Rename(EntityManager em, Entity terminal, string name)
        {
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            t.Name = name;
            em.SetComponentData(terminal, t);
            FreightQueries.Changed();
        }

        internal static Entity FirmsTerminal(EntityManager em, long firmBuilding)
        {
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em))
            {
                if (em.GetComponentData<FreightTerminal>(e).FirmBuilding == firmBuilding) return e;
            }

            return Entity.Null;
        }

        static Entity New<T>(EntityManager em, in T data, string name) where T : unmanaged, IComponentData
        {
            Entity e = em.CreateEntity(typeof(T));
            em.SetComponentData(e, data);
            em.SetName(e, name);
            PersistentIds.Assign(em, e);
            return e;
        }

        /// <summary>One that was removed, with the persistent id it had: no other ever gets it.</summary>
        internal static Entity Again<T>(EntityManager em, in T data, ulong id, string name) where T : unmanaged, IComponentData
        {
            Entity e = em.CreateEntity(typeof(T));
            em.SetComponentData(e, data);
            em.SetName(e, name);
            em.AddComponentData(e, new PersistentId { Value = id });
            return e;
        }

        /// <summary>
        /// After an edit of a terminal's parts: it goes when none is left and it is no sorting yard, a converted yard's facility with it, and its gate
        /// point is where its lorries come in now. A converted yard's stays put: bookings name it.
        /// </summary>
        internal static void Refresh(EntityManager em, Entity terminal)
        {
            FreightQueries.Changed();
            if (terminal == Entity.Null || !em.Exists(terminal)) return;
            List<Entity> places = FreightQueries.Of<LoadingPlace>(em, terminal), stores = FreightQueries.Of<FreightStorage>(em, terminal), parts = FreightQueries.Of<TerminalPart>(em, terminal);
            if (places.Count + stores.Count + parts.Count == 0 && em.GetComponentData<FreightTerminal>(terminal).Yard == 0)
            {
                Entity yard = em.GetComponentData<FreightTerminal>(terminal).Facility;
                em.DestroyEntity(terminal);
                // Else it would be an old yard again.
                Transport.TransportEditor.Remove(em, yard);
                return;
            }

            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            if (t.Facility != Entity.Null) return;
            float2 gate;
            Entity gates = parts.Find(e => em.GetComponentData<TerminalPart>(e).Kind == TerminalPartKind.Gate);
            Entity docks = places.Find(e => em.GetComponentData<LoadingPlace>(e).Host == LoadingHost.Ground);
            if (gates != Entity.Null)
            {
                gate = em.GetComponentData<TerminalPart>(gates).Centre;
            }
            else if (docks != Entity.Null)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(docks);
                Rect2 r = FreightQueries.GroundOf(p.Centre, p.Size, p.Yaw);
                gate = r.Centre + r.Forward * r.HalfSize.y;
            }
            else if (places.Count + stores.Count == 0)
            {
                gate = t.YardAt;
            }
            else
            {
                gate = FreightQueries.Middle(em, places.Count > 0 ? places[0] : stores[0]).xz;
            }

            t.GateX = (int)math.round(gate.x);
            t.GateZ = (int)math.round(gate.y);
            em.SetComponentData(terminal, t);
        }

        internal static float2 Round(float2 v) => new float2(FreightSpans.Round(v.x), FreightSpans.Round(v.y));

        static (float2 centre, float2 size, float yaw) Placed(in Rect2 r) =>
            (Round(r.Centre), Round(r.HalfSize * 2f), FreightSpans.Round(math.degrees(math.atan2(r.Forward.x, r.Forward.y))));

        /// <summary>
        /// Terminals whose old yard was taken away (bulldozed, or by a disaster) lose what they had of it, and its gate with
        /// it; what the player drew there since stays, a terminal like any other.
        /// </summary>
        internal static void FollowFacilities(EntityManager em)
        {
            foreach (Entity terminal in FreightQueries.All<FreightTerminal>(em))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
                if (t.Facility == Entity.Null || (em.Exists(t.Facility) && em.HasComponent<Transport.TransportFacility>(t.Facility))) continue;
                t.Facility = Entity.Null;
                t.LegacyAccess = 0;
                em.SetComponentData(terminal, t);
                List<Entity> places = FreightQueries.Of<LoadingPlace>(em, terminal), stores = FreightQueries.Of<FreightStorage>(em, terminal);
                List<Entity> old = places.FindAll(e => (em.GetComponentData<LoadingPlace>(e).Flags & PlaceFlags.Legacy) != 0);
                old.AddRange(stores.FindAll(e => (em.GetComponentData<FreightStorage>(e).Flags & PlaceFlags.Legacy) != 0));
                if (old.Count == places.Count + stores.Count) old.AddRange(FreightQueries.Of<TerminalPart>(em, terminal));
                foreach (Entity e in old) Remove(em, e);
                Refresh(em, terminal);
            }
        }

        // ---------------------------------------------------------------- edits of the track, called by the road editor

        /// <summary>Takes the role and the loading places off a segment about to be split; null when it has neither. The places stay, without a track, until they are put back.</summary>
        public static FreightTaken TakeFrom(EntityManager em, Entity segment)
        {
            var places = new List<Entity>();
            FreightQueries.PlacesOn(em, segment, places);
            FreightTrackRole role = FreightQueries.RoleOf(em, segment);
            if (places.Count == 0 && role == FreightTrackRole.None && !em.HasBuffer<FreightRoleChange>(segment)) return null;
            var taken = new FreightTaken { Role = role, RoleFrom = em.HasComponent<FreightRoleFromPlace>(segment) ? em.GetComponentData<FreightRoleFromPlace>(segment).Place : 0 };
            foreach (Entity e in places)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                taken.Places.Add(p);
                taken.Ids.Add(PersistentIds.Of(em, e));
                taken.Entities.Add(e);
                p.Segment = Entity.Null;
                em.SetComponentData(e, p);
            }

            if (em.HasBuffer<FreightRoleChange>(segment))
            {
                foreach (FreightRoleChange c in em.GetBuffer<FreightRoleChange>(segment, true)) taken.Changes.Add(c);
            }

            return taken;
        }

        static void PutBack(EntityManager em, FreightTaken taken, Entity segment, bool withPrices)
        {
            foreach (FreightRoleChange c in taken.Changes)
            {
                FreightRoleChange change = c;
                if (!withPrices) change.PaidCents = 0;
                FreightBuilds.Note(em, segment, change);
            }
        }

        /// <summary>
        /// Puts what <see cref="TakeFrom"/> took on the two pieces of a segment cut <paramref name="splitAt"/> metres along
        /// its <paramref name="length"/>: a place across the cut is a place on each side, together as long as before. One with a
        /// single position (a crane) cannot be two: it stays on the longer side, as long as there is room.
        /// </summary>
        public static void CarryOverSplit(EntityManager em, FreightTaken taken, float splitAt, float length, Entity left, float leftLength, Entity right, float rightLength)
        {
            if (taken == null) return;
            PutRole(em, left, taken.Role, taken.RoleFrom);
            PutRole(em, right, taken.Role, taken.RoleFrom);
            PutBack(em, taken, left, true);
            PutBack(em, taken, right, false);
            for (int i = 0; i < taken.Places.Count; i++)
            {
                LoadingPlace p = taken.Places[i];
                Entity e = taken.Entities[i];
                List<PlaceSpan> spans = FreightSpans.Split(p.From, p.To, splitAt, length, leftLength, rightLength);
                LoadingPlace first = p;
                if (spans.Count > 1)
                {
                    // As many positions as before, whichever way they were counted.
                    int positions = p.Positions > 0 ? p.Positions : FreightPlaceRules.Current.Of(p.Kind)?.Positions(p.To - p.From) ?? 1;
                    (int a, int b) = FreightSpans.SharePositions(positions, spans[0].Share);
                    if (positions == 1)
                    {
                        spans.RemoveAt(a > 0 ? 1 : 0);
                        first.Positions = 1;
                        if (em.HasComponent<FreightPlaceResize>(e)) em.RemoveComponent<FreightPlaceResize>(e);
                    }
                    else
                    {
                        first.Positions = (ushort)a;
                        p.Positions = (ushort)b;
                    }
                }

                first.Segment = spans[0].OnLeft ? left : right;
                first.From = spans[0].From;
                first.To = spans[0].To;
                if (spans.Count > 1)
                {
                    LoadingPlace second = p;
                    second.Segment = spans[1].OnLeft ? left : right;
                    second.From = spans[1].From;
                    second.To = spans[1].To;
                    double share = spans[0].Share;
                    (first.ValueCents, second.ValueCents) = FreightSpans.Share(p.ValueCents, share);
                    (first.PaidCents, second.PaidCents) = FreightSpans.Share(p.PaidCents, share);
                    Entity other = New(em, second, "Loading place");
                    if (em.HasComponent<FreightPlaceResize>(e)) em.RemoveComponent<FreightPlaceResize>(e);   // its ends then were on the whole track
                    if (em.HasComponent<NetworkBuilt>(e))
                    {
                        NetworkBuilt built = em.GetComponentData<NetworkBuilt>(e), rest = built;
                        if (built.PaidCents > 0) (built.PaidCents, rest.PaidCents) = FreightSpans.Share(built.PaidCents, share);
                        em.SetComponentData(e, built);
                        em.AddComponentData(other, rest);
                    }
                }

                // On the second piece it is measured from another end.
                if (!spans[0].OnLeft && em.HasComponent<FreightPlaceResize>(e)) em.RemoveComponent<FreightPlaceResize>(e);
                em.SetComponentData(e, first);
            }

            FreightQueries.Changed();
        }

        /// <summary>Puts what was on two segments on the one they were joined into, the second running on from the first.</summary>
        public static void CarryOverJoin(EntityManager em, FreightTaken first, FreightTaken second, float firstLength, Entity joined)
        {
            if (first == null && second == null) return;
            ulong from = first?.RoleFrom ?? 0;
            PutRole(em, joined, FreightSpans.Join(first?.Role ?? FreightTrackRole.None, second?.Role ?? FreightTrackRole.None), from == (second?.RoleFrom ?? 0) ? from : 0);
            void Put(FreightTaken taken, float shift)
            {
                if (taken == null) return;
                for (int i = 0; i < taken.Places.Count; i++)
                {
                    LoadingPlace p = taken.Places[i];
                    p.Segment = joined;
                    p.From = FreightSpans.Round(p.From + shift);
                    p.To = FreightSpans.Round(p.To + shift);
                    if (shift > 0f && em.HasComponent<FreightPlaceResize>(taken.Entities[i])) em.RemoveComponent<FreightPlaceResize>(taken.Entities[i]);
                    em.SetComponentData(taken.Entities[i], p);
                }
            }

            Put(first, 0f);
            Put(second, firstLength);
            if (first != null) PutBack(em, first, joined, true);
            if (second != null) PutBack(em, second, joined, true);
            var places = new List<Entity>();
            FreightQueries.PlacesOn(em, joined, places);
            // A place keeps the track it needs, whatever the other piece was for.
            if (places.Count > 0 && FreightQueries.RoleOf(em, joined) == FreightTrackRole.None) PutRole(em, joined, FreightTrackRole.Loading);
            FreightQueries.Changed();
        }

        /// <summary>
        /// Puts the loading places <see cref="TakeFrom"/> took off the track <paramref name="old"/> beside the segments
        /// <paramref name="laid"/> in its place, each square across on the nearest; with none left they go. The changes of role
        /// its undo may take back go onto every one of them, what they cost onto the first. The role itself is the caller's to give.
        /// </summary>
        public static void CarryOverTo(EntityManager em, FreightTaken taken, in Bezier3 old, IReadOnlyList<Entity> laid)
        {
            if (taken == null) return;
            var arc = new ArcLength(old);
            for (int i = 0; i < taken.Places.Count; i++)
            {
                LoadingPlace p = taken.Places[i];
                Entity e = taken.Entities[i];
                if (!em.Exists(e)) continue;
                Entity on = Stations.StationEditor.NearestOf(em, laid, old.Position(arc.TAt((p.From + p.To) * 0.5f)));
                if (on == Entity.Null)
                {
                    Remove(em, e);
                    continue;
                }

                float2 span = PlatformSpans.Onto(old, p.From, p.To, em.GetComponentData<RoadSegment>(on).Curve, out bool reversed);
                p.Segment = on;
                p.From = FreightSpans.Round(span.x);
                p.To = FreightSpans.Round(span.y);
                if (reversed) p.Side = (sbyte)-p.Side;
                em.SetComponentData(e, p);
                if (em.HasComponent<FreightPlaceResize>(e)) em.RemoveComponent<FreightPlaceResize>(e);   // its ends then were on the old track
                if (FreightQueries.RoleOf(em, on) == FreightTrackRole.None) PutRole(em, on, FreightTrackRole.Loading);
            }

            bool first = true;
            foreach (Entity e in laid)
            {
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                PutBack(em, taken, e, first);
                first = false;
            }

            FreightQueries.Changed();
        }

        /// <summary>A segment is about to go: the loading places still beside it go with it.</summary>
        public static void SegmentGone(EntityManager em, Entity segment)
        {
            var places = new List<Entity>();
            FreightQueries.PlacesOn(em, segment, places);
            foreach (Entity e in places) Remove(em, e);
            if (FreightQueries.RoleOf(em, segment) != FreightTrackRole.None) FreightQueries.Changed();
        }
    }
}
