using System.Collections.Generic;
using OpenSquare.Core.Saving;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car parks, bus depots, bus stops and bus lines. Parked cars are saved
    /// with the traffic (<see cref="Traffic.TrafficSaveSection"/>), the lines'
    /// vehicles, riders and queues in <see cref="TransitRunsSaveSection"/>.
    /// Version 2 adds each line's shape, bus type, operator and timetable
    /// (version 1 lines load as loops of city buses on the standard timetable);
    /// version 3 each line's own timetable, period by period; version 4 each
    /// line's colour (older lines load with none, so they keep their number's);
    /// version 5 the player's fares and fare zones (<see cref="FareState"/>;
    /// older games load with the ruleset's fares and no zones); version 6 where
    /// a coach line leaves the map and how far it goes (<see cref="BusLine.OutsideAt"/>,
    /// <see cref="BusLine.OutsideKm"/>; older lines stay in town); version 7 the
    /// fleet, every operator's vehicles (<see cref="Core.Transit.TransitFleet"/>,
    /// issue #188; an older game's lines get their vehicles handed over new,
    /// free, on loading); version 8 each line's mixed fleet, the other vehicle
    /// types it runs and how many (<see cref="BusLineVehicleMix"/>, issue #190;
    /// older lines run their own type only); version 9 each fleet vehicle's
    /// battery charge and the batteries' clock (<see cref="Core.Transit.TransitFleet.Format"/> 2,
    /// issue #189; older games load every battery full); version 10 the fleet's
    /// auto-replace rules (<see cref="Core.Transit.TransitFleet.Format"/> 3,
    /// issue #719; older games have none); version 11 bus stops stand at their
    /// road's level (issue #824; the format is unchanged: an older game's stops
    /// left below a bridge deck or above a tunnel are moved to it when both rules
    /// of a stop pass there, else reported); version 12 each car park's,
    /// depot's and stop's build day and what the city paid (<see cref="Core.Networks.NetworkBuilt"/>,
    /// issue #902), for undo; older ones load without, so they cannot be undone;
    /// version 13 the train each freight yard sends out, when the player chose one
    /// (<see cref="FreightYardTrain"/>, issue #919; older yards send the container train);
    /// version 14 the gauge and power the player set for a freight yard
    /// (<see cref="FreightYardTrack"/>, issue #919; older yards take the track nearest them);
    /// version 15 the park-and-ride ticket price in the player's fares
    /// (<see cref="Core.Transit.FarePolicy.ParkAndRideTicketCents"/>, issue #720;
    /// older games keep the ruleset's); version 16 the top speed the player set for
    /// a train line (<see cref="BusLine.TopSpeedKmh"/>, issue #1002; older lines have none);
    /// version 17 a line's own stops for the way back (<see cref="BusLineReturnStop"/>, issue #1321; older
    /// lines find the stops across the street when the lines are built, as new ones do);
    /// version 18 the lines the player turned headway holding off for (<see cref="BusLine.HoldingOff"/>,
    /// issue #718; older lines hold, as they did);
    /// version 19 the platform each line calls at at each stop and which the player pinned (<see cref="LineCall"/>,
    /// issue #1392; older lines have none chosen, and the game picks them when the lines are next built);
    /// version 20 the near end of the lines with both ends beyond the map (<see cref="BusLine.NearAt"/>, issue #1414), and the
    /// train of those that carry goods (<see cref="FreightYardTrain"/>, on the line); older lines have a depot and one end at most.
    /// </summary>
    [SaveSection]
    public sealed class TransportSaveSection : SaveSection
    {
        public override string Id => "transport.facilities";
        public override int Version => 20;

        /// <summary>After the roads and utilities they stand beside.</summary>
        public override int Order => 160;

        public override ComponentType[] OwnedComponents => new[]
        {
            ComponentType.ReadOnly<TransportFacility>(),
            ComponentType.ReadOnly<BusLine>(),
        };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            TransportNetworks networks = TransportEditor.GetNetworks(em);
            w.Out.Write(networks.Version);
            w.Out.Write(networks.NextLineNumber);

            List<Entity> facilities = w.Owned(ComponentType.ReadOnly<TransportFacility>());
            w.Out.Write(facilities.Count);
            foreach (Entity e in facilities)
            {
                TransportFacility f = em.GetComponentData<TransportFacility>(e);
                w.WriteOwned(e);
                w.Out.Write(f.Type.ToString());
                w.Write(f.Position);
                w.Out.Write(f.Yaw);
                w.Out.Write(f.Levels);
                w.Out.Write(f.CostCents);
                Core.Networks.NetworkBuilt.Write(w.Out, em, e); // version 12 (#902)
            }

            List<Entity> lines = w.Owned(ComponentType.ReadOnly<BusLine>());
            w.Out.Write(lines.Count);
            foreach (Entity e in lines)
            {
                BusLine line = em.GetComponentData<BusLine>(e);
                w.WriteOwned(e);
                w.Out.Write(line.Number);
                w.WriteEntity(line.Depot);
                w.Out.Write(line.Buses);
                w.Out.Write(line.Shape);
                w.Out.Write(line.VehicleType.ToString());
                w.Out.Write(line.Operator.ToString());
                w.Out.Write(line.PeakMinutes);
                w.Out.Write(line.OffPeakMinutes);
                w.Out.Write(line.Colour);
                w.Out.Write(line.OutsideAt.x);
                w.Out.Write(line.OutsideAt.y);
                w.Out.Write(line.OutsideKm);
                if (em.HasBuffer<BusLinePeriod>(e))
                {
                    DynamicBuffer<BusLinePeriod> periods = em.GetBuffer<BusLinePeriod>(e, true);
                    w.Out.Write(periods.Length);
                    foreach (BusLinePeriod p in periods)
                    {
                        w.Out.Write(p.Day);
                        w.Out.Write(p.ClockFace);
                        w.Out.Write(p.StartMinute);
                        w.Out.Write(p.EndMinute);
                        w.Out.Write(p.HeadwaySeconds);
                    }
                }
                else
                {
                    w.Out.Write(0);
                }

                DynamicBuffer<BusLineStop> stops = em.GetBuffer<BusLineStop>(e, true);
                w.Out.Write(stops.Length);
                foreach (BusLineStop s in stops)
                {
                    w.WriteEntity(s.Stop);
                }

                // Version 8: the mixed fleet (issue #190).
                List<(string type, int count)> mix = TransportEditor.MixOf(em, e);
                w.Out.Write(mix.Count);
                foreach ((string type, int count) in mix)
                {
                    w.Out.Write(type);
                    w.Out.Write(count);
                }
            }

            WriteFares(w, em);

            // Version 7: the fleet (issue #188).
            TransportSystem transport = TransportSystem.Of(em.World);
            w.Out.Write(transport != null);
            transport?.WriteFleet(w.Out);

            // Version 13: the freight yards' own trains (#919), in facility order.
            var chosen = new List<Entity>();
            foreach (Entity e in facilities)
            {
                if (em.HasComponent<FreightYardTrain>(e)) chosen.Add(e);
            }

            w.Out.Write(chosen.Count);
            foreach (Entity e in chosen)
            {
                FreightYardTrain train = em.GetComponentData<FreightYardTrain>(e);
                w.WriteEntity(e);
                w.Out.Write(train.Locomotive.ToString());
                w.Out.Write(train.Wagons.ToString());
            }

            // Version 14: the freight yards' own track (#919), in facility order.
            var set = new List<Entity>();
            foreach (Entity e in facilities)
            {
                if (em.HasComponent<FreightYardTrack>(e)) set.Add(e);
            }

            w.Out.Write(set.Count);
            foreach (Entity e in set)
            {
                FreightYardTrack track = em.GetComponentData<FreightYardTrack>(e);
                w.WriteEntity(e);
                w.Out.Write(track.GaugeMm);
                w.Out.Write((byte)((track.Wired ? 1 : 0) | (track.ThirdRail ? 2 : 0)));
            }

            // Version 16: train lines' top speeds (#1002), in line order, only those that have one.
            var limited = new List<Entity>();
            foreach (Entity e in lines)
            {
                if (em.GetComponentData<BusLine>(e).TopSpeedKmh > 0) limited.Add(e);
            }

            w.Out.Write(limited.Count);
            foreach (Entity e in limited)
            {
                w.WriteEntity(e);
                w.Out.Write(em.GetComponentData<BusLine>(e).TopSpeedKmh);
            }

            // Version 17: lines' own stops for the way back (#1321), in line order, only those that have them.
            var ownWayBack = new List<Entity>();
            foreach (Entity e in lines)
            {
                if (em.HasBuffer<BusLineReturnStop>(e)) ownWayBack.Add(e);
            }

            w.Out.Write(ownWayBack.Count);
            foreach (Entity e in ownWayBack)
            {
                DynamicBuffer<BusLineReturnStop> back = em.GetBuffer<BusLineReturnStop>(e, true);
                w.WriteEntity(e);
                w.Out.Write(back.Length);
                foreach (BusLineReturnStop s in back) w.WriteEntity(s.Stop);
            }

            // Version 18: lines with headway holding off (#718), in line order.
            var notHolding = new List<Entity>();
            foreach (Entity e in lines)
            {
                if (!em.GetComponentData<BusLine>(e).HoldsHeadways) notHolding.Add(e);
            }

            w.Out.Write(notHolding.Count);
            foreach (Entity e in notHolding) w.WriteEntity(e);

            // Version 19: the platform of each call (#1392), in line order, only lines that have any.
            var atPlatforms = new List<Entity>();
            foreach (Entity e in lines)
            {
                if (em.HasBuffer<LineCall>(e) && em.GetBuffer<LineCall>(e, true).Length > 0) atPlatforms.Add(e);
            }

            w.Out.Write(atPlatforms.Count);
            foreach (Entity e in atPlatforms)
            {
                DynamicBuffer<LineCall> calls = em.GetBuffer<LineCall>(e, true);
                w.WriteEntity(e);
                w.Out.Write(calls.Length);
                foreach (LineCall c in calls)
                {
                    w.WriteEntityOrGone(c.Stop);
                    w.WriteEntityOrGone(c.Platform);
                    w.WriteEntityOrGone(c.PlatformBack);
                    w.Out.Write((byte)c.Flags);
                }
            }

            // Version 20: lines with both ends beyond the map (#1414), in line order.
            var through = new List<Entity>();
            foreach (Entity e in lines)
            {
                if (em.GetComponentData<BusLine>(e).IsThrough) through.Add(e);
            }

            w.Out.Write(through.Count);
            foreach (Entity e in through)
            {
                BusLine line = em.GetComponentData<BusLine>(e);
                FreightYardTrain train = em.HasComponent<FreightYardTrain>(e) ? em.GetComponentData<FreightYardTrain>(e) : default;
                w.WriteEntity(e);
                w.Out.Write(line.NearAt.x);
                w.Out.Write(line.NearAt.y);
                w.Out.Write(line.NearKm);
                w.Out.Write(train.Locomotive.ToString());
                w.Out.Write(train.Wagons.ToString());
            }
        }

        static void WriteFares(SaveWriter w, EntityManager em)
        {
            Core.Transit.FarePolicy fares = FareState.Policy(em);
            w.Out.Write(fares != null);
            if (fares == null)
            {
                return;
            }

            w.Out.Write(fares.Custom);
            w.Out.Write(fares.SingleCents);
            w.Out.Write(fares.MonthlyPassCents);
            w.Out.Write(fares.PerZoneCents);
            w.Out.Write(fares.Zones?.CentreX ?? 0f);
            w.Out.Write(fares.Zones?.CentreZ ?? 0f);
            int rings = fares.Zones?.Rings.Count ?? 0;
            w.Out.Write(rings);
            for (int i = 0; i < rings; i++)
            {
                w.Out.Write(fares.Zones.Rings[i]);
            }

            // Version 15 (issue #720).
            w.Out.Write(fares.ParkAndRideTicketCents);
        }

        static void ReadFares(SaveReader r)
        {
            if (!r.In.ReadBoolean())
            {
                return;
            }

            var fares = new Core.Transit.FarePolicy
            {
                Custom = r.In.ReadBoolean(),
                SingleCents = r.In.ReadInt64(),
                MonthlyPassCents = r.In.ReadInt64(),
                PerZoneCents = r.In.ReadInt64(),
            };
            var zones = new Core.Transit.FareZones { CentreX = r.In.ReadSingle(), CentreZ = r.In.ReadSingle() };
            int rings = r.In.ReadInt32();
            for (int i = 0; i < rings; i++)
            {
                zones.Rings.Add(r.In.ReadSingle());
            }

            fares.Zones = rings > 0 ? zones : null;
            // Version 15 (issue #720): the park-and-ride ticket; older games keep the ruleset's.
            fares.ParkAndRideTicketCents = r.Version >= 15 ? r.In.ReadInt64() : Core.Transit.FarePolicy.RulesetTicket;
            FareState.Set(r.EntityManager, fares);
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            Entity networks = TransportEditor.GetOrCreateNetworks(em);
            em.SetComponentData(networks, new TransportNetworks
            {
                Version = r.In.ReadUInt32(),
                NextLineNumber = r.In.ReadInt32(),
            });

            int facilities = r.In.ReadInt32();
            for (int i = 0; i < facilities; i++)
            {
                Entity e = r.ReadEntity();
                em.AddComponentData(e, new TransportFacility
                {
                    Type = new FixedString64Bytes(r.In.ReadString()),
                    Position = r.ReadFloat3(),
                    Yaw = r.In.ReadSingle(),
                    Levels = r.In.ReadByte(),
                    CostCents = r.In.ReadInt64(),
                });

                if (r.Version >= 12)
                {
                    Core.Networks.NetworkBuilt.Read(r.In, em, e);
                }
            }

            int lines = r.In.ReadInt32();
            for (int i = 0; i < lines; i++)
            {
                Entity e = r.ReadEntity();
                var line = new BusLine { Number = r.In.ReadInt32(), Depot = r.ReadEntity(), Buses = r.In.ReadInt32() };
                if (r.Version >= 2)
                {
                    line.Shape = r.In.ReadByte();
                    line.VehicleType = new FixedString32Bytes(r.In.ReadString());
                    line.Operator = new FixedString32Bytes(r.In.ReadString());
                    line.PeakMinutes = r.In.ReadUInt16();
                    line.OffPeakMinutes = r.In.ReadUInt16();
                }

                if (r.Version >= 4)
                {
                    line.Colour = r.In.ReadInt32();
                }

                if (r.Version >= 6)
                {
                    line.OutsideAt = new Unity.Mathematics.float2(r.In.ReadSingle(), r.In.ReadSingle());
                    line.OutsideKm = r.In.ReadUInt16();
                }

                em.AddComponentData(e, line);
                if (r.Version >= 3)
                {
                    int periodCount = r.In.ReadInt32();
                    if (periodCount > 0)
                    {
                        DynamicBuffer<BusLinePeriod> periods = em.AddBuffer<BusLinePeriod>(e);
                        for (int p = 0; p < periodCount; p++)
                        {
                            periods.Add(new BusLinePeriod
                            {
                                Day = r.In.ReadByte(),
                                ClockFace = r.In.ReadBoolean(),
                                StartMinute = r.In.ReadUInt16(),
                                EndMinute = r.In.ReadUInt16(),
                                HeadwaySeconds = r.In.ReadInt32(),
                            });
                        }
                    }
                }

                int count = r.In.ReadInt32();
                DynamicBuffer<BusLineStop> stops = em.AddBuffer<BusLineStop>(e);
                for (int s = 0; s < count; s++)
                {
                    stops.Add(new BusLineStop { Stop = r.ReadEntity() });
                }

                if (r.Version >= 8)
                {
                    int mixCount = r.In.ReadInt32();
                    if (mixCount > 0)
                    {
                        DynamicBuffer<BusLineVehicleMix> mix = em.AddBuffer<BusLineVehicleMix>(e);
                        for (int m = 0; m < mixCount; m++)
                        {
                            mix.Add(new BusLineVehicleMix { VehicleType = new FixedString32Bytes(r.In.ReadString()), Count = r.In.ReadInt32() });
                        }
                    }
                }
            }

            // The networks singleton outlives loads: drop the fares of the game before.
            FareState.Clear(em);
            if (r.Version >= 5)
            {
                ReadFares(r);
            }

            // The fleet; a game saved before fleets hands its lines' vehicles over, new, at no cost.
            TransportSystem transport = TransportSystem.Of(em.World);
            if (r.Version >= 7 && r.In.ReadBoolean())
            {
                int format = r.Version >= 10 ? 3 : r.Version >= 9 ? 2 : 1;
                if (transport != null)
                {
                    transport.ReadFleet(r.In, format);
                }
                else
                {
                    new Core.Transit.TransitFleet().Read(r.In, format);
                }
            }
            else
            {
                transport?.ReadFleet(null);
            }

            if (r.Version >= 13)
            {
                ReadFreightYardTrains(r);
            }

            if (r.Version >= 14)
            {
                ReadFreightYardTracks(r);
            }

            if (r.Version >= 16)
            {
                ReadTopSpeeds(r);
            }

            if (r.Version >= 17)
            {
                ReadReturnStops(r);
            }

            if (r.Version >= 18)
            {
                ReadHoldingOff(r);
            }

            if (r.Version >= 19)
            {
                ReadLineCalls(r);
            }

            if (r.Version >= 20)
            {
                ReadThroughLines(r);
            }

            if (r.Version < 11)
            {
                // The roads (and landmark decks) load before this section, so each stop's deck is there (#824).
                var refused = new List<string>();
                int moved = TransportEditor.MoveStopsToTheirDecks(em, refused);
                transport?.ReportMovedStops(moved, refused);
            }

            TransportEditor.SettleStopsOnTheGround(em); // #1328

            // Lines the power systems of wave 5 now stop are told in one notice, after the rebuild.
            transport?.ExpectPowerStops();
        }

        /// <summary>The freight yards' own trains (#919); a damaged entry, or one on what is no facility, is dropped.</summary>
        static void ReadFreightYardTrains(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(10, what: "the freight yards' trains");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                string locomotive = r.In.ReadString();
                string wagons = r.In.ReadString();
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<TransportFacility>(e)) continue;
                if (!Core.Transit.FreightTrains.ValidId(locomotive) || !Core.Transit.FreightTrains.ValidId(wagons)) continue;
                em.AddComponentData(e, new FreightYardTrain { Locomotive = locomotive, Wagons = wagons });
            }
        }

        /// <summary>Train lines' top speeds (#1002); a damaged entry, or one on what is no line, is dropped.</summary>
        static void ReadTopSpeeds(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(6, what: "the lines' top speeds");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                ushort kmh = r.In.ReadUInt16();
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<BusLine>(e)) continue;
                if (kmh > Core.Rail.RailSpeedLimits.MaxTopSpeedKmh) continue;
                BusLine line = em.GetComponentData<BusLine>(e);
                line.TopSpeedKmh = kmh < Core.Rail.RailSpeedLimits.MinKmh ? (ushort)0 : kmh;
                em.SetComponentData(e, line);
            }
        }

        /// <summary>The near ends of lines through the map (#1414) and their goods trains; an entry on what is no line that leaves the map is dropped.</summary>
        static void ReadThroughLines(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(20, what: "the lines through the map");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var at = new Unity.Mathematics.float2(r.In.ReadSingle(), r.In.ReadSingle());
                ushort km = r.In.ReadUInt16();
                string locomotive = r.In.ReadString(), wagons = r.In.ReadString();
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<BusLine>(e)) continue;
                BusLine line = em.GetComponentData<BusLine>(e);
                if (!line.LeavesMap) continue;
                line.NearAt = at;
                line.NearKm = (ushort)Core.Transit.OutsideLinks.ClampKm(line.Mode, km);
                em.SetComponentData(e, line);
                if (!Core.Transit.FreightTrains.ValidId(locomotive) || !Core.Transit.FreightTrains.ValidId(wagons)) continue;
                em.AddComponentData(e, new FreightYardTrain { Locomotive = locomotive, Wagons = wagons });
            }
        }

        /// <summary>Lines the player turned headway holding off for (#718); an entry on what is no line is dropped.</summary>
        static void ReadHoldingOff(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8, what: "the lines not holding headways");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<BusLine>(e)) continue;
                BusLine line = em.GetComponentData<BusLine>(e);
                line.HoldingOff = 1;
                em.SetComponentData(e, line);
            }
        }

        /// <summary>
        /// The platform of each line's calls (#1392). The platforms load after this section (<c>transport.platforms</c>),
        /// so they are kept as read and checked when the lines are built (<c>LinePlatforms.Refresh</c>: one gone or no
        /// platform is chosen again); an entry on what is no line is dropped.
        /// </summary>
        static void ReadLineCalls(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(12, what: "the lines' platforms");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                int length = r.ReadCount(25, what: "a line's platforms");
                var calls = new List<LineCall>(length);
                for (int k = 0; k < length; k++)
                {
                    Entity stop = r.ReadEntity();
                    Entity there = r.ReadEntity();
                    Entity back = r.ReadEntity();
                    var flags = (LineCallFlags)(r.In.ReadByte() & (byte)(LineCallFlags.Pinned | LineCallFlags.PinnedBack));
                    calls.Add(new LineCall { Stop = stop, Platform = there, PlatformBack = back, Flags = flags });
                }

                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<BusLine>(e)) continue;
                DynamicBuffer<LineCall> buffer = em.HasBuffer<LineCall>(e) ? em.GetBuffer<LineCall>(e) : em.AddBuffer<LineCall>(e);
                buffer.Clear();
                foreach (LineCall c in calls) buffer.Add(c);
            }
        }

        /// <summary>Lines' own stops for the way back (#1321); stops that are gone are left out, and fewer than two are none.</summary>
        static void ReadReturnStops(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8, what: "the lines' ways back");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                int length = r.ReadCount(4, what: "a line's way back");
                var stops = new List<Entity>();
                for (int k = 0; k < length; k++)
                {
                    Entity stop = r.ReadEntity();
                    if (stop != Entity.Null && em.Exists(stop) && em.HasComponent<TransportFacility>(stop)) stops.Add(stop);
                }

                if (stops.Count < 2 || e == Entity.Null || !em.Exists(e) || !em.HasComponent<BusLine>(e)) continue;
                DynamicBuffer<BusLineReturnStop> back = em.HasBuffer<BusLineReturnStop>(e) ? em.GetBuffer<BusLineReturnStop>(e) : em.AddBuffer<BusLineReturnStop>(e);
                back.Clear();
                foreach (Entity stop in stops) back.Add(new BusLineReturnStop { Stop = stop });
            }
        }

        /// <summary>The freight yards' own track (#919); a damaged entry, or one on what is no facility, is dropped.</summary>
        static void ReadFreightYardTracks(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(6, what: "the freight yards' track");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                int gauge = r.In.ReadInt32();
                byte flags = r.In.ReadByte();
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<TransportFacility>(e)) continue;
                if (gauge < Core.Transit.YardTrack.MinGaugeMm || gauge > Core.Transit.YardTrack.MaxGaugeMm) continue;
                em.AddComponentData(e, new FreightYardTrack { GaugeMm = gauge, Wired = (flags & 1) != 0, ThirdRail = (flags & 2) != 0 });
            }
        }

        public override void ReadMissing(SaveReader r)
        {
            TransportEditor.GetOrCreateNetworks(r.EntityManager);
            FareState.Clear(r.EntityManager);
            TransportSystem.Of(r.EntityManager.World)?.ReadFleet(null);
        }
    }
}
