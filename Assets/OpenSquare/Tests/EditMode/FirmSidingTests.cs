using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Firms' own sidings in a city (#1363): a place drawn on a firm's lot is that firm's, and it follows whichever firm is in
    /// the building, and the next building on the land.
    /// </summary>
    public class FirmSidingTests
    {
        const long Rich = 1_000_000_000_00;
        // Where shorter places are needed than a container pad, which is 100 m at least.
        const LoadingPlaceKind Dock = LoadingPlaceKind.GoodsDockRail;
        const int Me = 0;
        static readonly float3 OnTrack = new float3(375f, 0f, 0f);

        World m_World;
        bool m_Editor;
        MunicipalBudget m_Budget;
        long m_Start;
        FirmSidingWatch m_Watch;
        IndustryDef m_Works, m_Hair;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("firm sidings");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "parts", Name = "Machine parts", Sector = GoodSector.Manufactured, Cargo = CargoClass.General, Containerised = true, WorldPriceCents = 100_00 });
            catalog.Add(new GoodDef { Id = "haircut", Name = "Haircuts", Sector = GoodSector.Service, WorldPriceCents = 10_00 });
            m_Works = new IndustryDef { Id = "works", Name = "Machine works" };
            m_Works.Outputs.Add(new GoodRate(0, 1_000));
            catalog.Add(m_Works);
            m_Hair = new IndustryDef { Id = "hair", Name = "Hairdresser", Kind = IndustryKind.Service, LandUse = "commercial" };
            m_Hair.Outputs.Add(new GoodRate(1, 1_000));
            catalog.Add(m_Hair);
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            m_Budget.Receive("grants:test", Rich);
            m_Start = m_Budget.BalanceCents;
            m_Watch = new FirmSidingWatch();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().CalendarMs;
            }
        }

        Entity Track(float z = 0f, float from = 0f, float to = 600f)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(from, 0f, z), new float3(to, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return RoadNetworkEditor.FindSegment(Em, new float3((from + to) * 0.5f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        // A building 40 m from the track on a lot that reaches nearly to it, between two points along the track.
        Entity Factory(float from = 280f, float to = 470f, float homes = 0f, float industry = 2_000f)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            PersistentIds.Assign(Em, e);
            float middle = (from + to) * 0.5f, half = (to - from) * 0.5f;
            Em.SetComponentData(e, new Building
            {
                Plot = new Rect2(new float2(middle, 45f), new float2(0f, 1f), new float2(half, 40f)), Footprint = new Rect2(new float2(middle, 60f), new float2(0f, 1f), new float2(half - 5f, 20f)),
                Zone = 1, Floors = 1, GroundFloorHeight = 6f, UpperFloorHeight = 3f, IndustryArea = industry, HousingArea = homes, BuiltYear = 2000,
            });
            Em.AddComponentData(e, new FirmSiteSlot { Id = BuildingPlacement.Bump(Em, true), FirmId = -1 });
            return e;
        }

        Firm MoveIn(Entity building, IndustryDef industry)
        {
            FirmSiteSlot slot = Em.GetComponentData<FirmSiteSlot>(building);
            Firm firm = EconomySession.Current.Found(industry, new FirmSite { Id = slot.Id, LandUse = "industrial", FloorAreaM2 = 2_000 });
            slot.FirmId = firm.Id;
            Em.SetComponentData(building, slot);
            return firm;
        }

        void MoveOut(Entity building)
        {
            FirmSiteSlot slot = Em.GetComponentData<FirmSiteSlot>(building);
            slot.FirmId = -1;
            Em.SetComponentData(building, slot);
        }

        void PullDown(Entity building)
        {
            Em.DestroyEntity(building);
            BuildingPlacement.Bump(Em);
        }

        static DrawLoadingPlaceCommand Pad(float from = 300f, float to = 450f, LoadingPlaceKind kind = LoadingPlaceKind.ContainerPad, sbyte side = -1, float width = 20f) =>
            new DrawLoadingPlaceCommand(OnTrack, from, to, side, width, kind, PlaceFlags.None, TankProduct.None);

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        DrawLoadingPlaceCommand Drawn(DrawLoadingPlaceCommand command)
        {
            Assert.That(Do(command).Reason, Is.Null);
            return command;
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        TerminalModel Model(Entity terminal)
        {
            Assert.That(FreightQueries.TryModel(Em, terminal, out TerminalModel m), Is.True);
            return m;
        }

        long IdOf(Entity e) => (long)PersistentIds.Of(Em, e);

        // Whether a tick raises the version.
        bool Raised()
        {
            int before = FreightQueries.Version;
            m_Watch.Follow(Em);
            return FreightQueries.Version != before;
        }

        [Test]
        public void APlaceOnAFirmsLotIsItsSidingAndAskedForInThePrice()
        {
            Entity factory = Factory(), segment = Track();
            Firm firm = MoveIn(factory, m_Works);
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, Pad().Request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.FirmBuilding, Is.EqualTo(IdOf(factory)));
            Assert.That(plan.CostCents, Is.EqualTo(FreightPartCosts.Marked(FreightQueries.ValueOf(plan), false) + FreightPartChecks.ConnectionCents(YardConnection.GroundFrame)));
            Assert.That(FreightQueries.BringsConnection(Em, segment, Pad().Request), Is.EqualTo(YardConnection.GroundFrame), "as the cursor says");

            Assert.That(Drawn(Pad()).CostCents, Is.EqualTo(plan.CostCents));
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(m_Start - plan.CostCents), "the city pays to build it");
            Assert.That(Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>()).Flags & PlaceFlags.FirmOwned, Is.EqualTo(PlaceFlags.FirmOwned));
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>());
            Assert.That(t.FirmBuilding, Is.EqualTo(IdOf(factory)));
            Assert.That(t.Connection, Is.EqualTo(YardConnection.GroundFrame));
            TerminalModel m = Model(Only<FreightTerminal>());
            Assert.That(m.FirmGone, Is.False);
            Assert.That(m.FirmSite, Is.EqualTo(firm.SiteId), "the premises' id, not the building's");
            Assert.That(m.NeedsConnection, Is.False);
        }

        [Test]
        public void ASecondPlaceIsTheSameSidingAndAPublicOneBesideItIsNot()
        {
            Entity factory = Factory(280f, 400f);
            Track();
            MoveIn(factory, m_Works);
            Drawn(Pad(285f, 335f, Dock));
            long first = m_Budget.BalanceCents;
            DrawLoadingPlaceCommand second = Drawn(Pad(340f, 390f, Dock));
            Entity siding = Only<FreightTerminal>();
            Assert.That(second.CostCents, Is.EqualTo(first - m_Budget.BalanceCents));
            Assert.That(FreightQueries.Of<LoadingPlace>(Em, siding).Count, Is.EqualTo(2));
            Drawn(Pad(405f, 455f, Dock));
            Assert.That(FreightQueries.All<FreightTerminal>(Em).Count, Is.EqualTo(2), "a public terminal of its own, though it lies next to it");
            Assert.That(FreightQueries.Of<LoadingPlace>(Em, siding).Count, Is.EqualTo(2));
        }

        [Test]
        public void HomesTheBuildingItselfAndRampsRefuseOne()
        {
            Entity segment = Track();
            Entity homes = Factory(homes: 3_000f, industry: 100f);
            Assert.That(FreightQueries.Check(Em, segment, Pad().Request).Allowed, Is.False, "homes");
            PullDown(homes);
            Entity real = Factory();
            Building unzoned = Em.GetComponentData<Building>(real);
            unzoned.Zone = 0;
            Em.SetComponentData(real, unzoned);
            Em.RemoveComponent<FirmSiteSlot>(real);
            Assert.That(FreightQueries.Check(Em, segment, Pad().Request).Allowed, Is.False, "a real place's building no firm can move into");
            PullDown(real);

            Entity factory = Factory();
            MoveIn(factory, m_Hair);
            LoadingPlacePlan none = FreightQueries.Check(Em, segment, Pad().Request);
            Assert.That(none.Allowed, Is.False);
            Assert.That(none.Reason, Is.EqualTo(FirmLots.NoGoods));
            MoveOut(factory);
            Assert.That(FreightQueries.Check(Em, segment, Pad().Request).Allowed, Is.True, "an empty factory may have one, closed");
            LoadingPlacePlan trailers = FreightQueries.Check(Em, segment, Pad(kind: LoadingPlaceKind.TrailerTransfer).Request);
            Assert.That(trailers.Allowed, Is.False, "trailers come by lorry");

            Building b = Em.GetComponentData<Building>(factory);
            b.Footprint = new Rect2(new float2(375f, 40f), new float2(0f, 1f), new float2(80f, 30f));
            Em.SetComponentData(factory, b);
            Assert.That(FreightQueries.Check(Em, segment, Pad().Request).Allowed, Is.False, "over the building");
        }

        [Test]
        public void NoParcelPlaceOnAPlatformOnTheLot()
        {
            Entity factory = Factory(), segment = Track();
            MoveIn(factory, m_Works);
            // The lot begins 5 m from the track: a platform wide enough to lie mostly on it.
            Assert.That(StationEditor.CreatePlatform(Em, segment, 300f, 450f, -1, 12f, PlatformKind.Heavy, default), Is.Not.EqualTo(Entity.Null));
            DrawLoadingPlaceCommand Parcels() => new DrawLoadingPlaceCommand(OnTrack, 330f, 410f, -1, 12f, LoadingPlaceKind.ParcelPlatform, PlaceFlags.None, TankProduct.None);
            Assert.That(Do(Parcels()).Reason, Is.EqualTo(LoadingPlaceChecks.NotAtFirms));
            Assert.That(FreightQueries.Any(Em), Is.False);
            PullDown(factory);
            Assert.That(Do(Parcels()).Reason, Is.Null, "nobody's land");
        }

        [Test]
        public void LessThanHalfOnTheLotIsRefusedAsBefore()
        {
            Factory(400f, 580f);
            Entity segment = Track();
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, Pad(300f, 450f).Request);
            Assert.That(plan.FirmBuilding, Is.Zero);
            Assert.That(plan.Allowed, Is.False, "somebody else's lot");
        }

        [Test]
        public void ItClosesWithTheFirmAndOpensForTheNextAndTheVersionRisesJustThen()
        {
            Entity factory = Factory();
            Track();
            Firm first = MoveIn(factory, m_Works);
            Drawn(Pad());
            Entity siding = Only<FreightTerminal>();
            m_Watch.Follow(Em);
            Assert.That(Raised(), Is.False, "nothing happened");
            MoveOut(factory);
            Assert.That(Raised(), Is.True);
            Assert.That(Raised(), Is.False);
            Assert.That(Model(siding).FirmGone, Is.True);
            Assert.That(Model(siding).Missing, Is.Not.Null);
            Firm next = MoveIn(factory, m_Works);
            Assert.That(next.Id, Is.Not.EqualTo(first.Id));
            Assert.That(Raised(), Is.True);
            Assert.That(Model(siding).FirmGone, Is.False, "the next firm in the building has it");
            Assert.That(Raised(), Is.False);
            BuildingPlacement.Bump(Em);
            Assert.That(Raised(), Is.False, "a building elsewhere");
        }

        [Test]
        public void ARepairThatGivesItsPremisesAnotherIdIsNoticed()
        {
            Entity factory = Factory();
            Track();
            MoveIn(factory, m_Works);
            Drawn(Pad());
            Entity siding = Only<FreightTerminal>();
            m_Watch.Follow(Em);
            int before = Model(siding).FirmSite;
            Em.RemoveComponent<FirmSiteSlot>(factory);
            Assert.That(Raised(), Is.True);
            Assert.That(Model(siding).FirmSite, Is.EqualTo(-1));
            Em.AddComponentData(factory, new FirmSiteSlot { Id = BuildingPlacement.Bump(Em, true), FirmId = -1 });
            MoveIn(factory, m_Works);
            Assert.That(Raised(), Is.True);
            Assert.That(Model(siding).FirmSite, Is.GreaterThan(before));
            Assert.That(Model(siding).FirmGone, Is.False);
            Assert.That(Em.GetComponentData<FreightTerminal>(siding).FirmBuilding, Is.EqualTo(IdOf(factory)), "the building is the same");
        }

        [Test]
        public void TheNextBuildingOnTheLandTakesItOver()
        {
            Entity factory = Factory();
            Track();
            MoveIn(factory, m_Works);
            Drawn(Pad());
            Entity siding = Only<FreightTerminal>();
            m_Watch.Follow(Em);
            long gone = IdOf(factory);
            PullDown(factory);
            Assert.That(Raised(), Is.True);
            Assert.That(Model(siding).FirmGone, Is.True);
            Assert.That(Em.GetComponentData<FreightTerminal>(siding).FirmBuilding, Is.EqualTo(gone));

            Entity house = Factory(homes: 3_000f, industry: 0f);
            m_Watch.Follow(Em);
            Assert.That(Em.GetComponentData<FreightTerminal>(siding).FirmBuilding, Is.EqualTo(gone), "not a house's");
            PullDown(house);
            Entity works = Factory();
            Assert.That(Raised(), Is.True);
            Assert.That(Em.GetComponentData<FreightTerminal>(siding).FirmBuilding, Is.EqualTo(IdOf(works)));
            Assert.That(Model(siding).FirmGone, Is.True, "nobody in it yet");
            MoveIn(works, m_Works);
            Assert.That(Raised(), Is.True);
            Assert.That(Model(siding).FirmGone, Is.False);
        }

        [Test]
        public void ASidingUnderTwoNewBuildingsIsSharedOutPlaceByPlace()
        {
            Entity factory = Factory();
            Track();
            Drawn(Pad(285f, 335f, Dock));
            Drawn(Pad(340f, 390f, Dock));
            Drawn(Pad(400f, 450f, Dock));
            Entity siding = Only<FreightTerminal>();
            m_Watch.Follow(Em);
            PullDown(factory);
            Entity left = Factory(280f, 337f), middle = Factory(338f, 395f);
            m_Watch.Follow(Em);
            List<Entity> all = FreightQueries.All<FreightTerminal>(Em);
            Assert.That(all.Count, Is.EqualTo(3), "one for each building, and what lies by none");
            Assert.That(Em.GetComponentData<FreightTerminal>(siding).FirmBuilding, Is.EqualTo(IdOf(left)), "the first keeps the terminal");
            foreach (Entity e in all)
            {
                Assert.That(FreightQueries.Of<LoadingPlace>(Em, e).Count, Is.EqualTo(1));
                Assert.That(Em.GetComponentData<FreightTerminal>(e).Connection, Is.EqualTo(YardConnection.GroundFrame), "nobody pays for the points again");
            }

            Assert.That(FreightQueries.SidingAt(Em, middle), Is.Not.EqualTo(Entity.Null).And.Not.EqualTo(siding));
            Assert.That(Raised(), Is.False);
        }

        [Test]
        public void DrawingItIsOneUndoWithItsPriceBack()
        {
            Factory();
            Entity segment = Track();
            DrawLoadingPlaceCommand draw = Drawn(Pad());
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(draw, Now, 1, 0.0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.LoadingPlace));
            Assert.That(Do((UndoBuildCommand)entry.Inverse).RefundCents, Is.EqualTo(draw.CostCents));
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(m_Start));
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.None));
        }

        [Test]
        public void ReshapedItStaysHalfOnTheLot()
        {
            Factory(280f, 400f);
            Track();
            Drawn(Pad(290f, 390f));
            Entity place = Only<LoadingPlace>();
            Assert.That(FreightQueries.CheckResize(Em, place, 285f, 398f, 20f).Allowed, Is.True, FreightQueries.CheckResize(Em, place, 285f, 398f, 20f).Reason);
            LoadingPlacePlan far = FreightQueries.CheckResize(Em, place, 290f, 590f, 20f);
            Assert.That(far.Allowed, Is.False);
            Assert.That(far.Reason, Is.EqualTo(FirmLots.OffLot));
            ResizeLoadingPlaceCommand wider = Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, place), 290f, 398f, 20f));
            Assert.That(wider.Reason, Is.Null);
            Assert.That(Em.GetComponentData<LoadingPlace>(place).Flags & PlaceFlags.FirmOwned, Is.EqualTo(PlaceFlags.FirmOwned));
            Assert.That(FreightQueries.RestoreRefusal(Em, place, Em.GetComponentData<LoadingPlace>(place)), Is.Null, "its undo is not stopped by its own lot");
        }

        [Test]
        public void ARemovedOneComesBackAlsoWhenTheBuildingChangedMeanwhile()
        {
            Entity factory = Factory();
            Track();
            Drawn(Pad());
            ulong id = PersistentIds.Of(Em, Only<FreightTerminal>());
            RestoreAreaFreightCommand Take()
            {
                RemoveLoadingPlaceCommand remove = Do(new RemoveLoadingPlaceCommand(FreightQueries.Middle(Em, Only<LoadingPlace>())));
                Assert.That(remove.Reason, Is.Null);
                Assert.That(FreightQueries.Any(Em), Is.False);
                UndoLedger.Note(Em, remove, Me);
                remove.Remake.Issuer = Me;
                return remove.Remake;
            }

            RestoreAreaFreightCommand back = Take();
            Do(back);
            Assert.That(back.Undone, Is.EqualTo(1), back.Reason);
            Assert.That(PersistentIds.Of(Em, Only<FreightTerminal>()), Is.EqualTo(id));
            Assert.That(Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).FirmBuilding, Is.EqualTo(IdOf(factory)));

            back = Take();
            PullDown(factory);
            Entity works = Factory();
            Do(back);
            Assert.That(back.Undone, Is.EqualTo(1), back.Reason);
            Assert.That(Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).FirmBuilding, Is.EqualTo(IdOf(works)), "the building there now has it");
        }

        [Test]
        public void ACutThroughItsTrackLeavesBothHalvesTheFirms()
        {
            Entity factory = Factory(), segment = Track();
            Drawn(Pad(kind: Dock));   // seven positions: a container pad this long has one, which cannot be cut in two
            // Two other tracks stand for the pieces, as in FreightTrackEditTests.
            Entity left = Track(300f, 0f, 375f), right = Track(300f, 400f, 625f);
            FreightEditor.CarryOverSplit(Em, FreightEditor.TakeFrom(Em, segment), 375f, 600f, left, 375f, right, 225f);
            Entity siding = Only<FreightTerminal>();
            List<Entity> halves = FreightQueries.Of<LoadingPlace>(Em, siding);
            Assert.That(halves.Count, Is.EqualTo(2));
            foreach (Entity e in halves) Assert.That(Em.GetComponentData<LoadingPlace>(e).Flags & PlaceFlags.FirmOwned, Is.EqualTo(PlaceFlags.FirmOwned));
            Assert.That(Em.GetComponentData<FreightTerminal>(siding).FirmBuilding, Is.EqualTo(IdOf(factory)));
        }

        [Test]
        public void TheWholeLotIsAskedForInAMunicipalitysArea()
        {
            Entity factory = Factory();
            Track();
            Rect2 lot = Em.GetComponentData<Building>(factory).Plot;
            void All(ISimCommand command)
            {
                var asked = new List<float2>(LandPlaces.Of(command, Em));
                foreach (float2 corner in FreightQueries.PlacesOf(lot)) Assert.That(asked.Exists(p => math.distance(p, corner) < 0.1f), Is.True, corner.ToString());
            }

            All(Pad());
            Drawn(Pad());
            All(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, Only<LoadingPlace>()), 300f, 460f, 20f));
            RemoveLoadingPlaceCommand remove = Do(new RemoveLoadingPlaceCommand(FreightQueries.Middle(Em, Only<LoadingPlace>())));
            var back = new List<float2>(remove.Remake.PlacesIn(Em));
            foreach (float2 corner in FreightQueries.PlacesOf(lot)) Assert.That(back.Exists(p => math.distance(p, corner) < 0.1f), Is.True, "put back: " + corner);
        }

        [Test]
        public void ASidingAndItsBuildingAreSavedAndItsFirmIsFoundAgain()
        {
            Entity factory = Factory();
            Track();
            MoveIn(factory, m_Works);
            Drawn(Pad());
            long building = IdOf(factory);
            SaveSection[] sections = { new RoadSaveSection(), new JunctionSaveSection(), new FreightTerminalSaveSection(), new BuildingSaveSection() };
            var warnings = new List<string>();
            m_Watch.Follow(Em);
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, warnings);
            WorldSaver.Restore(Em, saved, sections, warnings);
            Assert.That(warnings, Is.Empty);
            m_Watch.Follow(Em);
            Assert.That(Raised(), Is.False);
            TerminalModel m = Model(Only<FreightTerminal>());
            Assert.That(m.Firm, Is.EqualTo(building));
            Assert.That(m.FirmGone, Is.False);
            MoveOut(FreightQueries.BuildingById(Em, building));
            Assert.That(Raised(), Is.True, "it follows the loaded building, not the one before");
        }

        [Test]
        public void TheToolOutlinesTheLotAndSaysWhoseItIsBeforeTheClick()
        {
            Entity factory = Factory();
            Track();
            var draft = new FreightToolDraft();
            draft.SetMode(FreightToolMode.Place);
            draft.Kind = LoadingPlaceKind.ContainerPad;
            draft.Look(Em, new float3(375f, 0f, 12f));
            Assert.That(draft.Offer.Allowed, Is.True, draft.Offer.Reason);
            Assert.That(draft.FirmBuilding, Is.EqualTo(IdOf(factory)));
            Assert.That(draft.Shapes.FindAll(s => s.Colours.Count > 0 && s.Colours[0] == FreightToolDraft.Held).Count, Is.EqualTo(4), "the four sides of the lot");
            Assert.That(draft.Offer.UpkeepCentsPerYear, Is.GreaterThan(0), "nobody is there yet: the city pays");
            MoveIn(factory, m_Works);
            draft.Look(Em, new float3(375f, 0f, 12f));
            Assert.That(draft.Offer.Note, Does.Contain("Machine works"));
            Assert.That(draft.Offer.UpkeepCentsPerYear, Is.Zero, "the firm pays");
            draft.Look(Em, new float3(100f, 0f, 12f));
            Assert.That(draft.FirmBuilding, Is.Zero, "off the lot it is a public place");
        }
    }
}
