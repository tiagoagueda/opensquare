using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Placing and removing airports (issue #219, docs/AVIATION.md): the
    /// checks against the map and what is built, and the edits, on the
    /// world's <see cref="AirportBook"/>. Called by the commands, so edits
    /// replay the same.
    /// </summary>
    public static partial class AirportEditor
    {
        /// <summary>The terminal's forecourt needs a road within this many metres.</summary>
        public const float ForecourtReachM = 80f;

        /// <summary>The airports of a world (empty when its system does not run, as in some tests).</summary>
        public static AirportBook Book(EntityManager em) => AirportSystem.Of(em.World)?.Book ?? s_Empty;

        static readonly AirportBook s_Empty = new AirportBook();

        /// <summary>The airport's ground as a rectangle on the map.</summary>
        public static Rect2 Footprint(AirportLayout layout)
        {
            AirportArea a = layout.Area;
            return new Rect2(new float2(a.CentreX, a.CentreZ), new float2(a.ForwardX, a.ForwardZ), new float2(a.HalfWidth, a.HalfLength));
        }

        /// <summary>
        /// Lays out an airport of <paramref name="type"/> with its runway's
        /// middle at <paramref name="centre"/>, on <paramref name="headingDeg"/>,
        /// <paramref name="lengthM"/> long (whole pieces, within the type's
        /// range), the terminal on <paramref name="side"/> (+1 right of the
        /// heading, -1 left), and says why it cannot be built there
        /// (untranslated), or null.
        /// </summary>
        public static string Check(EntityManager em, AirportType type, float2 centre, float headingDeg, float lengthM, int side, bool editor, out AirportLayout layout)
        {
            layout = null;
            if (type == null)
            {
                return Translations.Mark("Unknown airport type.");
            }

            if (Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Airport, editor) is string locked)
            {
                return locked;
            }

            int length = Airports.ClampRunway(type, lengthM);
            if (Survey(type.MinRunwayM, type.MaxRunwayM, centre, headingDeg, length, type.RunwayWidthM, out AirportRunway runway) is string profile)
            {
                return profile;
            }

            layout = new AirportLayout(type, runway, side);
            return CheckSite(em, layout, editor, null);
        }

        /// <summary>The ground along a runway of <paramref name="length"/> metres every survey step, and the runway graded on it (<paramref name="level"/>: on the grade the ground is levelled to, issue #1429); null and a reason (untranslated) when the profile does not allow it.</summary>
        static string Survey(int minM, int maxM, float2 centre, float headingDeg, int length, float widthM, out AirportRunway runway, bool level = false)
        {
            var flat = new AirportRunway(centre.x, centre.y, headingDeg, length, widthM, 0f, 0f);
            var ground = new List<float>();
            int steps = Math.Max(1, (int)Math.Ceiling(length / Airports.SurveyStepM));
            for (int i = 0; i <= steps; i++)
            {
                flat.ToWorld(-length * 0.5f + length * i / (float)steps, 0f, out float x, out float z);
                ground.Add(MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f);
            }

            runway = flat;
            string profile = Airports.CheckProfile(minM, maxM, length, level ? null : ground);
            if (profile != null) return profile;
            (float ea, float eb) = level ? AirportGrading.RunwayEnds(length, ground, true) : Airports.Grade(ground);
            runway = new AirportRunway(centre.x, centre.y, headingDeg, length, widthM, ea, eb);
            return null;
        }

        /// <summary>
        /// Lays out a ready-made airport of parts (issue #1415, <see cref="AirportPresets"/>)
        /// round a runway's middle, heading and length (whole pieces within the
        /// preset's range), its buildings on <paramref name="side"/>, and says why it
        /// cannot be built there (untranslated), or null: the runway's ground, the
        /// parts' own checks (<see cref="AirportReview.Check"/>: their refusals) and
        /// the site's, as for any airport.
        /// </summary>
        public static string CheckPreset(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, bool editor, out AirportLayout layout)
        {
            layout = null;
            if (preset != null && Airports.Type(preset.TypeId) != null && Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Airport, editor) is string locked)
            {
                return locked;
            }

            return LayOutPreset(preset, centre, headingDeg, lengthM, side, false, out layout) ?? CheckSite(em, layout, editor, null);
        }

        /// <summary>The ready-made airport's layout and what its own parts refuse, on the ground as it is or (<paramref name="level"/>) on its runway's levelled grade (issue #1429).</summary>
        static string LayOutPreset(AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, bool level, out AirportLayout layout)
        {
            layout = null;
            AirportType type = preset != null ? Airports.Type(preset.TypeId) : null;
            if (type == null)
            {
                return Translations.Mark("Unknown airport type.");
            }

            int length = AirportPresets.ClampRunway(preset, lengthM);
            if (Survey(preset.MinRunwayM, preset.MaxRunwayM, centre, headingDeg, length, AerodromeCode.RunwayWidth(AerodromeCode.NumberOfLength(length), AerodromeCode.OmgwsBand(AerodromeCode.DefaultOmgws(preset.Letter))), out AirportRunway runway, level) is string profile)
            {
                return profile;
            }

            AirportPlan plan = AirportPresets.Build(preset, runway, side);
            layout = new AirportLayout(type, runway, plan);
            if (AirportReview.Refuses(AirportReview.Check(layout), out string refusal))
            {
                return refusal;
            }

            // The other parts' gradients on the ground (issue #1429).
            return !level && AirportReview.Refuses(GradientFindings(layout), out string steep) ? steep : null;
        }

        /// <summary>
        /// The checks every airport's ground takes (laid out as <paramref name="layout"/>):
        /// inside the map, no water or protected land, clear of other airports
        /// (but <paramref name="self"/>), heliports, seaplane bases' shores, roads, buildings, utilities and transport
        /// facilities, under the height limits, and a road at the terminal's forecourt.
        /// For an airport that stands, <paramref name="self"/>, only what it has not got yet is asked
        /// about (issue #1703): the ground its new parts use, their height, their road.
        /// </summary>
        public static string CheckSite(EntityManager em, AirportLayout layout, bool editor, Airport self)
        {
            Rect2 footprint = Footprint(layout);

            if (self == null && MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                foreach ((float x, float z) in layout.Area.Corners())
                {
                    if (!map.Definition.Contains(new float2(x, z)))
                    {
                        return Translations.Mark("Outside the map.");
                    }
                }

                // The ground it takes, every 50 m: no water, no protected land.
                AirportArea area = layout.Area;
                for (float a = -area.HalfLength; a <= area.HalfLength + 0.01f; a += 50f)
                {
                    for (float c = -area.HalfWidth; c <= area.HalfWidth + 0.01f; c += 50f)
                    {
                        var p = new float2(area.CentreX + area.ForwardX * a + area.RightX * c, area.CentreZ + area.ForwardZ * a + area.RightZ * c);
                        if (map.IsWater(p))
                        {
                            return Translations.Mark("An airport cannot stand in the water.");
                        }

                        string refusal = ProtectedAreas.BuildingRefusal(map, p, ProtectedBuilding.Transport, editor);
                        if (refusal != null)
                        {
                            return refusal;
                        }
                    }
                }
            }

            AirportLayout before = self?.WholeLayout;
            foreach (Airport other in Book(em).All)
            {
                if (other == self) continue;
                AirportLayout o = other.Layout;
                if (o != null && before != null && (o.Area.Overlaps(before.Area) || OnLandside(other.Plan, Footprint(before)))) continue;   // they met before
                if (o != null && (o.Area.Overlaps(layout.Area) || OnLandside(other.Plan, footprint)))   // its truck docks, lorry yards, car parks and hotels lie outside its area (#1421, #1695)
                {
                    return Translations.Mark("Another airport is in the way.");
                }
            }

            if (MeetsAerodrome(em, layout, self)) return Translations.Mark("Something else stands here.");

            // Air traffic control (#1418): a new airport's final approach crossing another airport's too low (one already built keeps its runway).
            if (self == null && AirportAirspace.Refusal(em, layout, null) is string airspace) return airspace;

            if (self != null)
            {
                if (AddedGroundRefusal(em, layout, editor, self) is string taken) return taken;
                return HeightRefusal(layout, self) ?? ForecourtRefusal(em, layout, self) ?? CheckLandside(em, layout, self) ?? Freight.FreightZones.AirportRefusal(em, layout, self);
            }

            // Tunnels may pass under it: the railway to a station under the hall (issue #1416), a road under the runway.
            if (OverlapsSurfaceRoad(em, footprint))
            {
                return Translations.Mark("A road or railway runs through it.");
            }

            if (TransportEditor.OverlapsBuilding(em, footprint))
            {
                return Translations.Mark("Buildings are in the way.");
            }

            if (TransportEditor.OverlapsUtility(em, footprint))
            {
                return Translations.Mark("Something else stands here.");
            }

            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                Core.Transport.TransportFacilityType ft = Core.Transport.TransportCatalog.Type(f.Type.ToString());
                // A station in the hall or its rail hub is the terminal's own (issue #1416).
                if (ft != null && ft.Kind == Core.Transport.TransportFacilityKind.RailStation && InTerminal(layout.Plan, f.Position.xz)) continue;
                if (ft != null && Rect2.Overlap(footprint, f.Footprint(ft)))
                {
                    return Translations.Mark("Something else stands here.");
                }
            }

            // The kerb, car parks and the rest of the landside, outside the fence (issue #1416); and goods terminals (#1363).
            return HeightRefusal(layout) ?? ForecourtRefusal(em, layout, null) ?? CheckLandside(em, layout) ?? Freight.FreightZones.AirportRefusal(em, layout, null);
        }

        /// <summary>Why a terminal may not stand there: no road near its forecourt. One <paramref name="self"/> has already is not asked again, so a road taken up for a while stops no other works.</summary>
        static string ForecourtRefusal(EntityManager em, AirportLayout layout, Airport self)
        {
            AirportPart terminal = layout.Plan == null ? null : AirportTerminals.MainBuilding(layout.Plan);
            if (layout.Plan != null && (terminal == null || !IsNew(self, terminal.Id))) return null;
            (float fx, float fz) = layout.Forecourt;
            float fy = MapSession.HasMap ? MapSession.GroundHeight(fx, fz) : 0f;
            return RoadNetworkEditor.FindSegment(em, new float3(fx, fy, fz), ForecourtReachM, out _, TrackNetwork.Road) != Entity.Null
                ? null
                : Translations.Mark("The terminal's forecourt, on the side away from the runway, needs a road.");
        }

        /// <summary>
        /// Why an airport laid out so may not be built under the height limits
        /// already on the map (issue #573: another airport's cones, a heliport's,
        /// a protected view), with the wording the service tool gives a
        /// building, or null: each of its buildings (the control tower, the
        /// terminal, the fire station, the hangar, the jet bridges) to its
        /// model's height on the lowest ground under it. Its own cones are set
        /// once it is built, round what it has: they never count against
        /// <paramref name="self"/>, the airport that stands there already, nor is
        /// what it has asked again (issue #1703).
        /// </summary>
        public static string HeightRefusal(AirportLayout layout, Airport self = null)
        {
            if (layout == null || !MapSession.HasMap || MapSession.Current.HeightLimits.IsEmpty) return null;
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Current;
            if (catalog == null) return null;
            foreach (AirportPiece p in layout.Pieces)
            {
                if (p.OnRunway || (self != null && !IsNew(self, p.PartId))) continue;
                Core.Assets.AssetDefinition d = catalog.Find(p.AssetId)?.Definition;
                if (d == null || d.WidthMetres <= 0 || d.DepthMetres <= 0 || d.HeightMetres <= 0) continue;
                float yaw = math.radians(p.YawDeg);
                var footprint = new Rect2(new float2(p.X, p.Z), new float2(math.sin(yaw), math.cos(yaw)), new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f);
                if (OverheadStructures.FootprintHeightLimitRefusal(footprint, (float)d.HeightMetres, LimitIdOf(self)) is string refusal)
                {
                    return refusal;
                }
            }

            return null;
        }

        /// <summary>The id an airport's surfaces have in the map's height limits (<see cref="HeightLimitSet.SetAirport"/>); 0 for none.</summary>
        internal static ulong LimitIdOf(Airport a) => a == null ? 0UL : (ulong)a.Number;

        /// <summary>What building it would cost, cents, or 0 when it cannot be built there.</summary>
        public static long CostCents(EntityManager em, AirportType type, float2 centre, float headingDeg, float lengthM, int side) =>
            Check(em, type, centre, headingDeg, lengthM, side, true, out AirportLayout layout) == null ? Airports.BuildCostCents(type, (int)layout.Runway.LengthM) + WoodCents(layout) : 0;

        /// <summary>What felling the wood on an airport's ground adds to its price, cents (issue #1823): only what its parts did not take before.</summary>
        public static long WoodCents(AirportLayout layout) => Zoning.WoodlandWorks.FeeCents(Zoning.WoodlandWorks.OfAirport(layout));

        /// <summary>The same for a part added to an airport.</summary>
        public static long PartWoodCents(Airport a, AirportPart part) => WoodCents(With(a, part));

        /// <summary>An airport's layout with one more part, to look at only.</summary>
        static AirportLayout With(Airport a, AirportPart part)
        {
            if (a?.Plan == null || part == null) return null;
            AirportPlan trial = a.Plan.Clone();
            AirportTerminals.Snap(trial.Add(part.Clone()));
            return new AirportLayout(a.Type, a.Runway, trial);
        }

        /// <summary>Fells the wood on an airport's ground: the city pays the fee here, not with the airport's price, and sells the timber (nothing in the scenario editor).</summary>
        static void FellFor(AirportLayout layout, bool editor)
        {
            Core.Forestry.ForestStands.Felling wood = Zoning.WoodlandWorks.OfAirport(layout);
            Zoning.WoodlandWorks.Fell(wood, citySells: !editor, editor ? 0 : Zoning.WoodlandWorks.FeeCents(wood));
        }

        /// <summary>Builds an airport; null and a reason (untranslated) when it cannot go there.</summary>
        public static Airport Place(EntityManager em, AirportType type, float2 centre, float headingDeg, float lengthM, int side, ulong tick, bool editor, out string reason, out long costCents)
        {
            costCents = 0;
            AirportSystem system = AirportSystem.Of(em.World);
            if (system == null)
            {
                reason = Translations.Mark("No city is open.");
                return null;
            }

            reason = Check(em, type, centre, headingDeg, lengthM, side, editor, out AirportLayout layout);
            if (reason != null)
            {
                return null;
            }

            long cost = Airports.BuildCostCents(type, (int)layout.Runway.LengthM);
            costCents = editor ? 0 : cost;

            // Built over its construction time (#570); the scenario editor's stand ready.
            long opens = type.ConstructionDays > 0 ? OpenSquare.Core.Setup.ConstructionSpeeds.OpensDay(Today(em), type.ConstructionDays, editor) : long.MinValue;
            FellFor(layout, editor); // #1823

            return system.Book.Add(new Airport
            {
                TypeId = type.Id,
                Runway = layout.Runway,
                Side = layout.Side,
                CostCents = costCents,
                OpenedTick = tick,
                OpensDay = opens,
            });
        }

        /// <summary>Today's calendar day number, or <see cref="long.MinValue"/> before the clock runs.</summary>
        static long Today(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? clock.DayNumber : long.MinValue;
        }

        /// <summary>A part's opening day from <paramref name="today"/>, by its build days (<see cref="OpenSquare.Core.Setup.ConstructionSpeeds.OpensDay"/>); a heliport's too.</summary>
        internal static void Schedule(AirportPart part, long today, bool editor) =>
            part.OpensDay = OpenSquare.Core.Setup.ConstructionSpeeds.OpensDay(today, AirportPartCatalog.BuildDays(part), editor);

        /// <summary>What a ready-made airport would cost there, cents (the sum of its parts, and with <paramref name="level"/> the earthworks it needs), or 0 when it cannot be built there.</summary>
        public static long PresetCostCents(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, bool level = false)
        {
            if (LayOutPreset(preset, centre, headingDeg, lengthM, side, false, out AirportLayout layout) is string reason)
            {
                if (!level || !AirportGradients.LevellingHelps(reason) || !MapSession.HasMap) return 0;
                if (LayOutPreset(preset, centre, headingDeg, lengthM, side, true, out layout) != null) return 0;
                return Measure(AirportGrading.ForAirport(layout, Margin), false, out Levelling levelling) == null ? layout.Plan.CostCents + levelling.Cents + WoodCents(layout) : 0;
            }

            return layout.Plan.CostCents + WoodCents(layout);
        }

        /// <summary>
        /// Builds a ready-made airport of parts (issue #1415): each part built in its
        /// own time, the airport open when the last of them is (the scenario
        /// editor's at once and free). Null and a reason (untranslated) when it
        /// cannot go there. With <paramref name="level"/> ground too steep for it is levelled first (issue #1429).
        /// </summary>
        public static Airport PlacePreset(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, ulong tick, bool editor, out string reason, out long costCents, bool level = false)
        {
            costCents = 0;
            AirportSystem system = AirportSystem.Of(em.World);
            if (system == null)
            {
                reason = Translations.Mark("No city is open.");
                return null;
            }

            reason = CheckPreset(em, preset, centre, headingDeg, lengthM, side, editor, level, out AirportLayout layout, out Levelling levelling);
            if (reason != null)
            {
                return null;
            }

            Level(levelling, editor);

            AirportPlan plan = layout.Plan;
            long today = Today(em);
            foreach (AirportPart p in plan.Parts)
            {
                Schedule(p, today, editor);
                if (editor) p.CostCents = 0;
            }

            costCents = plan.CostCents;
            FellFor(layout, editor); // #1823
            return system.Book.Add(new Airport
            {
                TypeId = preset.TypeId,
                Runway = layout.Runway,
                Side = layout.Side,
                CostCents = plan.CostCents,
                OpenedTick = tick,
                OpensDay = plan.LastOpensDay,
                Plan = plan,
            });
        }

        /// <summary>
        /// Turns an old airport of the fixed layout into parts where it stands
        /// (decision AC14): free and at once, its planes keep their stands
        /// (<see cref="AirportPresets.FromLegacy"/>). Null when done, else why not (untranslated).
        /// </summary>
        public static string Convert(EntityManager em, int number)
        {
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            if (a == null) return Translations.Mark("There is no such airport.");
            if (!a.IsLegacy) return Translations.Mark("This airport is already built from parts.");
            AirportLayout layout = a.Layout;
            if (layout == null) return Translations.Mark("Unknown airport type.");
            a.Plan = AirportPresets.FromLegacy(layout);
            book.Touch(a);
            return null;
        }

        /// <summary>Who runs an airport of parts (decision AC4): the city, or a concessionaire who keeps the charges, pays the upkeep and staff and pays the city its fee. Null when done, else why not.</summary>
        public static string SetOwnership(EntityManager em, int number, AirportOwnership ownership)
        {
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            if (a == null) return Translations.Mark("There is no such airport.");
            if (a.IsLegacy) return Translations.Mark("Convert the airport to parts first.");
            a.Plan.Ownership = ownership;
            book.Touch(a);
            return null;
        }

        /// <summary>
        /// Adds a part to an airport of parts (issue #1415): refused when the parts'
        /// checks refuse it or the ground is taken; built in its own time and paid
        /// for (a hydrant pit put under an open stand at the retrofit price). The new
        /// part's id, or 0 and a reason (untranslated). With <paramref name="level"/> ground too steep for it is levelled
        /// first (issue #1429), when <paramref name="affords"/> says yes to the cents of part and earthworks.
        /// </summary>
        public static int AddPart(EntityManager em, int number, AirportPart part, bool editor, out string reason, out long costCents, bool level = false, Func<long, bool> affords = null)
        {
            costCents = 0;
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            if (a == null || part == null)
            {
                reason = Translations.Mark("There is no such airport.");
                return 0;
            }

            if (a.IsLegacy)
            {
                reason = Translations.Mark("Convert the airport to parts first.");
                return 0;
            }

            if (Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Airport, editor) is string locked)
            {
                reason = locked;
                return 0;
            }

            part = part.Clone();
            AirportTerminals.Snap(part);   // a hall or satellite on whole bays (decision AC15)
            reason = CheckPart(em, a, part, editor, level, out Levelling levelling);
            if (reason == null && levelling != null && affords != null && !affords(AirportPartCatalog.PriceCents(part) + levelling.Cents + PartWoodCents(a, part))) reason = Translations.Mark("The city cannot afford it.");
            if (reason != null)
            {
                return 0;
            }

            Level(levelling, editor);

            AirportPart real = a.Plan.Add(part.Clone());
            real.CostCents = editor ? 0 : AirportPartCatalog.PriceCents(real);
            Schedule(real, Today(em), editor);
            costCents = real.CostCents;
            FellFor(new AirportLayout(a.Type, a.Runway, a.Plan), editor); // #1823
            book.Touch(a);
            return real.Id;
        }

        /// <summary>Why a part may not be added to an airport of parts (untranslated), or null: the parts' checks refusing it, or the ground it would take.</summary>
        public static string CheckPart(EntityManager em, Airport a, AirportPart part, bool editor)
        {
            if (a?.Plan == null || part == null) return Translations.Mark("There is no such airport.");
            // Its shape and place before anything is worked out from them (issue #1458).
            if (AirportPartLimits.ShapeRefusal(part) is string shape) return shape;
            if (MapSession.HasMap)
            {
                foreach ((float x, float z) in part.Points)
                {
                    if (!MapSession.Current.Definition.Contains(new float2(x, z))) return Translations.Mark("Outside the map.");
                }
            }

            // Another runway (issue #1419): its ground surveyed along it, its ends' heights kept.
            if (part.Kind == AirportPartKind.Runway && SurveyRunwayPart(part) is string ground) return ground;
            return CheckAdded(em, a, part, editor, true);
        }

        /// <summary>The checks of a part in its airport once its runway's heights are set; <paramref name="gradients"/>: its gradient on the ground as it is too (issue #1429).</summary>
        static string CheckAdded(EntityManager em, Airport a, AirportPart part, bool editor, bool gradients)
        {
            AirportPlan trial = a.Plan.Clone();
            AirportPart added = trial.Add(part.Clone());
            AirportTerminals.Snap(added);
            var layout = new AirportLayout(a.Type, a.Runway, trial);
            foreach (AirportFinding f in AirportReview.Check(layout))
            {
                if (f.Level == FindingLevel.Refuse && f.PartId == added.Id) return f.English;
            }

            if (HeliportParts.OverRefusal(trial, added) is string pad) return pad;
            if (gradients && AirportReview.Refuses(GradientFindings(layout, added.Id), out string steep)) return steep;
            return CheckSite(em, layout, editor, a) ?? CheckCargo(em, layout, added, editor, a);   // truck docks and lorry yards stand outside the airport's ground (#1421)
        }

        /// <summary>
        /// Surveys the ground under a runway part (issue #1419): why it cannot be
        /// built there (untranslated: the ground slopes too much), or null, and
        /// the heights of its two ends kept on the part.
        /// </summary>
        static string SurveyRunwayPart(AirportPart part)
        {
            if (part.Points.Count < 2) return null;
            List<float> ground = RunwayGround(part, out int length);
            string profile = Airports.CheckProfile(0, int.MaxValue, length, ground);
            if (profile != null) return profile;
            (float ea, float eb) = Airports.Grade(ground);
            part.SetRunwayHeights(ea, eb);
            return null;
        }

        /// <summary>The ground along a runway part every survey step, and its length.</summary>
        static List<float> RunwayGround(AirportPart part, out int length)
        {
            (float ax, float az) = part.Points[0];
            (float bx, float bz) = part.Points[1];
            float dx = bx - ax, dz = bz - az;
            length = (int)Math.Round(Math.Sqrt(dx * dx + dz * dz));
            var ground = new List<float>();
            int steps = Math.Max(1, (int)Math.Ceiling(length / Airports.SurveyStepM));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                ground.Add(MapSession.HasMap ? MapSession.GroundHeight(ax + dx * t, az + dz * t) : 0f);
            }

            return ground;
        }

        /// <summary>
        /// Sets what a runway of an airport of parts is used for (issue #1419):
        /// arrivals and departures, or one of them. Why not (untranslated), or null.
        /// </summary>
        public static string SetRunwayUse(EntityManager em, int number, int partId, RunwayUse use)
        {
            AirportBook book = Book(em);
            AirportPart part = book.Find(number)?.Plan?.Find(partId);
            if (part == null || part.Kind != AirportPartKind.Runway) return Translations.Mark("There is no such part.");
            part.Use = use;
            book.Touch(book.Find(number));
            return null;
        }

        /// <summary>
        /// Whether an airport's ground holds a heliport standing alone (its whole area, as a heliport keeps off it), or its parts are on the shore
        /// buildings of a seaplane base (which may lie inside its area). What was so before a change to <paramref name="self"/> does not count.
        /// </summary>
        static bool MeetsAerodrome(EntityManager em, AirportLayout layout, Airport self)
        {
            AirportLayout before = self?.WholeLayout;
            HeliShuttleSystem helicopters = HeliShuttleSystem.Of(em.World);
            if (helicopters != null)
            {
                foreach (Heliport h in helicopters.Heliports.All)
                {
                    foreach (AirportPart p in h.Plan.Parts)
                    {
                        if (p.Kind != AirportPartKind.HeliApproach && layout.Area.Contains(p.At.x, p.At.z) && !(before != null && before.Area.Contains(p.At.x, p.At.z))) return true;
                    }
                }
            }

            SeaplaneSystem seaplanes = SeaplaneSystem.Of(em.World);
            if (seaplanes == null || seaplanes.Book.Count == 0) return false;
            AirportPlan plan = PlanOf(layout), old = before == null ? null : PlanOf(before);
            foreach (SeaplaneBase b in seaplanes.Book.Bases)
            {
                foreach (AirportPart p in b.Plan.Parts)
                {
                    if (SeaplaneParts.OnField(plan, p) && !SeaplaneParts.OnField(old, p)) return true;
                }
            }

            return false;
        }

        /// <summary>An airport's parts; an old fixed layout's as it would be converted.</summary>
        internal static AirportPlan PlanOf(AirportLayout layout) => layout.Plan ?? AirportPresets.FromLegacy(layout);

        /// <summary>Takes a part away from an airport of parts (not its runway), a heliport part with what hangs on it (<see cref="HeliportEditor.RemovePart"/>), a cargo building with its rooms, racks and docks (#1421). Whether it was there.</summary>
        public static bool RemovePart(EntityManager em, int number, int partId, out string reason)
        {
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            AirportPart part = a?.Plan?.Find(partId);
            if (part == null)
            {
                reason = Translations.Mark("There is no such part.");
                return false;
            }

            if (HeliportCatalog.IsHeliKind(part.Kind)) return HeliportEditor.RemovePart(em, 0, number, partId, out reason);

            if (part.Kind == AirportPartKind.Runway && a.Plan.Count(AirportPartKind.Runway) == 1)
            {
                reason = Translations.Mark("An airport needs a runway: close the airport instead.");
                return false;
            }

            // The first runway is the frame the airport is laid out in (issue #1419): the others go first.
            if (part == a.Plan.First(AirportPartKind.Runway))
            {
                reason = Translations.Mark("This is the airport's first runway: remove the others first.");
                return false;
            }

            reason = null;
            foreach (AirportPart hanging in AirportCargoPlacing.HangingOn(a.Plan, part)) a.Plan.Remove(hanging.Id);
            a.Plan.Remove(partId);
            book.Touch(a);
            return true;
        }

        /// <summary>Closes the airport whose ground holds a point (within <paramref name="radius"/>). Returns its type id, or null.</summary>
        public static string Remove(EntityManager em, float2 p, float radius)
        {
            AirportSystem system = AirportSystem.Of(em.World);
            Airport a = system?.Book.FindAt(p.x, p.y, radius);
            if (a == null)
            {
                return null;
            }

            system.Book.Remove(a.Number);
            return a.TypeId;
        }
    }

    /// <summary>
    /// The ports and airports as the external connections read them (issue
    /// #223): the airports from the <see cref="AirportBook"/>, the ports from
    /// whatever reports them (<see cref="Ports"/>, the ports' own
    /// <see cref="ISeaAirSites"/>; none until they do).
    /// </summary>
    public sealed class CitySeaAirSites : ISeaAirSites
    {
        public AirportBook Airports;
        public ISeaAirSites Ports;

        public int Version => unchecked((Airports?.Version ?? 0) * 31 + (Ports?.Version ?? 0));

        public void GetPorts(List<PortSite> into) => Ports?.GetPorts(into);

        public void GetAirports(List<AirportSite> into) => Airports?.GetSites(into);
    }

    /// <summary>
    /// The city's airports (issue #219): keeps the <see cref="AirportBook"/>,
    /// reports the airports to the external connections
    /// (<see cref="CitySeaAirSites"/>) and their runways' obstacle limitation
    /// surfaces to the map's height limits (issue #119), opens them when their
    /// construction time is over, and keeps their upkeep and staff's wages on
    /// the budget as the recurring cost <c>transport.airports</c> (issue #570,
    /// <see cref="AirportCharges"/>).
    /// Saved by <see cref="AirportSaveSection"/>.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    public sealed partial class AirportSystem : SystemBase
    {
        public const string UpkeepId = "transport.airports";

        uint m_Revision = uint.MaxValue;
        int m_Staff = -1;
        MunicipalBudget m_Budget;
        TerrainMap m_Map;
        readonly HashSet<int> m_Limited = new HashSet<int>();

        public AirportBook Book { get; } = new AirportBook();

        public static AirportSystem Of(World world) => world == null || !world.IsCreated ? null : world.GetExistingSystemManaged<AirportSystem>();

        protected override void OnUpdate()
        {
            // Airports open when their construction time is over (#570), those under way at once with the instant-construction cheat.
            if (SystemAPI.TryGetSingleton(out SimClock clock))
            {
                Book.Advance(clock.DayNumber);
                if (OpenSquare.Core.Setup.GameSetup.Current.Has(OpenSquare.Core.Setup.Cheats.InstantConstruction)) Book.OpenAll();
            }
            RefreshAccess(SystemAPI.TryGetSingleton(out SimClock today) ? today.DayNumber : long.MinValue);   // the stations at each terminal (#1416)
            ReportSites();
            EconomyWorld economy = EconomySession.Current;
            // Air traffic control (#1418): the survey, the staffing and the flights' gate.
            UpdateAtc(economy, clock.DayNumber);
            MunicipalBudget budget = economy?.Budget;
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            bool changed = Book.Revision != m_Revision;
            if (changed || map != m_Map)
            {
                SetHeightLimits(map, map != m_Map);
                m_Map = map;
            }

            // Upkeep and the staff's wages (#570), again when the airports or the staff change.
            int staff = economy?.PublicStaff.Version ?? 0;
            if (budget != null && (changed || budget != m_Budget || staff != m_Staff))
            {
                budget.SetRecurring(UpkeepId, Translations.Mark("Airports: upkeep and staff"), AirportCharges.MonthlyCents(Book, economy.PublicStaff.MonthlyWagesCents));
                m_Budget = budget;
                m_Staff = staff;
            }

            m_Revision = Book.Revision;
            UpdateInsulation(budget, map);
        }

        const string InsulationId = "transport.airports.insulation";
        long m_InsulationDay = long.MinValue;
        long m_InsulationCents = -1;
        int m_InsulationPercent = -1;
        MunicipalBudget m_InsulationBudget;

        /// <summary>
        /// The noise insulation programme (issue #1422, decision AX6): once a day, the homes inside the refusal level
        /// of the airport contours are counted and the programme's monthly cost (the policy <c>airport_insulation</c>'s
        /// share of them) is kept on the budget as the recurring cost <see cref="InsulationId"/>.
        /// </summary>
        void UpdateInsulation(MunicipalBudget budget, TerrainMap map)
        {
            if (budget == null || map == null || !SystemAPI.TryGetSingleton(out SimClock clock)) return;
            int percent = AirportNoiseSession.InsulationPercent;
            long day = clock.DayNumber;
            bool counted = day != m_InsulationDay;
            if (counted)
            {
                m_InsulationDay = day;
                AirportNoiseSession.CountHomes(EntityManager, map.NumberLayers);
            }

            long cents = AirportNoiseZoning.MonthlyCents(AirportNoiseSession.HomesInside, percent, AerodromeRules.NoiseNow);
            if (!counted && cents == m_InsulationCents && percent == m_InsulationPercent && ReferenceEquals(budget, m_InsulationBudget)) return;
            budget.SetRecurring(InsulationId, Translations.Mark("Airports: noise insulation"), cents);
            m_InsulationCents = cents;
            m_InsulationPercent = percent;
            m_InsulationBudget = budget;
        }

        /// <summary>Puts the airports into the external connections' sites, beside any ports already there.</summary>
        void ReportSites()
        {
            RoadExternalConnections connections = World.GetExistingSystemManaged<TrafficSystem>()?.ExternalConnections;
            if (connections == null)
            {
                return;
            }

            if (connections.Sites is CitySeaAirSites city)
            {
                city.Airports = Book;
            }
            else
            {
                connections.Sites = new CitySeaAirSites { Airports = Book, Ports = connections.Sites };
            }
        }

        /// <summary>Each airport's runway as an airport cone (issue #119): set for every airport, lifted for closed ones.</summary>
        void SetHeightLimits(TerrainMap map, bool newMap)
        {
            if (map == null)
            {
                m_Limited.Clear();
                return;
            }

            HeightLimitSet limits = map.HeightLimits;
            if (newMap)
            {
                m_Limited.Clear();
            }

            var now = new HashSet<int>();
            foreach (Airport a in Book.All)
            {
                AirportType type = a.Type;
                if (type == null) continue;
                bool precision = a.Plan != null ? a.Plan.First(AirportPartKind.Runway)?.BestApproach == ApproachKind.Precision : type.PrecisionApproach;
                int code = a.Plan != null ? AerodromeCode.NumberOfLength(a.Runway.LengthM) : type.CodeNumber;
                AerodromeClass kind = code >= 4 && precision ? AerodromeClass.International : AerodromeClass.Regional;
                // Every runway's surfaces (issue #1419), the first one's first.
                var runways = new List<(float x0, float z0, float x1, float z1)>();
                // From the day they are ordered: nothing is built in the way of a runway still under construction (#570, #1703).
                AirportLayout layout = a.Plan != null ? a.WholeLayout : null;
                if (layout != null)
                {
                    foreach (LaidRunway lr in layout.Runways)
                    {
                        lr.Geometry.End(0, out float ax, out float az, out float _);
                        lr.Geometry.End(1, out float bx, out float bz, out float _);
                        runways.Add((ax, az, bx, bz));
                    }
                }
                else
                {
                    a.Runway.End(0, out float x0, out float z0, out float _);
                    a.Runway.End(1, out float x1, out float z1, out float _);
                    runways.Add((x0, z0, x1, z1));
                }

                limits.SetAirport(AirportEditor.LimitIdOf(a), kind, a.Runway.Elevation, runways);
                now.Add(a.Number);
            }

            foreach (int gone in m_Limited)
            {
                if (!now.Contains(gone)) limits.RemoveAirport((ulong)gone);
            }

            m_Limited.Clear();
            m_Limited.UnionWith(now);
        }

        /// <summary>Look again at everything next update (a loaded game).</summary>
        public void Resync()
        {
            m_Revision = uint.MaxValue;
            ResetAtc();
        }
    }

    /// <summary>
    /// Airports in saved games (issue #219, <see cref="AirportBook.Write"/>):
    /// the next number, then each airport's number, type, runway (middle,
    /// heading, length, width, the heights of its ends), side, price and the
    /// tick it opened. The layout and capacity follow from these. A save
    /// without it had no airports.
    /// </summary>
    [SaveSection]
    public sealed class AirportSaveSection : SaveSection
    {
        public override string Id => "transport.airports";
        public override int Version => AirportBook.SaveVersion;

        /// <summary>After the transport facilities (160) and the underground stations (162).</summary>
        public override int Order => 164;

        public override void Write(SaveWriter w)
        {
            (AirportSystem.Of(w.EntityManager.World)?.Book ?? new AirportBook()).Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            AirportSystem system = AirportSystem.Of(r.EntityManager.World);
            (system?.Book ?? new AirportBook()).Read(r.In, r.Version);
            system?.Resync();
        }

        public override void ReadMissing(SaveReader r)
        {
            AirportSystem system = AirportSystem.Of(r.EntityManager.World);
            if (system == null) return;
            system.Book.Clear();
            system.Resync();
        }
    }
}
