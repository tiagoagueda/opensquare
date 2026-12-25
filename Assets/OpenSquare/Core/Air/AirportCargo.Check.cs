using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The checks of an airport's cargo parts (issue #1421), beside
    /// <see cref="AirportReview.Check"/>'s own. What cannot stand where it is
    /// refuses: a building off its bays or over something else, a room or
    /// high-bay store outside a shed, truck docks away from a building's back.
    /// What is only not finished warns, so that the parts may be built in any
    /// order: no apron, no docks, no lorry yard, too few of them.
    /// </summary>
    public static partial class AirportCargo
    {
        /// <summary>Adds the findings of an airport laid out with its parts; nothing at one without cargo parts or freighter stands.</summary>
        public static void Check(AirportLayout layout, List<AirportFinding> found, AerodromeRules rules = null)
        {
            if (layout?.Plan == null || found == null) return;
            AirportPlan plan = layout.Plan;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            bool any = false;
            foreach (AirportPart p in plan.Parts) any |= Is(p.Kind) || IsFreighterStand(p);
            if (!any) return;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            void Refuse(string m, int id) => found.Add(new AirportFinding(FindingLevel.Refuse, m, id));

            int docks = 0, bays = 0, dockId = 0;
            foreach (AirportPart p in plan.Parts)
            {
                if (IsRoom(p.Kind))
                {
                    // TRANSLATORS: A check of the airport tool: a room for special cargo (cold room, vault, animal centre and so on) must be inside an air cargo shed.
                    if (ShedOf(plan, p) == null) Refuse(Translations.Mark("This room has to be inside a cargo shed."), p.Id);
                    continue;
                }

                switch (p.Kind)
                {
                    case AirportPartKind.CargoShed:
                    case AirportPartKind.SortHub:
                    case AirportPartKind.MailCentre:
                        CheckBuilding(plan, p, r, Warn, Refuse);
                        break;
                    case AirportPartKind.HighBay:
                    {
                        AirportPart shed = ShedOf(plan, p);
                        // TRANSLATORS: A check of the airport tool: a high-bay store (tall racks for containers) must be inside an air cargo shed.
                        if (shed == null || !Holds(shed, p)) Refuse(Translations.Mark("A high-bay store has to be inside a cargo shed."), p.Id);
                        // TRANSLATORS: A check of the airport tool: a high-bay store (tall racks for containers) and the cargo shed round it must be of the same grade (manual, standard, automated).
                        else if (GradeOf(p) != GradeOf(shed)) Refuse(Translations.Mark("A high-bay store has to be of its shed's grade."), p.Id);
                        foreach (AirportPart other in plan.Of(AirportPartKind.HighBay))
                        {
                            // TRANSLATORS: A check of the airport tool: two high-bay stores (tall racks for containers) overlap.
                            if (other.Id < p.Id && Overlaps(layout, other, p)) Refuse(Translations.Mark("Two high-bay stores overlap."), p.Id);
                        }

                        break;
                    }

                    case AirportPartKind.TruckDocks:
                        docks += DocksOf(p);
                        if (dockId == 0) dockId = p.Id;
                        // TRANSLATORS: A check of the airport tool: truck docks (doors where lorries load) must stand against the landside wall of a cargo building.
                        if (BuildingOfDocks(plan, p) == null) Refuse(Translations.Mark("Truck docks stand against the back of a cargo building."), p.Id);
                        break;
                    case AirportPartKind.LorryYard: bays += BaysOf(p); break;
                }

                if (HasFootprint(p.Kind) && p.Kind != AirportPartKind.HighBay) CheckOverlaps(layout, p, Refuse);
            }

            // TRANSLATORS: A check of the airport tool: the lorries for the truck docks of the cargo sheds have no yard to wait in.
            if (docks > 0 && bays == 0) Warn(Translations.Mark("There is no lorry yard for the truck docks."), dockId);
            else if (docks > 0 && bays < docks * r.Cargo.LorryBaysPerDockMin)
            {
                // TRANSLATORS: A check of the airport tool: the lorry yard of the cargo sheds is small; {0} is how many bays it has, {1} how many it should have.
                Warn(Translations.Mark("The lorry yard has {0} bays; {1} would keep the truck docks working."), dockId, bays, (int)Math.Ceiling(docks * r.Cargo.LorryBaysPerDock - 1e-9));
            }

            // Every air route crosses the border, so without this a new shed ends the airport's cargo (T11).
            AirportPart firstShed = plan.First(AirportPartKind.CargoShed);
            // TRANSLATORS: A check of the airport tool: customs keep goods from abroad in a bonded zone, a room in a cargo shed; without one no goods may cross the border by air.
            if (firstShed != null && LacksBonded(plan, r)) Warn(Translations.Mark("No bonded zone in a cargo shed: no goods go over the border."), firstShed.Id);

            foreach (AirportPart s in plan.Stands())
            {
                if (!IsFreighterStand(s) || s.Stand != StandKind.Contact) continue;
                double nearest = double.MaxValue;
                foreach (AirportPart b in plan.Parts)
                {
                    if (IsBuilding(b.Kind)) nearest = Math.Min(nearest, DistanceTo(b, AirportTerminals.StandHead(s)));
                }

                // TRANSLATORS: A check of the airport tool: a stand for cargo planes that should be right at a cargo shed is too far from any.
                if (nearest > r.Cargo.StandToShedMaxM) Warn(Translations.Mark("This freighter stand is far from the cargo sheds."), s.Id);
            }
        }

        /// <summary>Whether goods over a border need a bonded zone and no shed has one, built or being built.</summary>
        public static bool LacksBonded(AirportPlan plan, AerodromeRules rules = null) =>
            plan != null && (rules ?? AerodromeRules.Current).Cargo.NeedsBonded && plan.First(AirportPartKind.BondedZone) == null;

        static void CheckBuilding(AirportPlan plan, AirportPart b, AerodromeRules r, Action<string, int, object[]> warn, Action<string, int> refuse)
        {
            object[] none = Array.Empty<object>();
            // TRANSLATORS: A check of the airport tool: cargo buildings are made of whole bays (18 m by 18 m), so their sizes come in steps.
            if (!OnBays(b)) refuse(Translations.Mark("A cargo building is made of whole bays."), b.Id);

            // TRANSLATORS: A check of the airport tool: the airside front of a cargo building must be on an apron, where the planes are loaded.
            if (AirsideFaceM(plan, b) == 0) warn(Translations.Mark("No apron at its front: it will not open."), b.Id, none);
            int docks = DocksAt(plan, b), advised = AdvisedDocks(b, r);
            // TRANSLATORS: A check of the airport tool: a cargo building without truck docks (doors where lorries load).
            if (docks == 0) warn(Translations.Mark("No truck docks: it will not open."), b.Id, none);
            // TRANSLATORS: A check of the airport tool: a cargo building has few truck docks (doors where lorries load); {0} is how many it has, {1} how many it should have.
            else if (docks < advised) warn(Translations.Mark("It has {0} truck docks; {1} would serve all of its floor."), b.Id, new object[] { docks, advised });
            if (b.Kind != AirportPartKind.CargoShed)
            {
                // TRANSLATORS: A check of the airport tool, for a parcel sort hub or a mail centre: before the airport's first cargo shed opens, the city's goods do not pass through it.
                if (!plan.Cargo.ShedOpened && plan.First(AirportPartKind.CargoShed) == null) warn(Translations.Mark("The city's goods come through it only once a cargo shed has opened here."), b.Id, none);
                if (b.Kind == AirportPartKind.SortHub && !plan.Cargo.Integrator.IsIn) CheckHub(plan, b, warn);
                return;
            }

            double used = 0;
            int last = 0;
            foreach (AirportPart p in plan.Parts)
            {
                if (!(IsRoom(p.Kind) || p.Kind == AirportPartKind.HighBay) || ShedOf(plan, p) != b) continue;
                used += AreaM2(p);
                last = Math.Max(last, p.Id);
            }

            // TRANSLATORS: A check of the airport tool: the rooms (cold room, vault and so on) and tall racks in a cargo shed need more floor than it has.
            if (used > AreaM2(b) + 0.01) refuse(Translations.Mark("The shed has no floor left for it."), last);
        }

        /// <summary>What keeps a parcel company out of a sort hub, as far as the parts say, those being built counted: a curfew is on the airport's card.</summary>
        static void CheckHub(AirportPlan plan, AirportPart hub, Action<string, int, object[]> warn)
        {
            object[] none = Array.Empty<object>();
            bool stand = false;
            foreach (AirportPart s in plan.Stands()) stand |= IsFreighterStand(s);
            // TRANSLATORS: A check of the airport tool, for a parcel sort hub: it needs a stand for cargo planes only.
            if (!stand) warn(Translations.Mark("No parcel company moves in without a freighter stand."), hub.Id, none);
            // TRANSLATORS: A check of the airport tool, for a parcel sort hub: the airport cannot work at night. AFIS is a flight information unit.
            if (!AtcStatus.Of(plan, long.MinValue).Night) warn(Translations.Mark("No parcel company moves in without flights at night: a lit windsock, and a tower or AFIS."), hub.Id, none);
        }

        /// <summary>A cargo part over a stand or another building refuses, on the later of the two (the one being placed).</summary>
        static void CheckOverlaps(AirportLayout layout, AirportPart p, Action<string, int> refuse)
        {
            foreach (AirportPart other in layout.Plan.Parts)
            {
                if (other.Id == p.Id || other.Kind == AirportPartKind.HighBay) continue;
                bool stand = other.Kind == AirportPartKind.Stand;
                if (!stand && (!AirportReview.IsBuilding(other) || AirportReview.Frangible(other))) continue;
                if (!Overlaps(layout, p, other)) continue;
                int id = Math.Max(p.Id, other.Id);
                // TRANSLATORS: A check of the airport tool: a cargo shed, its truck docks or its lorry yard is on an aircraft stand.
                if (stand) refuse(Translations.Mark("A stand and a cargo building overlap."), id);
                // TRANSLATORS: A check of the airport tool: a cargo shed, its truck docks or its lorry yard is on another building of the airport.
                else refuse(Translations.Mark("It overlaps another building of the airport."), id);
            }
        }

        static bool Overlaps(AirportLayout layout, AirportPart a, AirportPart b) =>
            AirportReview.Overlap(AirportReview.Outline(layout.Runway, a), AirportReview.Outline(layout.Runway, b), 0.5f);

        /// <summary>How far a point is from a building's walls, metres (0 inside).</summary>
        static double DistanceTo(AirportPart b, (float x, float z) q)
        {
            (float w, float d) = AirportPartCatalog.Size(b);
            (float across, float ahead) = AirportTerminals.Local(b, q);
            double dx = Math.Max(0, Math.Abs(across) - w * 0.5f), dz = Math.Max(0, Math.Abs(ahead) - d * 0.5f);
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
