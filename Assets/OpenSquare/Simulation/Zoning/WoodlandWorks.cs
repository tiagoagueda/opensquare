using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Zoning
{
    /// <summary>
    /// Works and the wood they stand on (issue #1823, docs/design/FORESTRY.md "Building in the woods"): what ground each
    /// work clears (the same for the trees drawn, <c>WoodsPresenter</c>, and the stands), what felling the wood on it costs
    /// before the player confirms, and the felling itself. Roads, services, airports and plots fell their own wood when
    /// they are ordered; <see cref="Reconcile"/> brings the stands in line with everything else once a day. Main thread.
    /// </summary>
    public static partial class WoodlandWorks
    {
        /// <summary>How far round roads, buildings and services the trees stand back, metres.</summary>
        public const float RoadMargin = 2.5f, BuildingMargin = 2f;

        /// <summary>Metres of ground over a tunnel's road from which trees stand over it (estimate: the bore, two metres of cover and their roots).</summary>
        const float WoodsOverTunnel = 12f;

        /// <summary>Metres of clearing to each side for each metre a tunnelled road lies under the ground before its mouth (estimate: a cutting's slope).</summary>
        const float CuttingSlope = 1.5f;

        /// <summary>Roads are cleared in straight pieces about this long, metres.</summary>
        const float PieceMetres = 30f;

        /// <summary>Wood left over that no bill is made for, hectares: the edges where a road was laid in other pieces than planned, a bench.</summary>
        const double UnbilledHectares = 0.1;

        // ---------- The ground works clear ----------

        /// <summary>A built road or railway.</summary>
        public static void AddRoad(EntityManager em, TerrainMap map, Entity entity, in RoadSegment s, GroundClearing into, float halfWidth = 0f)
        {
            float half = (halfWidth > 0f ? halfWidth : SegmentCrossSection.HalfWidth(em, entity)) + RoadMargin;
            int pieces = math.clamp((int)math.ceil(s.Length / PieceMetres), 1, 128);
            float3 from = s.Curve.Position(0f);
            for (int p = 1; p <= pieces; p++)
            {
                float3 to = s.Curve.Position(p / (float)pieces);
                AddRun(map, from, to, half, s.Vertical.Tunnels(), into);
                from = to;
            }
        }

        /// <summary>A planned road or railway, along its profile.</summary>
        static void AddPlan(TerrainMap map, RoadPlan plan, float halfWidth, GroundClearing into)
        {
            bool tunnels = plan.Mode.Tunnels();
            for (int p = 0; p < plan.PieceStarts.Count; p++)
            {
                int first = plan.PieceStarts[p], end = p + 1 < plan.PieceStarts.Count ? plan.PieceStarts[p + 1] : plan.Profile.Count;
                int from = first;
                for (int k = first + 1; k < end; k++)
                {
                    if (k < end - 1 && math.distance(plan.Profile[from], plan.Profile[k + 1]) <= PieceMetres) continue;
                    AddRun(map, plan.Profile[from], plan.Profile[k], halfWidth + RoadMargin, tunnels, into);
                    from = k;
                }
            }
        }

        static void AddRun(TerrainMap map, float3 from, float3 to, float half, bool tunnels, GroundClearing into)
        {
            float cutting = 0f;
            if (tunnels)
            {
                // Woods grow on over a tunnel with a hill above it (#1679). Towards a mouth the road lies in a cutting,
                // between walls or under an entrance: no tree stands on its slopes.
                float overFrom = map.HeightAt(from.xz) - from.y, overTo = map.HeightAt(to.xz) - to.y;
                if (overFrom > WoodsOverTunnel && overTo > WoodsOverTunnel) return;
                cutting = (math.clamp(overFrom, 0f, WoodsOverTunnel) + math.clamp(overTo, 0f, WoodsOverTunnel)) * 0.5f * CuttingSlope;
            }

            into.AddSegment(from.x, from.z, to.x, to.z, half + cutting);
        }

        /// <summary>A building with its plot.</summary>
        static void AddBuilding(in Building b, GroundClearing into)
        {
            Rect2 r = b.Plot.HalfSize.x > 0f && b.Plot.HalfSize.y > 0f ? b.Plot : b.Footprint;
            if (r.HalfSize.x > 0f && r.HalfSize.y > 0f)
                into.AddRect(r.Centre.x, r.Centre.y, r.HalfSize.y + BuildingMargin, r.HalfSize.x + BuildingMargin, r.Forward.x, r.Forward.y);
        }

        /// <summary>A model at a place: its width and depth, turned with it; none smaller than <paramref name="minArea"/> m² (a bench, a planted tree).</summary>
        static void AddAsset(AssetDefinition definition, float2 position, float yaw, float size, float minArea, GroundClearing into)
        {
            if (definition == null) return;
            float s = size > 0f ? size : 1f;
            float width = (float)definition.WidthMetres * s, depth = (float)definition.DepthMetres * s;
            if (width * depth < minArea || width <= 0f || depth <= 0f) return;
            GreenCover.SinCosDegrees(yaw, out float sin, out float cos); // the same on every machine
            into.AddRect(position.x, position.y, depth * 0.5f + BuildingMargin, width * 0.5f + BuildingMargin, sin, cos);
        }

        /// <summary>
        /// The ground of everything that stands on the map: roads and railways, buildings, services, placed things, utility
        /// and transport facilities, stations, goods terminals, and airports from the day they are ordered (issue #1703). <paramref name="plants"/>: trees placed by
        /// hand too, which hide the wild ones they stand among but fell none.
        /// </summary>
        public static void AddEverything(EntityManager em, TerrainMap map, GroundClearing into, bool plants)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<RoadSegment> segments = q.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                for (int i = 0; i < segments.Length; i++) AddRoad(em, map, entities[i], segments[i], into);
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                for (int i = 0; i < buildings.Length; i++) AddBuilding(buildings[i], into);
            }

            AddStanding(em, into, plants);
            FreightQueries.Clear(em, into, BuildingMargin); // goods terminals (#1749)
            AddAirfields(em, into);
        }

        /// <summary>Of <see cref="AddEverything"/>, what stands on the map but the buildings and the goods terminals: services, placed things, facilities and stations.</summary>
        /// <param name="but">Transport facilities left out, if any: old yards that are goods terminals now and have no building.</param>
        internal static void AddStanding(EntityManager em, GroundClearing into, bool plants, HashSet<Entity> but = null)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>()))
            using (NativeArray<ServiceBuilding> services = q.ToComponentDataArray<ServiceBuilding>(Allocator.Temp))
            {
                for (int i = 0; i < services.Length; i++) AddAsset(catalog?.Find(services[i].AssetKey)?.Definition, services[i].Position, services[i].Yaw, 1f, 0f, into);
            }

            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                AssetDefinition definition = catalog?.Find(a.AssetKey)?.Definition;
                if (!plants && (LivingMotion.SwaysAsTree(definition) || GreenCover.IsTree(definition))) continue;
                AddAsset(definition, a.Position, a.Yaw, a.SizeFactor, 25f, into);
            }

            AddFacilities(em, into, but);
        }

        /// <summary>Of <see cref="AddEverything"/>, the heliports, seaplane bases and airports.</summary>
        internal static void AddAirfields(EntityManager em, GroundClearing into)
        {
            HeliShuttleSystem helicopters = HeliShuttleSystem.Of(em.World);
            if (helicopters != null)
            {
                foreach (Core.Air.Heliport h in helicopters.Heliports.All) AddRects(HeliportEditor.GroundsOf(h.Plan.Parts), into);
            }

            SeaplaneSystem seaplanes = SeaplaneSystem.Of(em.World);
            if (seaplanes != null)
            {
                foreach (Core.Air.SeaplaneBase b in seaplanes.Book.Bases) AddRects(SeaplaneSystem.GroundsOf(b.Plan.Parts), into);
            }

            Core.Air.AirportBook book = AirportSystem.Of(em.World)?.Book;
            if (book == null) return;
            foreach (Core.Air.Airport a in book.All) Core.Air.AirportClearing.Add(a, into);
        }

        /// <summary>The land under the reservoirs of dams, at their full levels; <paramref name="stateOwned"/>: of the state's alone, or of the others alone.</summary>
        static void AddReservoirs(TerrainMap map, GroundClearing into, bool? stateOwned = null)
        {
            DamWorks works = DamSession.Current;
            if (works == null) return;
            PlayWater water = map.PlayWater;
            foreach (Dam d in works.Dams)
            {
                if (stateOwned.HasValue && DamSession.StateOwned(d) != stateOwned.Value) continue;
                WaterBody body = d.BodyId != 0 ? water.Get(d.BodyId) : null;
                if (body != null) AddWater(map, water.CellsOf(body.Id), body.FullLevel, into);
            }
        }

        /// <summary>The cells of a reservoir under its full level, neighbours in a row as one rectangle.</summary>
        static void AddWater(TerrainMap map, IEnumerable<(int i, int j, float fill)> cells, float fullLevel, GroundClearing into)
        {
            float cell = map.Definition.CellSize;
            float2 origin = map.Definition.Min;
            int row = 0, from = 0, to = -1;
            void Close()
            {
                if (to >= from) into.AddRect(origin.x + (from + to) * 0.5f * cell, origin.y + row * cell, (to - from + 1) * 0.5f * cell, cell * 0.5f, 1f, 0f);
            }

            foreach ((int i, int j, float fill) in cells)
            {
                if (!(fill < fullLevel)) continue;
                if (to >= from && j == row && i == to + 1)
                {
                    to = i;
                    continue;
                }

                Close();
                row = j;
                from = to = i;
            }

            Close();
        }

        // ---------- What is felled, and its price ----------

        /// <summary>The stands once they are laid out and know what is built; null before, when nothing is felled yet.</summary>
        static ForestStands Ready
        {
            get
            {
                ForestStands s = ForestrySession.Current;
                return s != null && s.Seeded && s.BuiltKnown && MapSession.HasMap ? s : null;
            }
        }

        static Func<float, float, bool> Wooded(TerrainMap map, ForestStands stands)
        {
            CategoryLayer plan = map.LandUsePlan, cover = map.CoverForTrees;
            return (x, z) => TerrainMap.WoodedAt(plan, cover, stands, new float2(x, z));
        }

        /// <summary>The wood on some ground.</summary>
        static ForestStands.Felling Survey(GroundClearing ground)
        {
            ForestStands stands = Ready;
            return stands == null ? new ForestStands.Felling() : stands.Survey(ground, Wooded(MapSession.Current, stands));
        }

        /// <summary>The wood a planned road or railway takes.</summary>
        public static ForestStands.Felling OfPlan(RoadPlan plan, CrossSection section)
        {
            if (Ready == null || plan == null || section == null || plan.Profile.Count < 2) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddPlan(MapSession.Current, plan, section.HalfWidth, ground);
            return Survey(ground);
        }

        /// <summary>The wood of several works built together: what they share counts once.</summary>
        public static ForestStands.Felling Together(IEnumerable<ForestStands.Felling> works) => Ready?.Together(works) ?? new ForestStands.Felling();

        /// <summary>What the fees of works planned one by one come to more than those of building them together, cents.</summary>
        public static long SharedCents(IReadOnlyCollection<ForestStands.Felling> works)
        {
            if (works.Count < 2) return 0;
            long apart = 0;
            foreach (ForestStands.Felling f in works) apart += FeeCents(f);
            return Math.Max(0, apart - FeeCents(Together(works)));
        }

        /// <summary>The wood on built segments, as wide as <paramref name="halfWidth"/> (0: as they are).</summary>
        public static ForestStands.Felling OfSegments(EntityManager em, IReadOnlyList<Entity> segments, float halfWidth = 0f)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            foreach (Entity e in segments)
            {
                if (em.Exists(e) && em.HasComponent<RoadSegment>(e)) AddRoad(em, MapSession.Current, e, em.GetComponentData<RoadSegment>(e), ground, halfWidth);
            }

            return Survey(ground);
        }

        /// <summary>The wood along curves on the ground (a roundabout's ring), <paramref name="halfWidth"/> to each side.</summary>
        public static ForestStands.Felling OfCurves(IEnumerable<(Bezier3 curve, float halfWidth)> curves)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            foreach ((Bezier3 curve, float halfWidth) in curves)
            {
                int pieces = math.clamp((int)math.ceil(curve.Length() / PieceMetres), 1, 128);
                for (int p = 1; p <= pieces; p++)
                {
                    float3 a = curve.Position((p - 1) / (float)pieces), b = curve.Position(p / (float)pieces);
                    ground.AddSegment(a.x, a.z, b.x, b.z, halfWidth + RoadMargin);
                }
            }

            return Survey(ground);
        }

        /// <summary>The wood under a model set at a place (a public service).</summary>
        public static ForestStands.Felling OfAsset(CatalogAsset asset, float2 position, float yawDegrees)
        {
            if (Ready == null || asset == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddAsset(asset.Definition, position, yawDegrees, 1f, 0f, ground);
            return Survey(ground);
        }

        /// <summary>The wood on rectangles of ground (parts of terminals, heliports and seaplane bases), with their margin.</summary>
        public static ForestStands.Felling OfRects(IEnumerable<Rect2> rects)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddRects(rects, ground);
            return Survey(ground);
        }

        static void AddRects(IEnumerable<Rect2> rects, GroundClearing into)
        {
            foreach (Rect2 r in rects)
            {
                if (r.HalfSize.x > 0f && r.HalfSize.y > 0f)
                    into.AddRect(r.Centre.x, r.Centre.y, r.HalfSize.y + BuildingMargin, r.HalfSize.x + BuildingMargin, r.Forward.x, r.Forward.y);
            }
        }

        /// <summary>The wood on an airport's ground, not counting what its parts took before.</summary>
        public static ForestStands.Felling OfAirport(Core.Air.AirportLayout layout)
        {
            if (Ready == null || layout == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            Core.Air.AirportClearing.Add(layout, ground);
            return Survey(ground);
        }

        /// <summary>The wood a reservoir drowns.</summary>
        public static ForestStands.Felling OfReservoir(IEnumerable<(int i, int j, float fill)> cells, float fullLevel)
        {
            if (Ready == null) return new ForestStands.Felling();
            var ground = new GroundClearing();
            AddWater(MapSession.Current, cells, fullLevel, ground);
            return Survey(ground);
        }

        /// <summary>The felling fee, cents: the ruleset's by the hectare, as an area cleared with a permit pays (<see cref="WoodlandFelling"/>).</summary>
        public static long FeeCents(ForestStands.Felling felling) =>
            felling == null ? 0 : WoodlandFelling.FeeCents(felling.Hectares, RoadCostRules.Current.WoodlandReplantingCentsPerHa);

        /// <summary>What a card says of the wood a work fells (translated), or empty when it fells none.</summary>
        public static string Note(ForestStands.Felling felling) =>
            felling == null ? string.Empty : Note(felling.Hectares, FeeCents(felling));

        /// <summary>The same from the hectares and the fee.</summary>
        public static string Note(double hectares, long feeCents) =>
            !(hectares > 0) ? string.Empty
                // TRANSLATORS: A text on the price card of a road, a building or a dam that stands on woodland. {0} is an area; {1} is an amount of money, part of the price
                : Translations.T("Fells {0} of wood: {1} of the price.", DisplayUnits.Area(hectares * 10_000.0), DisplayUnits.Money(feeCents / 100.0));

        /// <summary>
        /// Fells the wood found. <paramref name="citySells"/>: the city sells the timber; otherwise it is the state's or the
        /// developer's, whose money is not modelled. <paramref name="cityFeeCents"/> is paid from the budget here;
        /// <paramref name="stateFeeCents"/> only noted, for whoever adds it to the state's spending.
        /// </summary>
        public static void Fell(ForestStands.Felling felling, bool citySells, long cityFeeCents = 0, long stateFeeCents = 0)
        {
            ForestStands stands = Ready;
            if (stands == null || felling == null) return;
            double tonnes = stands.FellBuilt(felling);
            long timber = citySells ? Sell(tonnes) : 0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null || cityFeeCents <= 0) cityFeeCents = 0;
            else budget.Pay(WoodlandFelling.FeeLine, cityFeeCents);
            stands.NoteMoney(cityFeeCents, timber, stateFeeCents);
        }

        /// <summary>The same for a work the city pays for itself, or that costs nothing in the scenario editor.</summary>
        public static void FellForCity(ForestStands.Felling felling, bool editor) => Fell(felling, citySells: !editor, editor ? 0 : FeeCents(felling));

        /// <summary>The city pays the fee for wood felled by a build that charged nothing, and sells its timber.</summary>
        public static void Settle(ForestStands.Felling felling)
        {
            EconomySession.Current?.Budget?.Pay(WoodlandFelling.FeeLine, FeeCents(felling));
            Sell(felling.Tonnes);
        }

        /// <summary>What logs fetch today, cents.</summary>
        public static long TimberCents(double tonnes) =>
            WoodlandFelling.TimberCents(tonnes, EconomySession.Current?.Catalog?.Good(WoodlandFelling.Good)?.WorldPriceCents ?? 0);

        /// <summary>The city sells logs, at the price of logs; what it gets, cents.</summary>
        public static long Sell(double tonnes)
        {
            EconomyWorld economy = EconomySession.Current;
            long cents = TimberCents(tonnes);
            if (cents <= 0 || economy.Budget == null) return 0;
            economy.Budget.Receive(WoodlandFelling.TimberLine, cents);
            return cents;
        }

        /// <summary>
        /// The wood a dam's reservoir will drown goes when the dam is ordered and its fee is paid with it, so nothing built
        /// there before the water comes pays again. The city sells the timber of its own dams; the state's is the state's.
        /// </summary>
        public static void FellForDam(int dam, ForestStands.Felling wood, bool state)
        {
            if (Ready == null || wood == null) return;
            Fell(wood, citySells: !state);
            Ready.Hold(dam, wood);
        }

        /// <summary>A plot is built on: its wood is felled by the developer, who pays the fee and keeps the timber. The permit comes with the building permit.</summary>
        public static void FellPlot(in Building building)
        {
            if (Ready == null) return;
            var ground = new GroundClearing();
            AddBuilding(building, ground);
            Fell(Survey(ground), citySells: false);
        }

        /// <summary>The wood at risk where plan cells stop being natural: hectares with timber standing, and its logs.</summary>
        public static void AtRisk(TerrainMap map, IReadOnlyList<PlanCell> cells, out double hectares, out double tonnes)
        {
            hectares = tonnes = 0;
            ForestStands stands = ForestrySession.Current;
            if (stands == null || map == null || cells == null) return;
            CategoryLayer plan = map.LandUsePlan;
            Func<float, float, bool> wooded = Wooded(map, stands);
            double ha = plan.CellSize * (double)plan.CellSize / 10_000.0;
            foreach (PlanCell c in cells)
            {
                float2 p = plan.CellPosition(0, c.Cell.x, c.Cell.y);
                if (!LandCover.IsWild(plan.At(p)) || !stands.StandsAt(p.x, p.y, out _) || !wooded(p.x, p.y) || !stands.TryGetAt(p.x, p.y, out Stand s)) continue;
                hectares += ha;
                tonnes += ha * s.VolumePerHa * ForestStands.TonnesPerCubicMetre;
            }
        }

        // ---------- Once a day ----------

        /// <summary>
        /// Brings the stands in line with everything built: ground cleared again grows back young where the plan keeps it
        /// natural, and wood under works without a bill of their own is felled now, the city paying the fee and selling the timber
        /// (nothing in the scenario editor). A reservoir's fee was part of its dam's price (<see cref="FellForDam"/>).
        /// </summary>
        public static void Reconcile(EntityManager em, TerrainMap map, ForestStands stands, bool free)
        {
            Func<float, float, bool> wooded = Wooded(map, stands);
            var ground = new GroundClearing();
            if (TryClock(em, out SimClock clock))
            {
                stands.ExpireJournal(clock.Tick, UndoTicks);
                stands.OpenJournal(ForestStands.DailyBill, clock.Tick, GovernanceSession.HomeMunicipality); // an undo within the minute gives the bill back too
            }

            foreach (int work in new List<int>(stands.Held))
            {
                Dam dam = DamSession.Current?.Get(work);
                if (dam == null || dam.BodyId != 0) stands.Release(work); // the reservoir is there, or never will be
            }

            // Reservoirs ordered before their wood was felled at the order: their owner paid with the dam and has the timber.
            foreach (bool state in new[] { false, true })
            {
                var water = new GroundClearing();
                AddReservoirs(map, water, state);
                if (stands.BuiltKnown && water.Count > 0) Fell(stands.Survey(water, wooded), citySells: !free && !state);
            }

            AddReservoirs(map, ground);
            AddEverything(em, map, ground, plants: false);
            ForestStands.Felling left = stands.Reconcile(ground, wooded);
            if (!left.IsEmpty)
            {
                bool billed = !free && left.Hectares >= UnbilledHectares;
                Fell(left, citySells: billed, billed ? FeeCents(left) : 0);
            }

            stands.CloseJournal();
        }

        /// <summary>
        /// Changes whenever something <see cref="Reconcile"/> reads may have: what stands on the map, the ground over
        /// tunnels, the plan, the stands themselves. A machine that has just loaded reconciles whatever this says, so with
        /// the same version a second pass must find nothing to do.
        /// </summary>
        public static ulong BuiltVersion(EntityManager em, TerrainMap map, ForestStands stands)
        {
            ulong v = 17;
            void Mix(ulong x) => v = unchecked(v * 1_000_003UL ^ x);
            using (EntityQuery q = em.CreateEntityQuery(typeof(RoadNetwork))) Mix(q.TryGetSingleton(out RoadNetwork n) ? n.Version : 0u);
            Mix(BuildingPlacement.Version(em));
            Mix(ServiceBuildings.Version(em));
            Mix(PlacedAssets.Version(em));
            Mix(AirportSystem.Of(em.World)?.Book?.Revision ?? 0u);
            Mix(HeliShuttleSystem.Of(em.World)?.Heliports.Revision ?? 0u);
            Mix(SeaplaneSystem.Of(em.World)?.Book.Revision ?? 0u);
            Mix(unchecked((ulong)FreightQueries.Version));
            Mix(FacilitiesVersion(em));
            Mix(map.LandUsePlan.Revision);
            Mix(map.DeltaRevision); // the hill over a tunnel
            Mix(stands.GrownRevision); // trees come up where there were none
            Mix(unchecked((ulong)AssetCatalog.Generation)); // the size of what is placed
            DamWorks works = DamSession.Current;
            if (works == null) return v;
            foreach (Dam d in works.Dams) Mix(unchecked((ulong)d.BodyId));
            return v;
        }
    }
}
