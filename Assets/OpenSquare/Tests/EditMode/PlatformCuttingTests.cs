using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Undoing a platform drawn in a cutting (#1536): the slope it cut back is put back and the whole price refunded, so
    /// drawing it again costs and digs the same; undoing a reshape puts back only what that dug, with what carried it
    /// before; and a game saved within the minute undoes the same. The ground itself is <see cref="GroundRecordTests"/> (.NET).
    /// </summary>
    public class PlatformCuttingTests
    {
        /// <summary>8 m wide: the track's own bed is graded 7.35 m to its side, so a 4 m platform (its back at 7.7 m) needs no cutting.</summary>
        const float From = 300f, To = 420f, Width = 8f;
        const sbyte Uphill = -1;
        static readonly float3 OnTrack = new float3(360f, 20f, 0f);

        /// <summary>Ground at 20 m that climbs one in two north of the line along the x axis.</summary>
        sealed class Slope : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 0.5f * math.clamp(p.y, 0f, 60f);
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>Ground at 20 m with a flat-topped ridge 5 m high between two tracks at z 0 and z <see cref="FarZ"/>, its feet 4 m from their centre lines (#1609).</summary>
        sealed class Ridge : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 5f * math.saturate((FarZ * 0.5f - 4f - math.abs(p.y - FarZ * 0.5f)) / 6f);
                }
            }

            public void Dispose()
            {
            }
        }

        const float FarZ = 30f;

        World m_World;
        bool m_Editor;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("platform cuttings");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Slope()), "Slope");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = GameSession.IsScenarioEditor;
            GameSession.IsScenarioEditor = false;
        }

        [TearDown]
        public void TearDown()
        {
            GameSession.IsScenarioEditor = m_Editor;
            PlatformRules.Current = null;
            EconomySession.Reset();
            MapSession.Close();
            m_World.Dispose();
        }

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>().CalendarMs;
            }
        }

        static MunicipalBudget Budget()
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            budget.Receive("grants:test", 1_000_000_000_00);
            return budget;
        }

        void Track()
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 20f, 0f), new float3(700f, 20f, 0f)), section, TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.EqualTo(1), "the track was laid");
        }

        DrawPlatformCommand Draw()
        {
            var draw = new DrawPlatformCommand(OnTrack, From, To, Uphill, Width);
            draw.Apply(Em, 1);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Assert.That(PlatformSites.CarrierOf(Em, draw.Platform), Is.EqualTo(PlatformCarrier.Cutting), "the slope behind it is cut back");
            return draw;
        }

        UndoBuildCommand Undo(ISimCommand command)
        {
            var undo = (UndoBuildCommand)BuildUndo.EntryOf(command, Now, 1, 0.0).Inverse;
            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            return undo;
        }

        /// <summary>The ground every metre across the slope at some places along the platform.</summary>
        static float[] Ground()
        {
            var heights = new List<float>();
            for (float x = From - 20f; x <= To + 40f; x += 7f)
            for (float z = 0f; z <= 40f; z += 1f) heights.Add(MapSession.Current.HeightAt(new float2(x, z)));
            return heights.ToArray();
        }

        static void AssertSame(float[] now, float[] then, string why)
        {
            for (int i = 0; i < then.Length; i++) Assert.That(now[i], Is.EqualTo(then[i]).Within(1e-3f), why);
        }

        static bool Differs(float[] a, float[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (math.abs(a[i] - b[i]) > 0.2f) return true;
            }

            return false;
        }

        [Test]
        public void UndoingTheDrawingPutsTheGroundBackAndRefundsItAll()
        {
            Track();
            MunicipalBudget budget = Budget();
            float[] before = Ground();
            long money = budget.BalanceCents;

            DrawPlatformCommand draw = Draw();
            float[] cut = Ground();
            Assert.That(Differs(cut, before), Is.True, "it dug");
            PlatformStructure dug = Em.GetComponentData<PlatformStructure>(draw.Platform);

            Undo(draw);
            AssertSame(Ground(), before, "the slope is back");
            Assert.That(budget.BalanceCents, Is.EqualTo(money), "the whole price is back");

            DrawPlatformCommand again = Draw();
            Assert.That(again.CostCents, Is.EqualTo(draw.CostCents), "the same price again");
            Assert.That(Em.GetComponentData<PlatformStructure>(again.Platform).VolumeM3, Is.EqualTo(dug.VolumeM3).Within(0.5f), "the same digging");
            AssertSame(Ground(), cut, "and the same cutting");
        }

        [Test]
        public void UndoingAReshapePutsBackOnlyWhatItDug()
        {
            Track();
            MunicipalBudget budget = Budget();
            float[] before = Ground();
            long money = budget.BalanceCents;
            DrawPlatformCommand draw = Draw();
            float[] cut = Ground();
            long drawn = budget.BalanceCents;
            PlatformStructure structure = Em.GetComponentData<PlatformStructure>(draw.Platform);

            var longer = new ResizePlatformCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), From, To + 25f, Width);
            longer.Apply(Em, 1);
            Assert.That(longer.Platform, Is.EqualTo(draw.Platform), longer.Reason);
            Assert.That(Differs(Ground(), cut), Is.True, "the longer platform dug more");

            Undo(longer);
            AssertSame(Ground(), cut, "as the drawing left it");
            Assert.That(budget.BalanceCents, Is.EqualTo(drawn));
            Assert.That(Em.GetComponentData<PlatformStructure>(draw.Platform).CostCents, Is.EqualTo(structure.CostCents), "carried as before");
            Assert.That(Em.GetComponentData<PlatformStructure>(draw.Platform).VolumeM3, Is.EqualTo(structure.VolumeM3));

            Undo(draw);
            AssertSame(Ground(), before, "and the drawing's own part after it");
            Assert.That(budget.BalanceCents, Is.EqualTo(money));
        }

        [Test]
        public void AGameSavedWithinTheMinuteUndoesTheSame()
        {
            Track();
            MunicipalBudget budget = Budget();
            float[] before = Ground();
            long money = budget.BalanceCents;
            DrawPlatformCommand draw = Draw();
            var undo = (UndoBuildCommand)BuildUndo.EntryOf(draw, Now, 1, 0.0).Inverse;

            SaveSection[] sections =
            {
                new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
            };
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, sections, warnings), sections, warnings);
            Assert.That(warnings, Is.Empty);

            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(StationQueries.Any(Em), Is.False);
            AssertSame(Ground(), before, "the slope is back");
            Assert.That(budget.BalanceCents, Is.EqualTo(money));
        }

        /// <summary>Two single tracks with the ridge between them, and an island drawn across it (#1609).</summary>
        DrawIslandCommand DrawIsland()
        {
            var draw = new DrawIslandCommand(OnTrack, OnTrack + new float3(0f, 0f, FarZ), From, To, Uphill, Width);
            draw.Apply(Em, 1);
            Assert.That(draw.Platform, Is.Not.EqualTo(Entity.Null), draw.Reason);
            Assert.That(PlatformSites.CarrierOf(Em, draw.Platform), Is.EqualTo(PlatformCarrier.Cutting), "the ridge is cut back");
            Assert.That(PlatformSites.CarrierOf(Em, IslandFaces.Other(Em, draw.Platform)), Is.EqualTo(PlatformCarrier.Cutting), "from both sides");
            return draw;
        }

        void RidgeAndTracks()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Ridge()), "Ridge");
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current));
            section.SpeedLimit = 80f / 3.6f;
            foreach (float z in new[] { 0f, FarZ })
            {
                int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 20f, z), new float3(700f, 20f, z)), section, TerraformContext.ScenarioEditor, out _);
                Assert.That(built, Is.EqualTo(1), "the track was laid");
            }
        }

        static float RidgeAt(float x) => GroundAt(x, FarZ * 0.5f);

        static float GroundAt(float x, float z) => MapSession.Current.HeightAt(new float2(x, z));

        /// <summary>The height of the track laid at <paramref name="z"/> (level along its length).</summary>
        float RailsAt(float z) => Em.GetComponentData<RoadSegment>(PlatformBuilds.FindTrack(Em, OnTrack + new float3(0f, 0f, z), RoadSpec.SnapRadius)).Curve.A.y;

        [Test]
        public void AnIslandInACuttingIsDugAndUndoingItPutsTheGroundBack()
        {
            RidgeAndTracks();
            MunicipalBudget budget = Budget();
            float[] before = Ground();
            long money = budget.BalanceCents;
            Assert.That(RidgeAt(360f), Is.GreaterThan(23f), "the ridge stands between the tracks");

            DrawIslandCommand draw = DrawIsland();
            float[] cut = Ground();
            // #1609: only paid for before. Each side to its own track: the far one follows the ground and lies 0.4 m higher.
            float nearRails = RailsAt(0f), farRails = RailsAt(FarZ);
            Assert.That(GroundAt(360f, 10f), Is.EqualTo(nearRails).Within(0.1f), "dug to the near rails");
            Assert.That(GroundAt(360f, FarZ - 10f), Is.EqualTo(farRails).Within(0.1f), "dug to the far rails");
            Assert.That(RidgeAt(360f), Is.InRange(math.min(nearRails, farRails) - 0.1f, math.max(nearRails, farRails) + 0.1f), "nothing left standing between them");
            Assert.That(draw.SpreadCents, Is.Zero, "the tracks stay");

            Undo(draw);
            Assert.That(StationQueries.Any(Em), Is.False, "the island went whole");
            AssertSame(Ground(), before, "the ridge is back");
            Assert.That(budget.BalanceCents, Is.EqualTo(money), "the whole price is back");

            DrawIslandCommand again = DrawIsland();
            Assert.That(again.CostCents, Is.EqualTo(draw.CostCents), "the same price again");
            AssertSame(Ground(), cut, "and the same cutting");
        }

        [Test]
        public void ALongerIslandInACuttingPaysForAndDigsOnlyWhatIsLeft()
        {
            RidgeAndTracks();
            Budget();
            float[] before = Ground();
            DrawIslandCommand draw = DrawIsland();
            Assert.That(RidgeAt(To + 20f), Is.GreaterThan(23f), "beyond its end the ridge stands");

            float3 middle = PlatformBuilds.DeckMiddle(Em, draw.Platform);
            float width = Em.GetComponentData<Platform>(draw.Platform).Width * 2f;
            var longer = new ResizeIslandCommand(middle, From, To + 30f, width);
            longer.Apply(Em, 1);
            Assert.That(longer.Platform, Is.Not.EqualTo(Entity.Null), longer.Reason);
            Assert.That(RidgeAt(To + 20f), Is.EqualTo(20f).Within(0.1f), "dug for the longer island");
            Assert.That(longer.CostCents, Is.GreaterThan(0).And.LessThan(draw.CostCents), "what was dug before counts");

            Undo(draw);
            AssertSame(Ground(), before, "the ridge is back, the resize's part too");
        }

        /// <summary>The ground taken since <paramref name="before"/> round the island, m³: every 2 m, as the detail is dug.</summary>
        static float Dug(float[] before)
        {
            float[] now = AroundIsland();
            float volume = 0f;
            for (int i = 0; i < now.Length; i++) volume += (before[i] - now[i]) * 4f;
            return volume;
        }

        static float[] AroundIsland()
        {
            var heights = new List<float>();
            for (float x = From - 60f; x <= To + 100f; x += 2f)
            for (float z = -20f; z <= FarZ + 20f; z += 2f) heights.Add(GroundAt(x, z));
            return heights.ToArray();
        }

        float VolumeOf(Entity face) =>
            Em.GetComponentData<PlatformStructure>(face).VolumeM3 + Em.GetComponentData<PlatformStructure>(IslandFaces.Other(Em, face)).VolumeM3;

        /// <summary>#1709: the slope both faces' cuttings would take is counted once: what the preview says and the city pays for is what is dug, drawn and made longer.</summary>
        [Test]
        public void TheSlopeAnIslandsTwoFacesShareIsCountedOnce()
        {
            RidgeAndTracks();
            Budget();
            float[] before = AroundIsland();
            Entity near = PlatformBuilds.FindTrack(Em, OnTrack, RoadSpec.SnapRadius), far = PlatformBuilds.FindTrack(Em, OnTrack + new float3(0f, 0f, FarZ), RoadSpec.SnapRadius);
            IslandPlan plan = IslandBuilds.Check(Em, near, far, From, To, Uphill, Width, new PlatformOptions { Island = true });
            (PlatformOffer nearOffer, PlatformOffer farOffer) = PlatformSites.OfferIsland(Em, near, far, plan);
            Assert.That(farOffer.VolumeM3, Is.LessThan(nearOffer.VolumeM3 * 0.8f), "the near face, dug first, takes the slope between them");

            DrawIslandCommand draw = DrawIsland();
            float dug = Dug(before);
            Assert.That(dug, Is.GreaterThan(1_000f));
            Assert.That(nearOffer.VolumeM3 + farOffer.VolumeM3, Is.EqualTo(dug).Within(dug * 0.05f), "the preview's volume is the ground dug");
            Assert.That(VolumeOf(draw.Platform), Is.EqualTo(dug).Within(dug * 0.05f), "and so is what the faces keep");
            Assert.That(draw.CostCents, Is.EqualTo(PlatformBuilds.PriceCents(plan.Near, nearOffer) + PlatformBuilds.PriceCents(plan.Far, farOffer)), "the preview's price is paid");

            var longer = new ResizeIslandCommand(PlatformBuilds.DeckMiddle(Em, draw.Platform), From, To + 30f, Em.GetComponentData<Platform>(draw.Platform).Width * 2f);
            longer.Apply(Em, 1);
            Assert.That(longer.Platform, Is.Not.EqualTo(Entity.Null), longer.Reason);
            float all = Dug(before);
            Assert.That(all, Is.GreaterThan(dug * 1.1f));
            Assert.That(VolumeOf(longer.Platform), Is.EqualTo(all).Within(all * 0.05f), "made longer, the slope is still counted once");
        }

        /// <summary>Cuttings no deeper than 3 m, so the 5 m ridge between the tracks is past the limit.</summary>
        static void ShallowCuttingsOnly()
        {
            PlatformRules rules = PlatformRules.Default();
            rules.Structures.MaxCut = 3f;
            PlatformRules.Current = rules;
        }

        /// <summary>#1609: refused where a platform is, before the ground, the tracks or the money are touched: between tracks as they lie, and where they would be moved apart for it (28 m).</summary>
        [Test]
        public void AnIslandInTooDeepACuttingIsRefusedAndNothingChanges([Values(8f, 28f)] float width)
        {
            RidgeAndTracks();
            MunicipalBudget budget = Budget();
            Entity near = PlatformBuilds.FindTrack(Em, OnTrack, RoadSpec.SnapRadius), far = PlatformBuilds.FindTrack(Em, OnTrack + new float3(0f, 0f, FarZ), RoadSpec.SnapRadius);
            IslandPlan plan = IslandBuilds.Check(Em, near, far, From, To, Uphill, width, new PlatformOptions { Island = true });
            Assert.That(plan.Refusal, Is.Null, "only the cutting is in its way");
            Assert.That(plan.Spreads, Is.EqualTo(width > 20f));

            ShallowCuttingsOnly();
            float[] before = Ground();
            long money = budget.BalanceCents;
            var draw = new DrawIslandCommand(OnTrack, OnTrack + new float3(0f, 0f, FarZ), From, To, Uphill, width);
            draw.Apply(Em, 1);
            Assert.That(draw.Platform, Is.EqualTo(Entity.Null));
            Assert.That(draw.Reason, Is.EqualTo(PlatformOffers.CuttingTooDeep), "the sentence a platform gets");
            Assert.That(StationQueries.Any(Em), Is.False, "no island");
            AssertSame(Ground(), before, "nothing dug");
            Assert.That(budget.BalanceCents, Is.EqualTo(money), "nothing paid");
            Assert.That(Em.Exists(near) && Em.Exists(far), Is.True, "no track moved");
            Assert.That(PlatformBuilds.FindTrack(Em, OnTrack, 0.1f), Is.EqualTo(near));
        }

        /// <summary>#1609: an island is resized as a platform is: refused where that needs too deep a cutting, allowed within the ground already dug.</summary>
        [Test]
        public void AnIslandIsNotResizedIntoTooDeepACutting()
        {
            RidgeAndTracks();
            MunicipalBudget budget = Budget();
            DrawIslandCommand draw = DrawIsland();
            ShallowCuttingsOnly();
            float[] cut = Ground();
            long money = budget.BalanceCents;
            float3 middle = PlatformBuilds.DeckMiddle(Em, draw.Platform);
            float width = Em.GetComponentData<Platform>(draw.Platform).Width * 2f;

            var longer = new ResizeIslandCommand(middle, From, To + 30f, width);
            longer.Apply(Em, 1);
            Assert.That(longer.Platform, Is.EqualTo(Entity.Null));
            Assert.That(longer.Reason, Is.EqualTo(PlatformOffers.CuttingTooDeep));
            Assert.That(Em.GetComponentData<Platform>(draw.Platform).To, Is.EqualTo(To).Within(0.1f), "it stays as it was");
            AssertSame(Ground(), cut, "nothing dug");
            Assert.That(budget.BalanceCents, Is.EqualTo(money), "nothing paid");

            var shorter = new ResizeIslandCommand(middle, From + 20f, To - 20f, width);
            shorter.Apply(Em, 1);
            Assert.That(shorter.Platform, Is.Not.EqualTo(Entity.Null), shorter.Reason);
        }

        /// <summary>Two platforms end to end on one side: the first one's cutting slopes up over the ground the second digs to the rails.</summary>
        (DrawPlatformCommand first, DrawPlatformCommand second) DrawTwo()
        {
            var first = new DrawPlatformCommand(OnTrack, From, 360f, Uphill, Width);
            first.Apply(Em, 1);
            Assert.That(first.Platform, Is.Not.EqualTo(Entity.Null), first.Reason);
            var second = new DrawPlatformCommand(OnTrack, 361f, To, Uphill, Width);
            second.Apply(Em, 1);
            Assert.That(second.Platform, Is.Not.EqualTo(Entity.Null), second.Reason);
            Assert.That(PlatformSites.CarrierOf(Em, second.Platform), Is.EqualTo(PlatformCarrier.Cutting));
            int one = Em.GetBuffer<PlatformCutSample>(first.Platform, true)[0].Step, two = Em.GetBuffer<PlatformCutSample>(second.Platform, true)[0].Step;
            Assert.That(two, Is.GreaterThan(one), "numbered in the order they were dug, the clock standing still");
            return (first, second);
        }

        [Test]
        public void TwoOverlappingCuttingsUndoneInEitherOrderGiveTheSlopeBack([Values] bool oldestFirst)
        {
            Track();
            Budget();
            float[] before = Ground();
            (DrawPlatformCommand first, DrawPlatformCommand second) = DrawTwo();
            Undo(oldestFirst ? first : second);
            Assert.That(Differs(Ground(), before), Is.True, "the other one's cutting stands");
            Undo(oldestFirst ? second : first);
            Assert.That(StationQueries.Any(Em), Is.False);
            AssertSame(Ground(), before, "the slope is back");   // #1645
        }

        [Test]
        public void AReshapeOlderThanAnotherPlatformsCuttingGoesBackUnderIt()
        {
            Track();
            Budget();
            float[] before = Ground();
            var first = new DrawPlatformCommand(OnTrack, From, 340f, Uphill, Width);
            first.Apply(Em, 1);
            Assert.That(first.Platform, Is.Not.EqualTo(Entity.Null), first.Reason);
            var longer = new ResizePlatformCommand(PlatformBuilds.DeckMiddle(Em, first.Platform), From, 360f, Width);
            longer.Apply(Em, 1);
            Assert.That(longer.Platform, Is.EqualTo(first.Platform), longer.Reason);
            var second = new DrawPlatformCommand(OnTrack, 361f, To, Uphill, Width);
            second.Apply(Em, 1);
            Assert.That(second.Platform, Is.Not.EqualTo(Entity.Null), second.Reason);
            Undo(longer);
            Undo(second);
            Undo(first);
            AssertSame(Ground(), before, "the slope is back");
        }

        [Test]
        public void ASaveBetweenTheTwoUndosKeepsWhatWasHandedOn()
        {
            Track();
            Budget();
            float[] before = Ground();
            (DrawPlatformCommand first, DrawPlatformCommand second) = DrawTwo();
            var undo = (UndoBuildCommand)BuildUndo.EntryOf(second, Now, 1, 0.0).Inverse;
            Undo(first);

            SaveSection[] sections =
            {
                new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
            };
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, sections, warnings), sections, warnings);
            Assert.That(warnings, Is.Empty);

            undo.Apply(Em, 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            AssertSame(Ground(), before, "the slope is back");
        }
    }
}
