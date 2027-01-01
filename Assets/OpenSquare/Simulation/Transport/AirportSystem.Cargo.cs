using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// An airport's cargo parts on the map (issue #1421; docs/AVIATION.md "Air
    /// cargo"): the ground and the road of truck docks and lorry yards, which
    /// stand outside the airport's own ground; the height limits over the cargo
    /// buildings; a shed's rooms by the m² and its grade; and what goes with a
    /// building taken down. The arithmetic is <see cref="AirportCargo"/>'s and
    /// <see cref="AirportCargoPlacing"/>'s.
    /// </summary>
    public static partial class AirportEditor
    {
        /// <summary>Truck docks need a road within this many metres of their doors, a lorry yard within this many of its edge.</summary>
        public const float DocksRoadReachM = 80f, YardRoadReachM = 40f;

        /// <summary>
        /// Why a cargo part, or a part laid over the cargo's landside, may not be
        /// added where it is (untranslated), or null: the checks <see cref="CheckSite"/>
        /// does not make, since docks and yards lie outside the airport's own ground.
        /// Asked for the part being added only, so a road taken up later does not stop
        /// the airport's other works.
        /// </summary>
        static string CheckCargo(EntityManager em, AirportLayout layout, AirportPart added, bool editor, Airport self)
        {
            if (AirportCargoPlacing.FenceRefusal(layout, added) is string fence) return fence;
            if (!AirportCargo.HasFootprint(added.Kind)) return null;
            Rect2 footprint = FootprintOf(added);
            float height = AirportCargo.HeightOf(added);
            if (height > 0f && OverheadStructures.FootprintHeightLimitRefusal(footprint, height, LimitIdOf(self)) is string tooTall) return tooTall;
            if (!AirportCargo.IsLandside(added.Kind)) return null;

            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                foreach ((float x, float z) in AirportCargoPlacing.Samples(added, 10f))
                {
                    var p = new float2(x, z);
                    if (!map.Definition.Contains(p)) return Translations.Mark("Outside the map.");
                    if (map.IsWater(p)) return Translations.Mark("An airport cannot stand in the water.");
                    if (ProtectedAreas.BuildingRefusal(map, p, ProtectedBuilding.Transport, editor) is string refusal) return refusal;
                }
            }

            foreach (Airport other in Book(em).All)
            {
                if (other == self || other.Layout == null) continue;
                if (Rect2.Overlap(footprint, Footprint(other.Layout)) || OnLandside(other.Plan, footprint)) return Translations.Mark("Another airport is in the way.");
            }

            HeliShuttleSystem helicopters = HeliShuttleSystem.Of(em.World);
            if (helicopters != null)
            {
                foreach (Heliport h in helicopters.Heliports.All)
                {
                    foreach (AirportPart p in h.Plan.Parts)
                    {
                        if (p.Kind != AirportPartKind.HeliApproach && footprint.Contains(new float2(p.At.x, p.At.z), 10f)) return Translations.Mark("Something else stands here.");
                    }
                }
            }

            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type != null && Rect2.Overlap(footprint, f.Footprint(type))) return Translations.Mark("Something else stands here.");
            }

            bool docks = added.Kind == AirportPartKind.TruckDocks;
            if (RoadBeside(em, added, docks)) return null;
            return docks
                // TRANSLATORS: A refusal of the airport tool: the truck docks (doors where lorries load) of a cargo shed have no road near them.
                ? Translations.Mark("Truck docks need a road near them for the lorries.")
                // TRANSLATORS: A refusal of the airport tool: the yard where lorries wait at the cargo sheds has no road beside it.
                : Translations.Mark("A lorry yard needs a road beside it.");
        }

        /// <summary>Whether a footprint lies over an airport's truck docks, lorry yard, car park or hotel, which are outside its fence.</summary>
        internal static bool OnLandside(AirportPlan plan, in Rect2 footprint)
        {
            if (plan == null) return false;
            foreach (AirportPart p in plan.Parts)
            {
                if (AirportTerminals.HasLandsideGround(p.Kind) && Rect2.Overlap(footprint, FootprintOf(p))) return true;
            }

            return false;
        }

        /// <summary>Whether a road runs near the doors of a row of docks, or near any edge of a yard; asked every 30 m or closer.</summary>
        static bool RoadBeside(EntityManager em, AirportPart p, bool docks)
        {
            (float w, float d) = AirportPartCatalog.Size(p);
            bool At(float across, float ahead)
            {
                (float x, float z) = AirportTerminals.World(p, across, ahead);
                float y = MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f;
                return RoadNetworkEditor.FindSegment(em, new float3(x, y, z), docks ? DocksRoadReachM : YardRoadReachM, out _, TrackNetwork.Road) != Entity.Null;
            }

            int across = Math.Max(1, (int)Math.Ceiling(w / 30f)), deep = Math.Max(1, (int)Math.Ceiling(d / 30f));
            for (int i = 0; i <= across; i++)
            {
                float a = w * ((float)i / across - 0.5f);
                if (At(a, d * 0.5f) || (!docks && At(a, -d * 0.5f))) return true;
            }

            for (int i = 1; !docks && i < deep; i++)
            {
                float f = d * ((float)i / deep - 0.5f);
                if (At(-w * 0.5f, f) || At(w * 0.5f, f)) return true;
            }

            return false;
        }

        /// <summary>
        /// Sets how many m² of a room (<paramref name="kind"/>) a shed holds (issue #1421), as
        /// <see cref="SetProcessors"/> does for a hall: more are a new part with its own build
        /// time and price, whose id is <paramref name="added"/>; fewer come off the newest first,
        /// with nothing paid back. Null when done, else why not (untranslated).
        /// </summary>
        public static string SetCargoRoom(EntityManager em, int number, int shedId, AirportPartKind kind, int m2, bool editor, out int added, out long costCents, Func<long, bool> affords = null)
        {
            costCents = 0;
            added = 0;
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            AirportPart shed = a?.Plan?.Find(shedId);
            if (shed == null || shed.Kind != AirportPartKind.CargoShed || !AirportCargo.IsRoom(kind)) return Translations.Mark("There is no such part.");
            m2 = Math.Max(0, Math.Min(AirportCargo.MaxRoomM2, m2));
            int have = AirportCargoPlacing.RoomM2(a.Plan, shed, kind);
            if (m2 == have) return null;
            if (m2 > have)
            {
                var more = new AirportPart { Kind = kind, Count = m2 - have, HeadingDeg = shed.HeadingDeg };
                more.Points.Add(shed.At);
                if (affords != null && !affords(AirportPartCatalog.PriceCents(more))) return Translations.Mark("The city cannot afford it.");
                added = AddPart(em, number, more, editor, out string reason, out costCents);
                return added != 0 ? null : reason;
            }

            int less = have - m2;
            List<AirportPart> hanging = AirportCargoPlacing.HangingOn(a.Plan, shed);
            for (int i = hanging.Count - 1; i >= 0 && less > 0; i--)
            {
                AirportPart room = hanging[i];
                if (room.Kind != kind) continue;
                int take = Math.Min(less, room.Count);
                room.CostCents -= room.CostCents * take / room.Count;   // undo gives back no more than what still stands cost
                room.Count -= take;
                less -= take;
                if (room.Count <= 0) a.Plan.Remove(room.Id);
            }

            book.Touch(a);
            return null;
        }

        /// <summary>
        /// Works a shed, and the high-bay stores in it, at another grade from now on (issue
        /// #1421): the difference in price is paid when the new grade costs more, nothing comes
        /// back when it costs less, and nothing closes for it (decision AN2). Null when done,
        /// else why not (untranslated).
        /// </summary>
        public static string SetCargoGrade(EntityManager em, int number, int shedId, CargoGrade grade, bool editor, out long costCents, Func<long, bool> affords = null)
        {
            costCents = 0;
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            AirportPart shed = a?.Plan?.Find(shedId);
            if (shed == null || shed.Kind != AirportPartKind.CargoShed) return Translations.Mark("There is no such part.");
            if (AirportCargo.GradeOf(shed) == grade) return null;
            long price = editor ? 0 : AirportCargoPlacing.GradeCents(a.Plan, shed, grade);
            if (price > 0 && affords != null && !affords(price)) return Translations.Mark("The city cannot afford it.");
            foreach (AirportPart p in AirportCargoPlacing.HangingOn(a.Plan, shed))
            {
                if (p.Kind == AirportPartKind.HighBay) p.Value = (int)grade;
            }

            shed.Value = (int)grade;
            shed.CostCents += price;
            costCents = price;
            book.Touch(a);
            return null;
        }
    }
}
