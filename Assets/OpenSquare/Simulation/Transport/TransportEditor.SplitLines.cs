using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// On a <see cref="BusLine"/> the player split in two while its way was cut (#1816), or runs from another depot while only
    /// the way to its own is: the line of its second part, and what the whole line was, to join them again. Saved by <see cref="SplitLineSaveSection"/>.
    /// </summary>
    public struct SplitLine : IComponentData
    {
        /// <summary>The number of the line that runs the second part; 0 when the whole line runs from another depot.</summary>
        public int Second;

        /// <summary>The whole line's depot, shape and way out of the map.</summary>
        public Entity Depot;
        public byte Shape;
        public float2 OutsideAt;
        public ushort OutsideKm;

        /// <summary>How many of the whole line's first stops the first part has, and of its last stops the second.</summary>
        public int FirstStops;
        public int SecondStops;

        /// <summary>The whole line's vehicles, and those each part was given: a depot may have had room for fewer.</summary>
        public int Buses;
        public int FirstBuses;
        public int SecondBuses;
    }

    /// <summary>The whole line's stops, in order, and then its own stops of the way back (<see cref="BusLineReturnStop"/>), if it had any.</summary>
    [InternalBufferCapacity(0)]
    public struct SplitLineStop : IBufferElementData
    {
        public Entity Stop;
        public bool Back;
    }

    // A line whose way is cut, run as two until the repair (#1816, docs/TRANSIT.md "A line whose way is cut").
    public static partial class TransportEditor
    {
        /// <summary>The most depots tried for the parts: the line's own, then the nearest to its stops.</summary>
        const int SplitDepotsTried = 12;

        sealed class SplitPlan
        {
            public LineSplit.Part First, Second;
            public Entity FirstDepot, SecondDepot;
            public int FirstBuses, SecondBuses;

            /// <summary>Whether the second part still leaves the map.</summary>
            public bool Leaves;

            /// <summary>The depot the whole line runs from for now, when one reaches all of it: nothing to split.</summary>
            public Entity WholeDepot;
        }

        /// <summary>
        /// Why line <paramref name="number"/> cannot be split in two where its way is cut, in the player's language or marked
        /// English, or null when it can: every part needs two stops or more and a depot whose vehicles reach them. Where
        /// another depot reaches the whole line, it runs from there instead (<see cref="WholeFromAnother"/>).
        /// </summary>
        public static string SplitReason(EntityManager em, int number) => SplitReason(em, number, out SplitPlan _);

        /// <summary>As above; <paramref name="wholeFromAnother"/> tells that the line stays whole and runs from another depot.</summary>
        public static string SplitReason(EntityManager em, int number, out bool wholeFromAnother)
        {
            string why = SplitReason(em, number, out SplitPlan plan);
            wholeFromAnother = plan != null && plan.WholeDepot != Entity.Null;
            return why;
        }

        static string SplitReason(EntityManager em, int number, out SplitPlan plan)
        {
            plan = null;
            Entity e = FindLine(em, number);
            if (e == Entity.Null) return Translations.Mark("There is no such line.");
            if (SplitOf(em, number) is Entity already && already != Entity.Null)
            {
                return em.GetComponentData<SplitLine>(already).Second == 0
                    ? Translations.Mark("This line runs from another depot already, until its way is open.")
                    : Translations.Mark("This line is split in two already.");
            }

            BusLine line = em.GetComponentData<BusLine>(e);
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
            {
                if (!em.Exists(s.Stop)) return Translations.Mark("There is no way to split this line.");
                stops.Add(s.Stop);
            }

            Traffic.TrafficSystem traffic = em.World?.GetExistingSystemManaged<Traffic.TrafficSystem>();
            TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
            if (traffic == null || !traffic.FollowsRoads || type == null) return Translations.Mark("There is no way to split this line.");
            float2? outside = OutsidePoint(em, line);
            if (CannotReach(em, line.Depot, stops, line.VehicleTypeId, (LineShape)line.Shape, outside) == null)
            {
                return Translations.Mark("This line's way is open: there is nothing to split.");
            }

            List<Entity> depots = SplitDepots(em, e, line, stops, type);
            int whole = LineSplit.WholeFrom(depots.Count, depot => depots[depot] != line.Depot && RoomFor(em, depots[depot], type, e) >= line.Buses &&
                CannotReach(em, depots[depot], stops, line.VehicleTypeId, (LineShape)line.Shape, outside) == null);
            if (whole >= 0)
            {
                plan = new SplitPlan { WholeDepot = depots[whole] };
                return null;
            }

            if (stops.Count < 2 * LineSplit.FewestStops) return Translations.Mark("The line has too few stops to split it in two: it waits for its way to open.");
            bool Try(bool leaves, out LineSplit.Part first, out LineSplit.Part second) => LineSplit.TryPlan(stops.Count, depots.Count,
                (depot, from, count) => CannotReach(em, depots[depot], stops.GetRange(from, count), line.VehicleTypeId, LineShape.TwoWay,
                    leaves && from + count == stops.Count ? outside : null) == null,
                out first, out second);
            bool leaving = outside.HasValue;
            if (!Try(leaving, out LineSplit.Part a, out LineSplit.Part b))
            {
                // Perhaps it is the way out of the map that is cut: in town, then.
                bool inTown = leaving && Try(false, out a, out b);
                leaving = false;
                // TRANSLATORS: Why a line cannot be split in two where its road or track is cut
                if (!inTown) return Translations.Mark("No depot reaches both sides of the cut: the line waits for the repair.");
            }

            (int firstBuses, int secondBuses) = LineSplit.Share(line.Buses, a.Count, b.Count);
            Entity firstDepot = depots[a.Depot], secondDepot = depots[b.Depot];
            if (firstDepot == secondDepot)
            {
                if (RoomFor(em, firstDepot, type, e) < firstBuses + secondBuses) return NoRoom(em, firstDepot);
            }
            else
            {
                firstBuses = math.min(firstBuses, RoomFor(em, firstDepot, type, e));
                secondBuses = math.min(secondBuses, RoomFor(em, secondDepot, type, e));
            }

            plan = new SplitPlan
            {
                First = a, Second = b, FirstDepot = firstDepot, SecondDepot = secondDepot,
                FirstBuses = firstBuses, SecondBuses = secondBuses, Leaves = leaving,
            };
            return null;
        }

        /// <summary>
        /// Splits a line whose way is cut: it keeps its number on the first part, and a new line, its like in everything
        /// else, runs the second. Where another depot reaches all of it, it runs whole from there. <see cref="JoinSplitLines"/> makes them one again when the way is whole. Null, or why not.
        /// </summary>
        public static string SplitLineInTwo(EntityManager em, int number)
        {
            if (SplitReason(em, number, out SplitPlan plan) is string why) return why;
            Entity e = FindLine(em, number);
            BusLine whole = em.GetComponentData<BusLine>(e);
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) stops.Add(s.Stop);
            if (plan.WholeDepot != Entity.Null)
            {
                BusLine moved = whole;
                moved.Depot = plan.WholeDepot;
                em.SetComponentData(e, moved);
                em.AddComponentData(e, new SplitLine { Depot = whole.Depot, Shape = whole.Shape, OutsideAt = whole.OutsideAt, OutsideKm = whole.OutsideKm, FirstStops = stops.Count, Buses = whole.Buses, FirstBuses = whole.Buses });
                DynamicBuffer<SplitLineStop> all = em.AddBuffer<SplitLineStop>(e);
                foreach (Entity stop in stops) all.Add(new SplitLineStop { Stop = stop });
                Bump(em);
                return null;
            }

            var back = new List<Entity>();
            if (em.HasBuffer<BusLineReturnStop>(e))
            {
                foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(e, true)) back.Add(s.Stop);
                em.RemoveComponent<BusLineReturnStop>(e); // the parts use the stops across the street
            }

            Entity networks = GetOrCreateNetworks(em);
            TransportNetworks n = em.GetComponentData<TransportNetworks>(networks);
            Entity other = em.Instantiate(e); // its timetable, fares, colour, name and operator too
            em.RemoveComponent<PersistentId>(other);
            PersistentIds.Assign(em, other);
            if (em.HasBuffer<BusLineVehicleMix>(other)) em.RemoveComponent<BusLineVehicleMix>(other);

            BusLine second = whole;
            second.Number = n.NextLineNumber++;
            second.Colour = whole.ColourRgb;
            second.Depot = plan.SecondDepot;
            second.Buses = plan.SecondBuses;
            second.Shape = (byte)LineShape.TwoWay;
            if (!plan.Leaves) second.OutsideKm = 0;
            em.SetComponentData(networks, n);
            em.SetComponentData(other, second);
            SetStops(em, other, stops.GetRange(plan.Second.From, plan.Second.Count));

            BusLine first = whole;
            first.Depot = plan.FirstDepot;
            first.Buses = plan.FirstBuses;
            first.Shape = (byte)LineShape.TwoWay;
            first.OutsideKm = 0;
            em.SetComponentData(e, first);
            SetStops(em, e, stops.GetRange(plan.First.From, plan.First.Count));

            em.AddComponentData(e, new SplitLine
            {
                Second = second.Number, Depot = whole.Depot, Shape = whole.Shape, OutsideAt = whole.OutsideAt, OutsideKm = whole.OutsideKm,
                FirstStops = plan.First.Count, SecondStops = plan.Second.Count, Buses = whole.Buses, FirstBuses = first.Buses, SecondBuses = second.Buses,
            });
            DynamicBuffer<SplitLineStop> kept = em.AddBuffer<SplitLineStop>(e);
            foreach (Entity stop in stops) kept.Add(new SplitLineStop { Stop = stop });
            foreach (Entity stop in back) kept.Add(new SplitLineStop { Stop = stop, Back = true });

            // A concession's contract goes with the parts (#1412).
            if (CompanyTerms.Current.Line(number, whole.OperatorId) is LineTerms terms)
            {
                (int a, int b) = LineSplit.Share(terms.Buses, plan.First.Count, plan.Second.Count);
                CompanyTerms.Current.SetLine(second.Number, whole.OperatorId, terms.Timetable, b);
                CompanyTerms.Current.SetLine(number, whole.OperatorId, terms.Timetable, a);
            }

            Bump(em);
            return null;
        }

        /// <summary>
        /// Joins the lines split in two whose way is whole again, in line order, and returns their numbers. A part the player
        /// changed or closed since stays as it is: the two are lines of their own from then on.
        /// </summary>
        public static List<int> JoinSplitLines(EntityManager em)
        {
            var joined = new List<int>();
            Traffic.TrafficSystem traffic = em.World?.GetExistingSystemManaged<Traffic.TrafficSystem>();
            if (traffic == null || !traffic.FollowsRoads) return joined;
            foreach ((Entity e, BusLine first) in Lines(em))
            {
                if (!em.HasComponent<SplitLine>(e)) continue;
                SplitLine split = em.GetComponentData<SplitLine>(e);
                var stops = new List<Entity>();
                var back = new List<Entity>();
                bool lost = false;
                foreach (SplitLineStop s in em.GetBuffer<SplitLineStop>(e, true))
                {
                    if (!em.Exists(s.Stop)) lost |= !s.Back;
                    else (s.Back ? back : stops).Add(s.Stop);
                }

                if (split.Second == 0)
                {
                    if (BackToItsDepot(em, e, first, split, stops, lost)) joined.Add(first.Number);
                    continue;
                }

                Entity other = FindLine(em, split.Second);
                if (lost || other == Entity.Null || !em.Exists(split.Depot) || split.FirstStops + split.SecondStops > stops.Count ||
                    !HasStops(em, e, stops, 0, split.FirstStops) || !HasStops(em, other, stops, stops.Count - split.SecondStops, split.SecondStops))
                {
                    em.RemoveComponent<SplitLine>(e);
                    em.RemoveComponent<SplitLineStop>(e);
                    continue;
                }

                BusLine whole = first;
                whole.Depot = split.Depot;
                whole.Shape = split.Shape;
                whole.OutsideAt = split.OutsideAt;
                whole.OutsideKm = split.OutsideKm;
                if (Disasters.DisasterDamage.IsCut(whole.Depot)) continue; // no vehicle leaves it: the parts run on
                if (CannotReach(em, whole.Depot, stops, whole.VehicleTypeId, (LineShape)whole.Shape, OutsidePoint(em, whole)) != null) continue;
                BusLine second = em.GetComponentData<BusLine>(other);
                TransitVehicleType type = TransitVehicleCatalog.Type(whole.VehicleTypeId);
                int gone = second.Depot == whole.Depot ? second.Buses : 0; // its places are free once it is closed
                int room = (type != null ? RoomFor(em, whole.Depot, type, e) : FreeBays(em, whole.Depot, e)) + gone;
                if (room < 1) continue;
                whole.Buses = math.min(LineSplit.Joined(split.Buses, split.FirstBuses, split.SecondBuses, first.Buses, second.Buses), room);

                if (CompanyTerms.Current.Line(whole.Number, whole.OperatorId) is LineTerms terms &&
                    CompanyTerms.Current.Line(second.Number, second.OperatorId) is LineTerms others)
                {
                    CompanyTerms.Current.SetLine(whole.Number, whole.OperatorId, terms.Timetable, terms.Buses + others.Buses);
                }

                CompanyTerms.Current.ForgetLine(second.Number);
                em.DestroyEntity(other);
                em.RemoveComponent<SplitLine>(e);
                em.RemoveComponent<SplitLineStop>(e);
                em.SetComponentData(e, whole);
                SetStops(em, e, stops);
                if (back.Count >= LineSplit.FewestStops)
                {
                    DynamicBuffer<BusLineReturnStop> way = em.AddBuffer<BusLineReturnStop>(e);
                    foreach (Entity stop in back) way.Add(new BusLineReturnStop { Stop = stop });
                }

                Bump(em);
                joined.Add(whole.Number);
            }

            return joined;
        }

        /// <summary>
        /// A line that ran from another depot goes back to its own once that reaches it again and has room. False while it
        /// does not, or when the player changed the line's stops or shape or its depot is gone: it stays as it is then.
        /// </summary>
        static bool BackToItsDepot(EntityManager em, Entity e, BusLine line, in SplitLine split, List<Entity> stops, bool lost)
        {
            bool kept = !lost && em.Exists(split.Depot) && line.Shape == split.Shape && HasStops(em, e, stops, 0, stops.Count);
            if (kept)
            {
                TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
                int room = type != null ? RoomFor(em, split.Depot, type, e) : FreeBays(em, split.Depot, e);
                if (room < line.Buses || Disasters.DisasterDamage.IsCut(split.Depot)) return false;
                if (CannotReach(em, split.Depot, stops, line.VehicleTypeId, (LineShape)line.Shape, OutsidePoint(em, line)) != null) return false;
                line.Depot = split.Depot;
                em.SetComponentData(e, line);
            }

            em.RemoveComponent<SplitLine>(e);
            em.RemoveComponent<SplitLineStop>(e);
            if (kept) Bump(em);
            return kept;
        }

        /// <summary>The first part of the split line <paramref name="number"/> is a part of, or null.</summary>
        static Entity SplitOf(EntityManager em, int number)
        {
            foreach ((Entity e, BusLine line) in Lines(em))
            {
                if (em.HasComponent<SplitLine>(e) && (line.Number == number || em.GetComponentData<SplitLine>(e).Second == number)) return e;
            }

            return Entity.Null;
        }

        static void SetStops(EntityManager em, Entity line, List<Entity> stops)
        {
            DynamicBuffer<BusLineStop> buffer = em.GetBuffer<BusLineStop>(line);
            buffer.Clear();
            foreach (Entity stop in stops) buffer.Add(new BusLineStop { Stop = stop });
            Stations.LinePlatforms.Refresh(em, line);
        }

        static bool HasStops(EntityManager em, Entity line, List<Entity> of, int from, int count)
        {
            DynamicBuffer<BusLineStop> buffer = em.GetBuffer<BusLineStop>(line, true);
            if (buffer.Length != count) return false;
            for (int i = 0; i < count; i++)
            {
                if (buffer[i].Stop != of[from + i]) return false;
            }

            return true;
        }

        /// <summary>How many vehicles of a type a depot has room for, leaving out those of <paramref name="exceptLine"/>.</summary>
        static int RoomFor(EntityManager em, Entity depot, TransitVehicleType type, Entity exceptLine)
        {
            if (!em.Exists(depot) || !em.HasComponent<TransportFacility>(depot)) return 0;
            TransportFacilityType site = TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString());
            if (site?.Yards == null || DepotYards.IndexOf(site, type.Mode) < 0) return FreeBays(em, depot, exceptLine);
            return FreeYardBays(em, depot, site, type.Mode, exceptLine) / math.max(1, DepotYards.BaysPerVehicle(site, type.LengthMetres));
        }

        /// <summary>
        /// The depots a cut line's parts may run from: its own first, then those of its kind the town may use, in use and
        /// with room, nearest any of its stops first (ties by persistent id).
        /// </summary>
        static List<Entity> SplitDepots(EntityManager em, Entity lineEntity, in BusLine line, List<Entity> stops, TransitVehicleType type)
        {
            var at = new List<float2>();
            foreach (Entity stop in stops) at.Add(em.HasComponent<TransportFacility>(stop) ? em.GetComponentData<TransportFacility>(stop).Position.xz : Stations.LinePlatforms.PositionOf(em, stop).xz);
            var found = new List<(float distance, int order, Entity depot)>();
            foreach ((Entity e, TransportFacility f) in Facilities(em)) // by persistent id
            {
                TransportFacilityType site = TransportCatalog.Type(f.Type.ToString());
                if (site == null || Disasters.DisasterDamage.IsCut(e)) continue;
                if (e == line.Depot)
                {
                    found.Add((-1f, found.Count, e));
                    continue;
                }

                if (LineKinds.DepotReason(type.Mode, site) != null || (!GameSession.IsScenarioEditor && OwnerReason(TransportRules.Current.OwnerOf(site)) != null) ||
                    RoomFor(em, e, type, lineEntity) < 1)
                {
                    continue;
                }

                float nearest = float.MaxValue;
                foreach (float2 p in at) nearest = math.min(nearest, math.distancesq(p, f.Position.xz));
                found.Add((nearest, found.Count, e));
            }

            found.Sort((a, b) => a.distance != b.distance ? a.distance.CompareTo(b.distance) : a.order.CompareTo(b.order));
            var depots = new List<Entity>();
            for (int i = 0; i < found.Count && i < SplitDepotsTried; i++) depots.Add(found[i].depot);
            return depots;
        }
    }

    /// <summary>The lines split in two while their way is cut (#1816, <see cref="SplitLine"/>). A save without it has none.</summary>
    [SaveSection]
    public sealed class SplitLineSaveSection : SaveSection
    {
        public override string Id => "transport.split-lines";
        public override int Version => 1;

        /// <summary>After the lines (transport facilities, 160), the drawn stations and the street stops, whose entities it names.</summary>
        public override int Order => 169;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            var split = new List<(Entity e, SplitLine line)>();
            foreach ((Entity e, BusLine _) in TransportEditor.Lines(em))
            {
                if (em.HasComponent<SplitLine>(e)) split.Add((e, em.GetComponentData<SplitLine>(e)));
            }

            w.Out.Write(split.Count);
            foreach ((Entity e, SplitLine s) in split)
            {
                w.WriteEntity(e);
                w.Out.Write(s.Second);
                w.WriteEntityOrGone(s.Depot);
                w.Out.Write(s.Shape);
                w.Out.Write(s.OutsideAt.x);
                w.Out.Write(s.OutsideAt.y);
                w.Out.Write(s.OutsideKm);
                w.Out.Write(s.FirstStops);
                w.Out.Write(s.SecondStops);
                w.Out.Write(s.Buses);
                w.Out.Write(s.FirstBuses);
                w.Out.Write(s.SecondBuses);
                DynamicBuffer<SplitLineStop> stops = em.GetBuffer<SplitLineStop>(e, true);
                w.Out.Write(stops.Length);
                foreach (SplitLineStop stop in stops)
                {
                    w.WriteEntityOrGone(stop.Stop);
                    w.Out.Write(stop.Back);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8 + 4 + 8 + 1 + 4 + 4 + 2 + 4 + 4 + 4 + 4 + 4 + 4, what: "lines split in two");
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                var split = new SplitLine
                {
                    Second = r.In.ReadInt32(), Depot = r.ReadEntity(), Shape = r.In.ReadByte(),
                    OutsideAt = new float2(r.In.ReadSingle(), r.In.ReadSingle()), OutsideKm = r.In.ReadUInt16(),
                    FirstStops = r.In.ReadInt32(), SecondStops = r.In.ReadInt32(),
                    Buses = r.In.ReadInt32(), FirstBuses = r.In.ReadInt32(), SecondBuses = r.In.ReadInt32(),
                };
                int length = r.ReadCount(8 + 1, what: "a split line's stops");
                var stops = new List<SplitLineStop>(length);
                for (int k = 0; k < length; k++) stops.Add(new SplitLineStop { Stop = r.ReadEntity(), Back = r.In.ReadBoolean() });
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<BusLine>(e)) continue;
                if (split.FirstStops < 0 || split.SecondStops < 0) continue;
                em.AddComponentData(e, split);
                DynamicBuffer<SplitLineStop> buffer = em.AddBuffer<SplitLineStop>(e);
                foreach (SplitLineStop stop in stops) buffer.Add(stop);
            }
        }
    }
}
