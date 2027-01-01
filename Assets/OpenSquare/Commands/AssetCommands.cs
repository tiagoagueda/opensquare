using System;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Places one or more copies of a package asset by hand: a tree, a row of
    /// street lamps, a bench. Each copy has its own map position (x, z) and
    /// heading in degrees clockwise from north; positions are kept to the
    /// centimetre and headings to a hundredth of a degree. Points off the map are
    /// skipped. Any asset that is not a vehicle or a growable building can be
    /// placed this way (props and trees, and landmarks, services, transport
    /// and utilities until they get their own tools). One that keeps room below
    /// ground is refused where a tunnel, a station, a car park or a gallery is
    /// in the way (#1688), in the scenario editor and in god mode too; the
    /// pipes and cables there are moved at a price.
    /// </summary>
    public sealed class PlaceAssetsCommand : ISimCommand, IPlacedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(CommandLimits.Given("AssetId", AssetId), CommandLimits.Given("Positions", Positions), CommandLimits.Given("Yaws", Yaws), CommandLimits.Count("Positions", Positions, MaxCopies), Positions != null && Yaws != null && Yaws.Length != Positions.Length ? "Positions and Yaws differ in length" : null, DeckChoices.Validate("Decks", Decks), FramesProblem(Frames, Positions), SizesProblem(Sizes, Positions));

        /// <summary>Why <see cref="Sizes"/> is not one size a copy, each within 15 % of the model's (issue #698); null when fine.</summary>
        public static string SizesProblem(float[] sizes, float2[] positions)
        {
            if (sizes == null) return null;
            if (positions == null || sizes.Length != positions.Length) return "Sizes must hold one number for each position";
            foreach (float s in sizes)
            {
                if (!(s >= ForestBrush.MinSize - 0.001f && s <= ForestBrush.MaxSize + 0.001f)) return "Sizes must stay within 15 % of the model's";
            }

            return null;
        }

        /// <summary>Why <see cref="Frames"/> is not what a real map gives: four numbers a copy, each within <see cref="PlacementFrame.MaxDeviation"/> (issue #951); null when fine.</summary>
        public static string FramesProblem(float[] frames, float2[] positions)
        {
            if (frames == null) return null;
            if (positions == null || frames.Length != positions.Length * 4) return "Frames must hold four numbers for each position";
            for (int i = 0; i < frames.Length; i += 4)
            {
                if (!new PlacementFrame(frames[i], frames[i + 1], frames[i + 2], frames[i + 3]).IsPlausible) return "Frames must stay within a hundredth of no frame";
            }

            return null;
        }

        /// <summary>Most copies one command places (a long avenue of trees).</summary>
        public const int MaxCopies = 2000;

        public readonly string AssetId;
        public readonly float2[] Positions;
        public readonly float[] Yaws;

        /// <summary>
        /// What each deck of a structure carries, as the player chose when
        /// placing it (#823): one <see cref="DeckChoice"/> text per deck, by
        /// index ("" for its own); null for the asset's own everywhere. A
        /// choice its asset does not offer is left out.
        /// </summary>
        public string[] Decks { get; set; }

        /// <summary>
        /// A real map's projection at each copy's place (issue #951): four
        /// numbers a copy (<see cref="PlacementFrame"/>'s Dxx, Dxz, Dzx, Dzz),
        /// set when a new game on a real map places its located assets
        /// (<see cref="EnqueueRealWorld"/>); null for none, as by hand.
        /// </summary>
        public float[] Frames { get; set; }

        /// <summary>
        /// Placed by a new game where it stands in reality (<see cref="EnqueueRealWorld"/>): already built, so a unit of
        /// a real landmark whose whole is not placed stands by itself and is not proposed for a price (#1665). The rules'
        /// only: a peer's copy asks and pays as any player's (#1688).
        /// </summary>
        [Net.RulesOnly] public bool AsBuilt { get; set; }

        /// <summary>
        /// Each copy's size against its model's (issue #698): the forest brush
        /// draws its trees 15 % smaller or larger (<see cref="ForestBrush.MinSize"/>
        /// to <see cref="ForestBrush.MaxSize"/>), kept to a hundredth; null for
        /// the model's own size everywhere.
        /// </summary>
        public float[] Sizes { get; set; }

        /// <summary>In the scenario editor: the ground a landmark levels is free, and one tied to its real place goes anywhere (#1656).</summary>
        [Net.RulesOnly] public readonly bool Editor = Core.GameSession.IsScenarioEditor;

        /// <summary>The earth moved for the ground of landmarks that bring their own (#1656), and what it cost.</summary>
        public TerraformResult Earth { get; private set; }

        /// <summary>Copies placed; -1 when the asset is unknown, -2 when it cannot be placed by hand, -3 when it is unique and already on the map, -4 when the calendar does not offer it today (not yet available, or discontinued).</summary>
        public int Placed { get; private set; }

        /// <summary>Id of the first copy placed, 0 when none.</summary>
        public int FirstId { get; private set; }

        /// <summary>Why a copy was left out: on a carriageway, a track, a junction, a building or a facility (issue #841), under a bridge or viaduct (issue #35), over a tunnel or another thing below ground (#1688), or a port facility off the shore or over shallow water (issue #213); null when none was. Marked for translation.</summary>
        public string Reason { get; private set; }

        public bool DidSomething => Placed > 0;

        /// <summary>It built the whole real landmark its asset is a piece of, at its real place: nobody undoes that (#1661; docs/design/BLUEPRINTS.md section 8.8).</summary>
        public bool BuiltLandmark { get; private set; }

        /// <summary>What moving the pipes and cables in the way below ground cost the city, cents (#1688); 0 for none, and in the scenario editor.</summary>
        public long LineCents { get; private set; }

        /// <summary>What of <see cref="LineCents"/> each copy cost, by its id, for those that moved any: undoing it gives that back (<see cref="UndoLedger"/>).</summary>
        [Net.NotSent] public System.Collections.Generic.List<(int Id, long Cents)> LinesPaid { get; private set; } = new System.Collections.Generic.List<(int, long)>();

        /// <summary>
        /// It goes back where it stood a moment ago, proved (<see cref="RestoreAreaPropsCommand"/>): the lines there were moved
        /// for it already and are not paid again. Never sent, so a peer cannot claim it.
        /// </summary>
        [Net.NotSent] public bool LinesMoved { get; set; }

        /// <summary>How many copies were left out for a reason (<see cref="Reason"/> is the last one's); points off the map are not counted.</summary>
        public int Skipped { get; private set; }

        public PlaceAssetsCommand(string assetId, float2[] positions, float[] yaws)
        {
            AssetId = assetId;
            int n = Math.Min(MaxCopies, Math.Min(positions?.Length ?? 0, yaws?.Length ?? 0));
            Positions = new float2[n];
            Yaws = new float[n];
            for (int i = 0; i < n; i++)
            {
                Positions[i] = PlacedAssets.Snap(positions[i]);
                Yaws[i] = PlacedAssets.SnapYaw(yaws[i]);
            }
        }

        public PlaceAssetsCommand(string assetId, float2 position, float yaw)
            : this(assetId, new[] { position }, new[] { yaw })
        {
        }

        /// <summary>Every copy's position: a territorial office places them only inside its district (issue #327). A landmark tied to its real place goes there.</summary>
        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) =>
            AtItsRealPlace(em, out PlaceBlueprintCommand whole) ? whole.PlacesIn(em) : Positions;

        /// <summary>
        /// Whether the asset is a unit of a real landmark, which stands only at its real place (#1656, #1665), with the
        /// command that proposes the whole there. Not in the scenario editor or in god mode, where it goes by hand.
        /// </summary>
        bool AtItsRealPlace(EntityManager em, out PlaceBlueprintCommand whole)
        {
            whole = null;
            if (AsBuilt || !GoesToItsRealPlace(em, AssetId, Editor, out Core.Blueprints.BlueprintEntry own)) return false;
            whole = new PlaceBlueprintCommand(own.Key, true) { ThroughAPiece = true };
            return true;
        }

        /// <summary>Whether an asset put down by hand goes to its real place wherever the player points, with the blueprint that does it.</summary>
        internal static bool GoesToItsRealPlace(EntityManager em, string assetId, bool editor, out Core.Blueprints.BlueprintEntry own)
        {
            own = null;
            if (editor || Core.Setup.GameSetup.Current?.Has(Core.Setup.Cheats.GodModeGovernment) == true) return false;
            own = AssetCalendar.Landmarks(em).Of(assetId);
            return own?.Blueprint != null;
        }

        /// <summary>
        /// Why a real landmark put down, moved or proposed may not stand at a point (#1363): on a goods terminal, or too near
        /// dangerous goods, as any building. Null for one with decks, whose roads are asked as roads, and for any other asset.
        /// </summary>
        internal static string LandmarkRefusal(EntityManager em, AssetDefinition d, float2 p, float yawDegrees)
        {
            if (!d.Unique || !Simulation.Freight.FreightZones.IsBuilding(d) || d.Decks.Count > 0 || d.Clearance != null || d.WidthMetres <= 0 || d.DepthMetres <= 0) return null;
            math.sincos(math.radians(yawDegrees), out float sin, out float cos);
            return Simulation.Freight.FreightZones.BuildingRefusal(em, new Core.Zoning.Rect2(p, new float2(sin, cos), new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f));
        }

        /// <summary>
        /// Queues every asset whose [location] lies on the open map, where it
        /// stands in reality (a landmark on a map made from its real place,
        /// docs/ASSETS.md "Real-world location"). For a new game only: a saved
        /// game keeps what the player left standing. Returns how many.
        /// </summary>
        public static int EnqueueRealWorld()
        {
            if (!MapSession.HasMap || AssetCatalog.Current == null) return 0;
            MapDefinition d = MapSession.Current.Definition;
            if (!d.IsGeographic) return 0;
            // A landmark in several pieces that a package ships as one blueprint is placed as one, and its pieces are
            // not placed a second time by themselves (#1587, #1623).
            var stoodIn = new System.Collections.Generic.HashSet<uint>();
            int count = PlaceBlueprintCommand.EnqueueRealWorld(d, stoodIn);
            foreach ((CatalogAsset asset, double x, double z, double heading) in AssetCatalog.Current.LocatedOn(d.CentreLatitude, d.CentreLongitude, d.Width, d.Length))
            {
                if (stoodIn.Contains(asset.Key)) continue;
                var place = new PlaceAssetsCommand(asset.FullId, new float2((float)x, (float)z), (float)heading) { AsBuilt = true };
                // Drawn and built through the map's projection at its place, so pieces of a long structure meet (#951).
                PlacementFrame frame = asset.Definition.Location.MapFrame(d.CentreLatitude, d.CentreLongitude, place.Yaws[0]);
                if (!frame.IsIdentity && frame.IsPlausible) place.Frames = new[] { frame.Dxx, frame.Dxz, frame.Dzx, frame.Dzz };
                CommandQueue.EnqueueFromRules(place); // the game's own doing, not the player's: nobody undoes it (#1661)
                count++;
            }

            return count;
        }

        public static bool CanPlace(AssetDefinition d) =>
            d.Type != BuildingType.Vehicle && !AssetDefinition.IsGrowable(d.Type) && d.LookOf.Length == 0; // a region look is only drawn (#962)

        public void Apply(EntityManager entityManager, ulong tick)
        {
            CatalogAsset asset = AssetCatalog.Current.Find(AssetId);
            if (asset == null) { Placed = -1; return; }
            if (!CanPlace(asset.Definition)) { Placed = -2; return; }
            bool unique = asset.Definition.Unique;
            if (unique && IsOnMap(entityManager, asset.Key)) { Placed = -3; return; }
            if (!OfferedNow(entityManager, asset)) { Placed = -4; return; }

            // A real landmark is built at its real place wherever the player points, as a proposal (#1656, #1665).
            if (AtItsRealPlace(entityManager, out PlaceBlueprintCommand whole))
            {
                whole.Apply(entityManager, tick);
                (Placed, FirstId, Reason, Earth, LineCents) = (whole.Placed, whole.FirstId, whole.Reason, whole.Earth, whole.LineCents);
                BuiltLandmark = Placed > 0;
                Skipped = Placed == 0 ? 1 : 0;
                return;
            }

            // A landmark in one piece brings the ground it stands on (#1656). A real map's own come through their blueprint.
            Core.Blueprints.BlueprintEntry own = Frames == null ? WithItsGround(AssetId) : null;

            float2 min = new float2(float.MinValue), max = new float2(float.MaxValue);
            if (MapSession.HasMap)
            {
                min = MapSession.Current.Definition.Min;
                max = MapSession.Current.Definition.Max;
            }

            // A copy never stands on a road, a track, a junction, a building or a facility; pavements and verges are free (issue #841).
            // A row keeps its spacing: only the points that fall on one are left out. Real landmarks stand where they stand in reality.
            string[] blocked = unique ? null : PropSiting.Refusals(entityManager, asset.Definition, Positions, Yaws);

            // What it keeps below ground meets nothing there (#1688): asked of every copy, whoever places it. The city pays
            // for the lines moved out of its way, but for what a new game places or an undo puts back where it stood.
            bool dug = AssetUnderground.TakesRoom(asset.Definition);
            var below = new PlacingUnderground(entityManager);
            var rooms = new System.Collections.Generic.List<UndergroundVolume>();
            Core.Economy.MunicipalBudget budget = Editor || AsBuilt || LinesMoved ? null : Core.Economy.EconomySession.Current?.Budget;

            for (int i = 0; i < Positions.Length; i++)
            {
                float2 p = Positions[i];
                // A real structure longer than the map stands where it stands, its centre off the map, when its decks run onto it (#1110).
                if ((p.x < min.x || p.y < min.y || p.x > max.x || p.y > max.y) && !(unique && DecksOnMap(asset.Definition, p, Yaws[i], min, max))) continue;
                if (blocked != null && blocked[i] != null)
                {
                    Reason = blocked[i];
                    Skipped++;
                    continue;
                }

                // Under a bridge or viaduct a copy fits below the deck, clear of the piers (issue #35).
                // Real landmarks stand where they stand in reality.
                if (!unique && UnderStructure(entityManager, asset.Definition, p, Yaws[i], FrameAt(i)) is string refused)
                {
                    Reason = refused;
                    Skipped++;
                    continue;
                }

                // By hand it stands where the player points: a goods terminal is in its way as in any building's (#1363).
                if (unique && !Editor && !AsBuilt && Frames == null && LandmarkRefusal(entityManager, asset.Definition, p, Yaws[i]) is string goods)
                {
                    Reason = goods;
                    Skipped++;
                    continue;
                }

                // A port facility stands on the shore over water deep enough, a crane on a quay (issue #213).
                if (!unique && Simulation.Transport.PortSession.Refusal(entityManager, asset, p, Yaws[i]) is string notHere)
                {
                    Reason = notHere;
                    Skipped++;
                    continue;
                }

                TerraformContext context = Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game;
                BlueprintEarth ground = null;
                if (own != null)
                {
                    ground = EarthAt(entityManager, own.Blueprint, p, Yaws[i]);
                    if (ground.Refusal(context) is string noGround)
                    {
                        Reason = noGround;
                        Skipped++;
                        continue;
                    }
                }

                long lines = 0;
                if (dug)
                {
                    rooms.Clear();
                    PlacingUnderground.AddRooms(asset.Definition, p, Yaws[i], FrameAt(i), SizeAt(i), ground != null ? ground.HeightAfter : PlacingUnderground.Ground, rooms);
                    SitingVerdict found = below.Check(rooms);
                    lines = budget == null ? 0 : found?.RelocateCents ?? 0;
                    string why = PlacingUnderground.Reason(entityManager, found);
                    if (why != null && AsBuilt) LandmarksLeftOut.Post(entityManager, asset.Definition.Name, why, found.Blocking[0].At);
                    if (why == null && lines > 0 && !CanPay(entityManager, budget, lines, ground, context)) why = Core.Localization.Translations.Mark("The city cannot afford it.");
                    if (why != null)
                    {
                        Reason = why;
                        Skipped++;
                        continue;
                    }
                }

                if (ground != null)
                {
                    TerraformResult moved = ground.Move(context);
                    Earth = new TerraformResult
                    {
                        Applied = Earth.Applied || moved.Applied, Volume = Earth.Volume + moved.Volume, Cost = Earth.Cost + moved.Cost,
                        Cut = Earth.Cut + moved.Cut, Fill = Earth.Fill + moved.Fill,
                    };
                }

                int id = Stand(entityManager, asset, p, Yaws[i], FrameAt(i), SizeAt(i), Decks);
                if (own != null) PlacedBlueprints.Add(entityManager, own.Key, own.PackageVersion, new[] { (own.Blueprint.Units[0].Id, id) });
                if (lines > 0)
                {
                    budget.Pay(PlaceBlueprintCommand.BuildLine, lines);
                    LineCents += lines;
                    LinesPaid.Add((id, lines));
                }

                if (Placed == 0) FirstId = id;
                Placed++;
                if (unique) break; // a real landmark exists once
            }
        }

        /// <summary>Whether the city can pay for moving lines on top of the ground it levels, which is charged later.</summary>
        internal static bool CanPay(EntityManager em, Core.Economy.MunicipalBudget budget, long lines, BlueprintEarth ground, TerraformContext context)
        {
            long earth = ground == null ? 0 : (long)math.round(ground.Cost(context) * 100.0);
            long pending = em.World?.GetExistingSystemManaged<Simulation.Economy.EconomySystem>()?.UnchargedConstructionCents ?? 0;
            return budget.CanAfford(lines + earth + pending);
        }

        /// <summary>The blueprint that brings the ground of an asset put down by hand (a landmark in one piece, #1656), or null: it stands on the ground as it lies.</summary>
        internal static Core.Blueprints.BlueprintEntry WithItsGround(string assetId)
        {
            Core.Blueprints.BlueprintEntry own = MapSession.HasMap ? Core.Blueprints.BlueprintCatalog.Current?.OnePieceOf(assetId) : null;
            return own?.Blueprint == null || own.Blueprint.Ground.Count == 0 || own.Blueprint.TiedToItsPlace || !PlacedBlueprints.KeyFits(own.Key) ? null : own;
        }

        /// <summary>The ground of a landmark in one piece put down by hand at a place (#1656).</summary>
        internal static BlueprintEarth EarthAt(EntityManager em, Core.Blueprints.Blueprint blueprint, float2 p, float yaw, int exceptPlacedId = 0, bool quiet = false)
        {
            Core.Blueprints.GroundFrame frame = blueprint.FrameOfUnit(blueprint.Units[0], p.x, p.y, yaw);
            return new BlueprintEarth(em, blueprint, _ => frame, exceptPlacedId, quiet);
        }

        /// <summary>
        /// What the ground of a landmark put down or moved by hand would cost at a place, in cents, for a tool's preview;
        /// 0 for an asset that brings none, or one that stands only at its real place.
        /// </summary>
        public static long GroundCents(EntityManager em, string assetId, float2 position, float yaw, int movingId = 0)
        {
            if (!MapSession.HasMap || Core.GameSession.IsScenarioEditor) return 0;
            Core.Blueprints.Blueprint own = Core.Blueprints.BlueprintCatalog.Current?.OnePieceOf(assetId)?.Blueprint;
            if (own == null || own.Ground.Count == 0 || own.TiedToItsPlace) return 0;
            return (long)math.round(EarthAt(em, own, position, yaw, movingId, quiet: true).Cost(TerraformContext.Game) * 100.0);
        }

        /// <summary>
        /// Stands one copy of an asset at a place the caller has checked: the placed asset, the player's choice for its
        /// decks (#823, null for the asset's own) and its decks in their networks at their level (issue #591). Returns
        /// its id. A unit of a blueprint stands through here too (<see cref="PlaceBlueprintCommand"/>).
        /// </summary>
        internal static int Stand(EntityManager entityManager, CatalogAsset asset, float2 p, float yaw, PlacementFrame frame, float size, string[] decks)
        {
            int id = PlacedAssets.Place(entityManager, asset.Key, p, yaw, frame, size);
            if (decks != null && asset.Definition.Decks.Count > 0) PlacedDeckChoices.Set(entityManager, id, asset.Definition, decks); // #823
            if (asset.Definition.Decks.Count > 0)
            {
                // A structure carrying its own decks puts them into their networks at their level (issue #591).
                float ground = MapSession.HasMap ? MapSession.GroundHeight(p.x, p.y) : 0f;
                float sea = MapSession.HasMap ? MapSession.Current.Definition.SeaLevel : 0f;
                Simulation.Roads.RoadNetworkEditor.BuildLandmarkDecks(entityManager, id, asset.Definition, p, yaw,
                    StructureSpec.BaseHeight(asset.Definition, ground, sea), frame);
            }

            return id;
        }

        /// <summary>The size of copy <paramref name="i"/> (<see cref="Sizes"/>), snapped; the model's own (1) when none is given.</summary>
        float SizeAt(int i) => Sizes != null && Sizes.Length == Positions.Length ? PlacedAssets.SnapSize(Sizes[i]) : 1f;

        /// <summary>The frame of copy <paramref name="i"/> (<see cref="Frames"/>), or none.</summary>
        PlacementFrame FrameAt(int i) =>
            Frames != null && Frames.Length == Positions.Length * 4 ? new PlacementFrame(Frames[i * 4], Frames[i * 4 + 1], Frames[i * 4 + 2], Frames[i * 4 + 3]) : PlacementFrame.Identity;

        /// <summary>Whether a structure placed at <paramref name="p"/> has decks running onto the map (<see cref="LandmarkMapFit.DeckOnMap"/>).</summary>
        static bool DecksOnMap(AssetDefinition d, float2 p, float yaw, float2 min, float2 max)
        {
            if (!MapSession.HasMap || d.Decks == null || d.Decks.Count == 0) return false;
            float2 centre = (min + max) * 0.5f, size = max - min;
            return LandmarkMapFit.DeckOnMap(d, p.x - centre.x, p.y - centre.y, yaw, size.x, size.y);
        }

        /// <summary>Why a copy may not stand at a point under a bridge, or null when it fits (or has no size).</summary>
        internal static string UnderStructure(EntityManager entityManager, AssetDefinition d, float2 p, float yawDegrees, PlacementFrame frame)
        {
            if (d.WidthMetres <= 0 || d.DepthMetres <= 0 || d.HeightMetres <= 0) return null;
            // Through the placement's frame, as the model and its decks are drawn (issue #951).
            (double fx, double fz, double hw, double hd) = frame.Footprint(yawDegrees, d.WidthMetres, d.DepthMetres);
            var footprint = new Core.Zoning.Rect2(p, new float2((float)fx, (float)fz), new float2((float)hw, (float)hd));
            float ground = MapSession.GroundHeight(p.x, p.y);
            return StandsRefusal(entityManager, d, footprint, ground);
        }

        /// <summary>Why a model may not stand on a footprint: under a deck, on a goods terminal and, for a building, too near dangerous goods (#1363). A bench or a tree may stand near them.</summary>
        internal static string StandsRefusal(EntityManager entityManager, AssetDefinition d, in Core.Zoning.Rect2 footprint, float ground) =>
            Simulation.Freight.FreightZones.IsBuilding(d)
                ? Simulation.Roads.OverheadStructures.BuildingRefusal(entityManager, footprint, ground, (float)d.HeightMetres)
                : Simulation.Roads.OverheadStructures.HeightRefusal(entityManager, footprint, ground, (float)d.HeightMetres) ?? Simulation.Freight.FreightZones.PartRefusal(entityManager, footprint);

        /// <summary>
        /// Whether the game calendar offers the asset today (<see cref="AssetAvailability"/>).
        /// True when there is no clock yet.
        /// </summary>
        public static bool OfferedNow(EntityManager entityManager, CatalogAsset asset) =>
            !AssetCalendar.TryNow(entityManager, out long now) || AssetAvailability.IsAvailable(asset, now);

        /// <summary>Whether a copy of the asset already stands on the map.</summary>
        public static bool IsOnMap(EntityManager entityManager, uint assetKey)
        {
            foreach (PlacedAsset placed in PlacedAssets.All(entityManager))
            {
                if (placed.AssetKey == assetKey) return true;
            }

            return false;
        }
    }

    /// <summary>
    /// The game calendar for the pickers and tools that offer assets
    /// (<see cref="AssetAvailability"/>): what is offered today. Before a game
    /// has a clock everything is offered.
    /// </summary>
    public static class AssetCalendar
    {
        public static bool TryNow(EntityManager entityManager, out long calendarMs)
        {
            using EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            bool has = q.TryGetSingleton(out Core.SimClock clock);
            calendarMs = has ? clock.CalendarMs : 0;
            return has;
        }

        /// <summary>The calendar millisecond of the running game, or null when there is none.</summary>
        public static long? Now()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return null;
            return TryNow(world.EntityManager, out long now) ? now : (long?)null;
        }

        /// <summary>The day of a calendar millisecond, as an asset's or a landmark's dates are compared.</summary>
        public static AssetDate DayOf(long calendarMs) => AssetAvailability.DayOf(Core.Calendar.GameCalendar.ToDate(calendarMs));

        /// <summary>
        /// The real landmarks built as one, with who stands in for whom on this world's day (#1677); without a clock,
        /// with no date: every landmark then counts as standing.
        /// </summary>
        public static Core.Blueprints.LandmarkBlueprints Landmarks(EntityManager entityManager) =>
            Core.Blueprints.LandmarkBlueprints.On(TryNow(entityManager, out long now) ? DayOf(now) : (AssetDate?)null);

        /// <summary>Those of the running game, for the HUD and the tools.</summary>
        public static Core.Blueprints.LandmarkBlueprints Landmarks() =>
            Core.Blueprints.LandmarkBlueprints.On(Now() is long now ? DayOf(now) : (AssetDate?)null);

        /// <summary>Whether the running game's calendar offers the asset today.</summary>
        public static bool Offered(CatalogAsset asset)
        {
            long? now = Now();
            return !now.HasValue || AssetAvailability.IsAvailable(asset, now.Value);
        }

        /// <summary>The assets the running game's calendar offers today, in their order.</summary>
        public static System.Collections.Generic.List<CatalogAsset> Offered(System.Collections.Generic.IEnumerable<CatalogAsset> assets)
        {
            long? now = Now();
            return now.HasValue ? AssetAvailability.Filter(assets, now.Value) : new System.Collections.Generic.List<CatalogAsset>(assets);
        }
    }

    /// <summary>Removes the hand-placed assets standing within a radius of a map point.</summary>
    public sealed class RemovePlacedAssetsCommand : ISimCommand, IPlacedCommand, IValidatedCommand, IMultiGovernedCommand, Core.Notifications.ICommandOutcome
    {
        // A structure's decks go with it (#591), and with them any line buried there: another level's is not the town's to destroy (#818).
        [Net.RulesOnly] public readonly bool Editor = Core.GameSession.IsScenarioEditor;

        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's would go with a deck.</summary>
        public bool AsState { get; set; }

        /// <summary>Why nothing was removed (translatable), or null.</summary>
        public string Reason { get; private set; }

        public bool DidSomething => Removed > 0;

        /// <summary>
        /// The ids of the assets this would remove: those standing within the radius, but for the units of placed
        /// blueprints, which go only with their whole (#1623, <see cref="RemoveBlueprintCommand"/>).
        /// </summary>
        public static System.Collections.Generic.HashSet<int> IdsNear(EntityManager em, float2 centre, float radius)
        {
            var ids = new System.Collections.Generic.HashSet<int>();
            System.Collections.Generic.HashSet<int> units = PlacedBlueprints.UnitIds(em);
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (math.distancesq(a.Position, centre) <= radius * radius && !units.Contains(a.Id)) ids.Add(a.Id);
            }

            return ids;
        }

        /// <summary>The placed blueprint a unit standing within the radius belongs to (the nearest unit's), or null: what <see cref="IdsNear"/> leaves standing.</summary>
        public static PlacedBlueprints.Record WholeNear(EntityManager em, float2 centre, float radius)
        {
            System.Collections.Generic.HashSet<int> units = PlacedBlueprints.UnitIds(em);
            if (units.Count == 0) return null;
            int nearest = 0;
            float best = radius * radius;
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                float d = math.distancesq(a.Position, centre);
                if (!units.Contains(a.Id) || d > best) continue;
                best = d;
                nearest = a.Id;
            }

            return nearest == 0 ? null : PlacedBlueprints.OfAsset(em, nearest);
        }

        public System.Collections.Generic.IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Core.Politics.Permissions.PropsPlace;
            if (AsState && !Editor && Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(em, IdsNear(em, Centre, Radius)) != null)
            {
                yield return Core.Politics.Permissions.StateGrid;
            }
        }

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.Range("Radius", Radius, 0.1f, MaxRadius);

        public const float MaxRadius = 200f;

        public readonly float2 Centre;
        public readonly float Radius;

        public int Removed { get; private set; }

        /// <summary>
        /// What would put back each building it took that keeps room below ground (#1688): its player's proof that the lines
        /// there were moved for it already, when the undo of an area bulldoze stands it again (<see cref="UndoLedger"/>).
        /// </summary>
        [Net.NotSent] public System.Collections.Generic.List<PlaceAssetsCommand> Remakes { get; private set; } = new System.Collections.Generic.List<PlaceAssetsCommand>();

        public RemovePlacedAssetsCommand(float2 centre, float radius)
        {
            Centre = PlacedAssets.Snap(centre);
            Radius = math.clamp(radius, 0.1f, MaxRadius);
        }

        /// <summary>
        /// The centre and every asset it would remove (issue #549): a district's
        /// office may remove props only in its district, and a brush's centre
        /// and rim can miss a sliver of another district inside the circle.
        /// </summary>
        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new System.Collections.Generic.List<float2> { Centre };
            System.Collections.Generic.HashSet<int> ids = IdsNear(em, Centre, Radius);
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (ids.Contains(a.Id)) places.Add(a.Position);
            }

            return places;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            System.Collections.Generic.HashSet<int> ids = IdsNear(entityManager, Centre, Radius);
            if (!Editor && !AsState &&
                (Reason = Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(entityManager, ids)) != null)
            {
                return;
            }

            // A structure whose track has a drawn platform (#1388) or a loading place (#1363) beside it goes only once they have.
            if ((Reason = Simulation.Stations.PlatformGuard.DeckRemovalRefusal(entityManager, ids)
                ?? Simulation.Freight.FreightGuard.DeckRemovalRefusal(entityManager, ids)) != null)
            {
                return;
            }

            if (ids.Count > 0)
            {
                foreach (PlacedAsset a in PlacedAssets.All(entityManager))
                {
                    if (!ids.Contains(a.Id) || !(AssetCatalog.Current?.Find(a.AssetKey) is CatalogAsset asset) || !AssetUnderground.TakesRoom(asset.Definition)) continue;
                    Remakes.Add(new PlaceAssetsCommand(asset.FullId, a.Position, a.Yaw));
                }
            }

            Removed = PlacedAssets.Remove(entityManager, ids);

            // A unit of a placed blueprint stays: it goes only with its whole (#1623).
            if (Removed == 0 && WholeNear(entityManager, Centre, Radius) is PlacedBlueprints.Record whole)
            {
                // TRANSLATORS: Why the removal tool left a piece of a landmark standing (#1623). {0} is the landmark's name
                Reason = Core.Localization.Translations.T("Part of {0}: it is removed as a whole.", Core.Localization.Translations.T(whole.Name));
            }
        }
    }

    /// <summary>
    /// Moves one hand-placed asset by its id to a new map position and
    /// heading (issue #591): a structure's decks are removed and put in
    /// again where it now stands, joined to what is there. Off the map, or
    /// under a bridge where it does not fit, it stays where it is.
    /// </summary>
    public sealed class MovePlacedAssetCommand : ISimCommand, IPlacedCommand, IValidatedCommand, IMultiGovernedCommand
    {
        [Net.RulesOnly] public readonly bool Editor = Core.GameSession.IsScenarioEditor;

        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's under its decks would go (#818).</summary>
        public bool AsState { get; set; }

        public System.Collections.Generic.IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Core.Politics.Permissions.PropsPlace;
            if (AsState && !Editor && Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(em, new[] { Id }) != null)
            {
                yield return Core.Politics.Permissions.StateGrid;
            }
        }

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(CommandLimits.Range("Id", Id, 1, int.MaxValue), CommandLimits.Range("Yaw", Yaw, 0f, 360f));

        public readonly int Id;
        public readonly float2 Position;
        public readonly float Yaw;

        /// <summary>What moving the pipes and cables in the way below ground cost the city, cents (#1688); 0 for none, and in the scenario editor.</summary>
        public long LineCents { get; private set; }

        /// <summary>
        /// It goes back to where it stood a moment ago, proved (<see cref="UndoMoveAssetCommand"/>): the lines there were moved
        /// for it already and are not paid again. Never sent, so a peer cannot claim it.
        /// </summary>
        [Net.NotSent] public bool LinesMoved { get; set; }

        /// <summary>Whether it moved; why not (marked for translation) when it did not.</summary>
        public bool Moved { get; private set; }
        public string Reason { get; private set; }

        /// <summary>Once moved, where it stood before and its heading there, for the undo (<see cref="MoveUndo"/>).</summary>
        [Net.NotSent] public float2 From { get; private set; }
        [Net.NotSent] public float FromYaw { get; private set; }

        /// <summary>It stood where a real map placed it, through the map's own projection, which a move gives up: that is not undone, as a real landmark is not (#1661).</summary>
        [Net.NotSent] public bool FromItsRealPlace { get; private set; }

        public MovePlacedAssetCommand(int id, float2 position, float yaw)
        {
            Id = id;
            Position = PlacedAssets.Snap(position);
            Yaw = PlacedAssets.SnapYaw(yaw);
        }

        /// <summary>Where it stands now and where it goes: an office may move it only within its district.</summary>
        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new System.Collections.Generic.List<float2> { Position };
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (a.Id == Id) places.Add(a.Position);
            }

            return places;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            PlacedAsset? found = null;
            foreach (PlacedAsset a in PlacedAssets.All(entityManager))
            {
                if (a.Id == Id) found = a;
            }

            if (found == null)
            {
                Reason = Core.Localization.Translations.Mark("There is nothing placed with that number.");
                return;
            }

            // A unit of a placed blueprint is not moved alone (#1623).
            PlacedBlueprints.Record whole = PlacedBlueprints.OfAsset(entityManager, Id);
            if (whole != null && !whole.OnePiece)
            {
                // TRANSLATORS: Why a piece of a landmark was not moved (#1623). {0} is the landmark's name
                Reason = Core.Localization.Translations.T("Part of {0}: it is not moved alone.", Core.Localization.Translations.T(whole.Name));
                return;
            }

            if (MapSession.HasMap)
            {
                float2 min = MapSession.Current.Definition.Min, max = MapSession.Current.Definition.Max;
                if (Position.x < min.x || Position.y < min.y || Position.x > max.x || Position.y > max.y)
                {
                    Reason = Core.Localization.Translations.Mark("That is off the map.");
                    return;
                }
            }

            CatalogAsset asset = AssetCatalog.Current?.Find(found.Value.AssetKey);
            // Never onto a carriageway, a track, a junction, a building or a facility (issue #841); it does not stand in its own way.
            if (asset != null && PropSiting.First(PropSiting.Refusals(entityManager, asset.Definition, new[] { Position }, new[] { Yaw }, Id)) is string inTheWay)
            {
                Reason = inTheWay;
                return;
            }

            if (asset != null && !asset.Definition.Unique && UnderStructureAt(entityManager, asset.Definition, Position, Yaw) is string refused)
            {
                Reason = refused;
                return;
            }

            if (asset != null && !Editor && PlaceAssetsCommand.LandmarkRefusal(entityManager, asset.Definition, Position, Yaw) is string goods)
            {
                Reason = goods;
                return;
            }

            // A port facility moves only to where it could be placed (issue #618; the placing rule of #213).
            if (asset != null && !asset.Definition.Unique && Simulation.Transport.PortSession.Refusal(entityManager, asset, Position, Yaw) is string notHere)
            {
                Reason = notHere;
                return;
            }

            // Its decks are taken out and put in again, without what was buried under them (#818).
            if (!Editor && !AsState && Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(entityManager, new[] { Id }) is string states)
            {
                Reason = states;
                return;
            }

            // Its decks are taken out and put in again: not with a platform (#1388) or a loading place (#1363) beside their track.
            // A real landmark is never moved (#1665): it stands where it stands in reality. Only the scenario editor and god mode move one.
            if (whole?.Entry?.Blueprint is Core.Blueprints.Blueprint real && real.StandsOnRealMaps
                && !Editor && Core.Setup.GameSetup.Current?.Has(Core.Setup.Cheats.GodModeGovernment) != true)
            {
                // TRANSLATORS: Why a real landmark was not moved (#1665). {0} is the landmark's name
                Reason = Core.Localization.Translations.T("{0} is a real landmark: it is not moved.", Core.Localization.Translations.T(whole.Name));
                return;
            }

            if (asset != null && asset.Definition.Decks.Count > 0
                && (Simulation.Stations.PlatformGuard.DeckRemovalRefusal(entityManager, new[] { Id }) ?? Simulation.Freight.FreightGuard.DeckRemovalRefusal(entityManager, new[] { Id })) is string platform)
            {
                Reason = platform;
                return;
            }

            // A landmark in one piece levels the ground where it goes; what it leaves stays as it made it (#1656).
            BlueprintEarth earth = null;
            TerraformContext context = Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game;
            if (whole?.Entry?.Blueprint is Core.Blueprints.Blueprint own && own.Ground.Count > 0 && MapSession.HasMap)
            {
                if (!Editor && own.TiedToItsPlace)
                {
                    Reason = Core.Localization.Translations.T("It stands only at its real place, on a map made from it.");
                    return;
                }

                if (!own.TiedToItsPlace)
                {
                    earth = PlaceAssetsCommand.EarthAt(entityManager, own, Position, Yaw, Id);
                    if ((Reason = earth.Refusal(context)) != null) return;
                }
            }

            // Where it goes nothing below ground is in the way of what it keeps there (#1688), as where it is placed.
            long lines = 0;
            Core.Economy.MunicipalBudget budget = Editor ? null : Core.Economy.EconomySession.Current?.Budget;
            if (asset != null)
            {
                var rooms = new System.Collections.Generic.List<UndergroundVolume>();
                PlacingUnderground.AddRooms(asset.Definition, Position, Yaw, PlacementFrame.Identity, found.Value.SizeFactor, earth != null ? earth.HeightAfter : PlacingUnderground.Ground, rooms);
                SitingVerdict below = new PlacingUnderground(entityManager, new[] { Id }).Check(rooms);
                if ((Reason = PlacingUnderground.Reason(entityManager, below)) != null) return;
                lines = budget == null || LinesMoved ? 0 : below?.RelocateCents ?? 0;
                if (lines > 0 && !PlaceAssetsCommand.CanPay(entityManager, budget, lines, earth, context))
                {
                    Reason = Core.Localization.Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            earth?.Move(context);
            Moved = PlacedAssets.Move(entityManager, Id, Position, Yaw, out PlacedAsset moved);
            (From, FromYaw, FromItsRealPlace) = (found.Value.Position, found.Value.Yaw, math.any(found.Value.Frame != float4.zero));
            if (Moved && lines > 0)
            {
                budget.Pay(PlaceBlueprintCommand.BuildLine, lines);
                LineCents = lines;
            }

            if (!Moved || asset == null || asset.Definition.Decks.Count == 0) return;

            // Its decks go as a demolished road and come back where it now stands, its own platforms with them (#1524).
            float BaseAt(float2 at) => StructureSpec.BaseHeight(asset.Definition, MapSession.HasMap ? MapSession.GroundHeight(at.x, at.y) : 0f,
                MapSession.HasMap ? MapSession.Current.Definition.SeaLevel : 0f);
            float2 old = found.Value.Position;
            var platforms = Simulation.Stations.LandmarkPlatforms.TakeOff(entityManager, Id, new float3(old.x, BaseAt(old), old.y), found.Value.Yaw);
            float ground = BaseAt(moved.Position);
            Simulation.Roads.RoadNetworkEditor.RemoveLandmarkDecks(entityManager, new System.Collections.Generic.HashSet<int> { Id });
            Simulation.Roads.RoadNetworkEditor.BuildLandmarkDecks(entityManager, Id, asset.Definition, moved.Position, moved.Yaw, ground);
            platforms.PutBack(entityManager, new float3(moved.Position.x, ground, moved.Position.y), moved.Yaw);
        }

        static string UnderStructureAt(EntityManager entityManager, AssetDefinition d, float2 p, float yawDegrees)
        {
            if (d.WidthMetres <= 0 || d.DepthMetres <= 0 || d.HeightMetres <= 0) return null;
            float yaw = math.radians(yawDegrees);
            var footprint = new Core.Zoning.Rect2(p, new float2(math.sin(yaw), math.cos(yaw)), new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f);
            return PlaceAssetsCommand.StandsRefusal(entityManager, d, footprint, MapSession.GroundHeight(p.x, p.y));
        }
    }

    /// <summary>Removes every hand-placed asset in the city.</summary>
    public sealed class ClearPlacedAssetsCommand : ISimCommand, IMultiGovernedCommand, Core.Notifications.ICommandOutcome
    {
        [Net.RulesOnly] public readonly bool Editor = Core.GameSession.IsScenarioEditor;

        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's under a structure's decks would go (#818).</summary>
        public bool AsState { get; set; }

        public int Removed { get; private set; }

        /// <summary>Why nothing was removed (translatable), or null.</summary>
        public string Reason { get; private set; }

        public bool DidSomething => Removed > 0;

        static string DeckRefusal(EntityManager em) => Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(em, AllIds(em));

        static System.Collections.Generic.HashSet<int> AllIds(EntityManager em)
        {
            var ids = new System.Collections.Generic.HashSet<int>();
            foreach (PlacedAsset a in PlacedAssets.All(em)) ids.Add(a.Id);
            return ids;
        }

        public System.Collections.Generic.IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return Core.Politics.Permissions.PropsPlace;
            if (AsState && !Editor && DeckRefusal(em) != null) yield return Core.Politics.Permissions.StateGrid;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!Editor && !AsState && (Reason = DeckRefusal(entityManager)) != null)
            {
                return;
            }

            if ((Reason = Simulation.Stations.PlatformGuard.DeckRemovalRefusal(entityManager, AllIds(entityManager)) ?? Simulation.Freight.FreightGuard.DeckRemovalRefusal(entityManager, AllIds(entityManager))) != null)
            {
                return;   // #1388, #1363
            }

            Removed = PlacedAssets.RemoveAll(entityManager);
        }
    }

    /// <summary>
    /// Thins the trees standing within a radius of a map point down to a
    /// density (the forest brush, issue #698): of the hand-placed trees there,
    /// as many go as stand above <see cref="Density"/>, picked from
    /// <see cref="Seed"/> and each tree's id (<see cref="ForestBrush.Thin"/>),
    /// so every machine takes the same ones. Only trees: props, structures
    /// and their decks stay.
    /// </summary>
    public sealed class ThinPlacedTreesCommand : ISimCommand, IPlacedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(CommandLimits.Range("Radius", Radius, 0.1f, ForestBrush.MaxRadius), CommandLimits.Range("Density", Density, ForestBrush.MinDensity, ForestBrush.MaxDensity));

        public readonly float2 Centre;
        public readonly float Radius;

        /// <summary>Trees a hectare left standing.</summary>
        public readonly float Density;

        public readonly int Seed;

        public int Removed { get; private set; }

        public bool DidSomething => Removed > 0;

        public ThinPlacedTreesCommand(float2 centre, float radius, float density, int seed)
        {
            Centre = PlacedAssets.Snap(centre);
            Radius = math.clamp(radius, 0.1f, ForestBrush.MaxRadius);
            Density = math.clamp(density, ForestBrush.MinDensity, ForestBrush.MaxDensity);
            Seed = seed;
        }

        /// <summary>The hand-placed trees within the radius, by id.</summary>
        public static System.Collections.Generic.List<PlacedAsset> TreesNear(EntityManager em, float2 centre, float radius)
        {
            var trees = new System.Collections.Generic.List<PlacedAsset>();
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return trees;
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (math.distancesq(a.Position, centre) > radius * radius) continue;
                if (Core.Terrain.Layers.GreenCover.IsTree(catalog.Find(a.AssetKey)?.Definition)) trees.Add(a);
            }

            return trees;
        }

        /// <summary>The centre and every tree it may take: an office may thin only in its district.</summary>
        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em)
        {
            var places = new System.Collections.Generic.List<float2> { Centre };
            foreach (PlacedAsset a in TreesNear(em, Centre, Radius)) places.Add(a.Position);
            return places;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var ids = new System.Collections.Generic.List<int>();
            foreach (PlacedAsset a in TreesNear(entityManager, Centre, Radius)) ids.Add(a.Id);
            System.Collections.Generic.List<int> taken = ForestBrush.Thin(ids, ForestBrush.Target(Radius, Density), (ulong)(uint)Seed);
            Removed = PlacedAssets.Remove(entityManager, taken);
        }
    }
}
