using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Where a heliport part goes (issue #1444): an airport of parts, a heliport, or (both null) a new heliport.</summary>
    public struct HeliportTarget
    {
        public Airport Airport;
        public Heliport Heliport;

        public AirportPlan Plan => Airport?.Plan ?? Heliport?.Plan;
    }

    /// <summary>
    /// Heliport parts one by one on the map (issue #1444): the rules are
    /// <see cref="HeliportParts"/>'s; here are the ground, the buildings round a pad, and whose plan
    /// a part joins. An airport of parts takes the parts drawn on it into its own plan.
    /// </summary>
    public static partial class HeliportEditor
    {
        /// <summary>How far above the roof under it a pad's surface is, metres: its deck and a little.</summary>
        public const float OverRoofM = 1f;

        /// <summary>Whose plan a part drawn at a point joins: the airport of parts there, else the heliport near it, else none (a pad starts one).</summary>
        public static HeliportTarget TargetAt(EntityManager em, float2 at)
        {
            Airport a = AirportEditor.Book(em).FindAt(at.x, at.y);
            if (a != null && a.Plan != null) return new HeliportTarget { Airport = a };
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            return new HeliportTarget { Heliport = system == null ? null : HeliportParts.Nearest(system.Heliports, at.x, at.y) };
        }

        /// <summary>The heliport part under a point and whose it is; null for none.</summary>
        public static AirportPart PartAt(EntityManager em, float2 at, out HeliportTarget target)
        {
            target = TargetAt(em, at);
            return HeliportParts.PartAt(target.Plan, at.x, at.y);
        }

        /// <summary>The height of the roof under a point, metres above the ground, and what it is: a building, a station or a car park. False for open ground.</summary>
        public static bool RoofAt(EntityManager em, float2 at, out float heightM, out HeliHost host)
        {
            heightM = 0f;
            host = HeliHost.Ground;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            {
                using NativeArray<Building> all = query.ToComponentDataArray<Building>(Allocator.Temp);
                foreach (Building b in all)
                {
                    if (b.Height <= heightM || !b.Footprint.Contains(at)) continue;
                    heightM = b.Height;
                    host = HeliHost.Building;
                }
            }

            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.IsUndergroundStation || (type.Kind != TransportFacilityKind.ParkingGarage && type.Kind != TransportFacilityKind.RailStation)) continue;
                float height = TransportEditor.StandingHeight(type, f.Levels);
                if (height <= heightM || !f.Footprint(type).Contains(at)) continue;
                heightM = height;
                host = type.Kind == TransportFacilityKind.ParkingGarage ? HeliHost.CarPark : HeliHost.Station;
            }

            return heightM > 0f;
        }

        /// <summary>The roofs (footprint, height above the ground) that reach within some metres of any of the points: what a roof pad's columns stand on, for the view.</summary>
        public static void Roofs(EntityManager em, List<(float2 at, float reach)> near, List<Rect2> footprints, List<float> heights)
        {
            void Take(Rect2 r, float height)
            {
                if (height <= 0f) return;
                float round = math.length(r.HalfSize);
                foreach ((float2 at, float reach) in near)
                {
                    if (math.distance(at, r.Centre) > reach + round) continue;
                    footprints.Add(r);
                    heights.Add(height);
                    return;
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            {
                using NativeArray<Building> all = query.ToComponentDataArray<Building>(Allocator.Temp);
                foreach (Building b in all) Take(b.Footprint, b.Height);
            }

            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type != null && !type.IsUndergroundStation) Take(f.Footprint(type), TransportEditor.StandingHeight(type, f.Levels));
            }
        }

        static Rect2 GroundOf(AirportPart p)
        {
            (float w, float d) = HeliportCatalog.Size(p);
            Core.Terrain.Layers.GreenCover.SinCosDegrees(p.HeadingDeg, out float sin, out float cos); // the same on every machine (#1823)
            return new Rect2(new float2(p.At.x, p.At.z), new float2(sin, cos), new float2(w, d) * 0.5f);
        }

        /// <summary>The ground a heliport's parts stand on; a way in or out through the air takes none.</summary>
        public static IEnumerable<Rect2> GroundsOf(IEnumerable<AirportPart> parts)
        {
            foreach (AirportPart p in parts)
            {
                if (p.Kind != AirportPartKind.HeliApproach && p.Points.Count > 0) yield return GroundOf(p);
            }
        }

        /// <summary>What felling the wood under some parts costs the city, cents (#1823).</summary>
        public static long WoodCents(IEnumerable<AirportPart> parts) => Zoning.WoodlandWorks.FeeCents(Zoning.WoodlandWorks.OfRects(GroundsOf(parts)));

        /// <summary>Whether a footprint is on the ground of a heliport's part, one standing alone or an airport's own.</summary>
        internal static bool OverlapsPart(EntityManager em, Rect2 footprint)
        {
            bool On(AirportPlan plan)
            {
                if (plan == null) return false;
                foreach (AirportPart p in plan.Parts)
                {
                    if (HeliportCatalog.IsHeliKind(p.Kind) && p.Kind != AirportPartKind.HeliApproach && Rect2.Overlap(footprint, GroundOf(p))) return true;
                }

                return false;
            }

            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            if (system != null)
            {
                foreach (Heliport h in system.Heliports.All)
                {
                    if (On(h.Plan)) return true;
                }
            }

            foreach (Airport a in AirportEditor.Book(em).All)
            {
                if (On(a.Plan)) return true;
            }

            return false;
        }

        /// <summary>
        /// Why the ground may not take the parts <paramref name="added"/> of <paramref name="plan"/> (untranslated),
        /// or null: the map's edge, water, protected land, another heliport or an airport; and for
        /// what stands on the ground, roads, buildings, a seaplane base's shore and other things. What is on a roof with its pad needs no ground;
        /// a raised pad with no roof under it stands on its own columns, and needs it as a ground pad does.
        /// </summary>
        static string GroundRefusal(EntityManager em, AirportPlan plan, IEnumerable<AirportPart> added, HeliportTarget self, bool editor)
        {
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            var roofs = new Dictionary<int, bool>();   // pad id: whether a roof carries it
            bool OnRoof(AirportPart pad)
            {
                if (pad == null || !HeliportDesign.IsElevated(pad)) return false;
                if (!roofs.TryGetValue(pad.Id, out bool roof)) roofs[pad.Id] = roof = RoofAt(em, new float2(pad.At.x, pad.At.z), out _, out _);
                return roof;
            }

            foreach (AirportPart p in added)
            {
                if (p.Kind == AirportPartKind.HeliApproach) continue;
                var at = new float2(p.At.x, p.At.z);
                AirportPart pad = HeliportParts.PadOf(plan, p);
                bool up = OnRoof(pad);
                Rect2 ground = GroundOf(p);
                if (MapSession.HasMap)
                {
                    TerrainMap map = MapSession.Current;
                    if (!map.Definition.Contains(at)) return Translations.Mark("Outside the map.");
                    if (map.IsWater(at) && !up) return Translations.Mark("A heliport cannot stand in the water.");
                    if (!up && Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(map, at, Core.Terrain.Layers.ProtectedBuilding.Transport, editor) is string kept) return kept;
                }

                if (self.Airport == null)
                {
                    if (AirportEditor.Book(em).FindAt(at.x, at.y) != null) return Translations.Mark("Another airport is in the way.");
                    if (system != null)
                    {
                        foreach (Heliport other in system.Heliports.All)
                        {
                            if (other == self.Heliport) continue;
                            foreach (AirportPart o in other.Plan.Parts)
                            {
                                // TRANSLATORS: Why a heliport or one of its parts cannot be placed: another heliport stands there.
                                if (o.Kind != AirportPartKind.HeliApproach && Rect2.Overlap(ground, GroundOf(o))) return Translations.Mark("Another heliport is in the way.");
                            }
                        }
                    }
                }

                if (up)
                {
                    // The deck reaches out to the stands: not into a taller building beside the pad's.
                    if (p != pad && p.Kind != AirportPartKind.HeliFireCover && RoofAt(em, at, out float beside, out _) && beside > HeliportDesign.HeightOf(pad)) return Translations.Mark("Buildings are in the way.");
                    continue;
                }

                if (TransportEditor.OverlapsRoad(em, ground)) return Translations.Mark("A road or railway runs through it.");
                if (TransportEditor.OverlapsBuilding(em, ground)) return Translations.Mark("Buildings are in the way.");
                if (TransportEditor.OverlapsUtility(em, ground)) return Translations.Mark("Something else stands here.");
                foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
                {
                    TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                    if (type != null && !type.IsUndergroundStation && Rect2.Overlap(ground, f.Footprint(type))) return Translations.Mark("Something else stands here.");
                }

                if (SeaplaneSystem.OverlapsShore(em, ground)) return Translations.Mark("Something else stands here.");
                if ((Freight.FreightZones.StandsAsBuilding(p) ? Freight.FreightZones.BuildingRefusal(em, ground, null, self.Airport) : Freight.FreightZones.PartRefusal(em, ground)) is string goods) return goods; // #1363
            }

            return null;
        }

        /// <summary>
        /// What adding a part would do (issue #1444): the plan with it and what comes with it
        /// (<see cref="HeliportParts.Add"/>), and why not (untranslated), or null. The preview and the
        /// command both ask here, so the tool never offers what the command refuses.
        /// </summary>
        public static string TryPart(EntityManager em, HeliportTarget target, AirportPart part, int paths, bool editor, out AirportPlan trial, out List<AirportPart> added,
            out List<(float x, float z, float top, float radius)> obstacles)
        {
            added = new List<AirportPart>();
            obstacles = null;
            AirportPlan before = target.Plan;
            trial = before != null ? before.Clone() : new AirportPlan();
            if (HeliportParts.Problem(part) != null) return Translations.Mark("There is no such part.");
            // TRANSLATORS: Refusal of the heliport tools: an approach path, stand, charger or fire cover was placed with no landing pad near.
            if (before == null && part.Kind != AirportPartKind.HeliPad) return Translations.Mark("Place a pad first: this part belongs to one.");
            // TRANSLATORS: Refusal of the heliport tools: the city already has the most heliports the game allows.
            if (before == null && HeliShuttleSystem.Of(em.World)?.Heliports.Count >= HeliportBook.MaxHeliports) return Translations.Mark("There are as many heliports as a city can run.");
            if (HeliportParts.JoinRefusal(before, part, target.Airport == null) is string apart) return apart;
            if (target.Airport != null && Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Airport, editor) is string locked) return locked;
            added = HeliportParts.Add(trial, part, paths, long.MinValue);
            if (added.Count == 0) return Translations.Mark("Place a pad first: this part belongs to one.");
            if (HeliportParts.DeckRefusal(trial, added[0]) is string reach) return reach;
            obstacles = Obstacles(em, added[0].At.x, added[0].At.z);
            // An airport's part on no pad yet (a stand before the pad) is checked with the airport's own review alone.
            if (target.Airport == null || trial.Count(AirportPartKind.HeliPad) > 0)
            {
                if (HeliportParts.Refusal(before, trial, obstacles) is string refusal) return refusal;
            }

            if (target.Airport != null)
            {
                foreach (AirportPart p in added)
                {
                    if (HeliportParts.AirfieldRefusal(before, trial, p) is string field) return field;
                }

                var layout = new AirportLayout(target.Airport.Type, target.Airport.Runway, trial);
                if (AirportEditor.CheckSite(em, layout, editor, target.Airport) is string site) return site;
            }

            return GroundRefusal(em, trial, added, target, editor);
        }

        /// <summary>
        /// Adds a part (and what comes with it) to a heliport or an airport of parts, or starts a heliport with a
        /// pad; built in its own time and priced, free and at once for the scenario editor. The part's id,
        /// or 0 and a reason (untranslated); <paramref name="heliport"/> is the heliport's number (0: an airport's).
        /// <paramref name="canPay"/> is asked of the price of all that comes with it (null: nobody pays).
        /// </summary>
        public static int AddPart(EntityManager em, int heliportNumber, int airportNumber, AirportPart part, int paths, bool editor, System.Func<long, bool> canPay, out int heliport, out string reason, out long costCents)
        {
            heliport = 0;
            costCents = 0;
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            AirportBook airports = AirportEditor.Book(em);
            var target = new HeliportTarget { Airport = airportNumber > 0 ? airports.Find(airportNumber) : null, Heliport = heliportNumber > 0 ? system?.Heliports.Find(heliportNumber) : null };
            if (system == null)
            {
                reason = Translations.Mark("No city is open.");
                return 0;
            }

            if ((airportNumber > 0 && target.Airport?.Plan == null) || (airportNumber <= 0 && heliportNumber > 0 && target.Heliport == null))
            {
                reason = airportNumber > 0 ? Translations.Mark("There is no such airport.") : Translations.Mark("There is no such heliport.");
                return 0;
            }

            if (target.Airport != null) target.Heliport = null;
            reason = TryPart(em, target, part, paths, editor, out AirportPlan _, out List<AirportPart> tried, out _);
            if (reason != null) return 0;
            long price = 0;
            foreach (AirportPart p in tried) price += p.CostCents;
            if (!editor) price += WoodCents(tried); // #1823
            if (!editor && price > 0 && canPay != null && !canPay(price))
            {
                // TRANSLATORS: Refusal of a tool that builds: the municipality has not enough money.
                reason = Translations.Mark("The city cannot afford it.");
                return 0;
            }

            if (target.Plan == null)
            {
                target.Heliport = system.Heliports.Add(new Heliport());
                if (target.Heliport == null)
                {
                    reason = Translations.Mark("There are as many heliports as a city can run.");
                    return 0;
                }
            }

            List<AirportPart> added = HeliportParts.Add(target.Plan, part, paths);
            Schedule(added, Today(em), editor);
            foreach (AirportPart p in added)
            {
                if (editor) p.CostCents = 0;
                costCents += p.CostCents;
            }

            Zoning.WoodlandWorks.FellForCity(Zoning.WoodlandWorks.OfRects(GroundsOf(added)), editor); // paid by itself, beside the parts' price
            Changed(system, airports, target);
            heliport = target.Heliport?.Number ?? 0;
            return added[0].Id;
        }

        /// <summary>
        /// Takes a part out of a heliport or an airport of parts, with what hangs on it
        /// (<see cref="HeliportParts.Remove"/>); the last pad of a heliport takes the heliport with it.
        /// Whether it went; else a reason (untranslated): what is left may not stand without it.
        /// </summary>
        public static bool RemovePart(EntityManager em, int heliportNumber, int airportNumber, int partId, out string reason)
        {
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            AirportBook airports = AirportEditor.Book(em);
            var target = new HeliportTarget { Airport = airportNumber > 0 ? airports.Find(airportNumber) : null, Heliport = airportNumber > 0 ? null : system?.Heliports.Find(heliportNumber) };
            reason = RemovalRefusal(target, partId, out bool whole);
            if (reason != null) return false;
            if (whole) return system.Heliports.Remove(target.Heliport.Number);
            HeliportParts.Remove(target.Plan, partId);
            Changed(system, airports, target);
            return true;
        }

        /// <summary>Why a part may not be taken out (untranslated), or null; <paramref name="whole"/>: it is a heliport's last pad, and the heliport goes with it.</summary>
        public static string RemovalRefusal(HeliportTarget target, int partId, out bool whole)
        {
            whole = false;
            AirportPart part = target.Plan?.Find(partId);
            if (part == null || !HeliportCatalog.IsHeliKind(part.Kind)) return Translations.Mark("There is no such part.");
            AirportPlan trial = target.Plan.Clone();
            HeliportParts.Remove(trial, partId);
            if (trial.Count(AirportPartKind.HeliPad) == 0)
            {
                whole = target.Airport == null;
                return null;
            }

            return HeliportParts.Refusal(target.Plan, trial);
        }

        /// <summary>Each part's opening day from <paramref name="today"/>: its build days at the game's construction speed (the scenario editor's at once), as an airport's.</summary>
        static void Schedule(IEnumerable<AirportPart> parts, long today, bool editor)
        {
            foreach (AirportPart p in parts) AirportEditor.Schedule(p, today, editor);
        }

        static void Changed(HeliShuttleSystem system, AirportBook airports, HeliportTarget target)
        {
            if (target.Airport != null)
            {
                airports.Touch(target.Airport);
                return;
            }

            target.Heliport.CostCents = target.Heliport.Plan.CostCents;
            target.Heliport.OpensDay = target.Heliport.Plan.LastOpensDay;
            system.Heliports.Touch();
        }

        /// <summary>
        /// A preset laid out at a point (<see cref="HeliportPresets.Build"/>): one for a roof stands just over
        /// the roof that is there, whatever its height; with none there, on its own columns at the preset's height.
        /// </summary>
        public static AirportPlan PresetPlan(EntityManager em, AirportPreset preset, float2 at, float headingDeg, long today)
        {
            float height = preset.PadHeightM;
            if (height > 0f && RoofAt(em, at, out float roof, out HeliHost _)) height = math.min(HeliportParts.MaxHeightM, roof + OverRoofM);
            return HeliportPresets.Build(preset, at.x, at.y, headingDeg, today, height);
        }
    }
}
