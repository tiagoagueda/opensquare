using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>Woods built on, day after day (issue #1823): undo, permits, a machine that joins, and how much is worked out again.</summary>
    public class BuiltOverWoodsDaysTests
    {
        const byte Residential = 1, Natural = 6;
        const int Player = 0;
        const ulong UndoTicks = 100;

        static ForestStands Woods(float size = 512f)
        {
            var s = new ForestStands(0f, 0f, size, size);
            s.Sync((x, z) => Natural, null, null);
            s.Reconcile(new GroundClearing());
            return s;
        }

        static GroundClearing Rects(params (float x0, float z0, float x1, float z1)[] rects)
        {
            var g = new GroundClearing();
            foreach ((float x0, float z0, float x1, float z1) in rects) g.AddRect((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, (x1 - x0) * 0.5f, (z1 - z0) * 0.5f, 1f, 0f);
            return g;
        }

        static byte[] Bytes(ForestStands s)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) s.Write(w);
            return ms.ToArray();
        }

        /// <summary>As saved, but for the count of commands (the last field), which an undo does not turn back.</summary>
        static byte[] Trees(ForestStands s)
        {
            byte[] all = Bytes(s);
            Array.Resize(ref all, all.Length - sizeof(long));
            return all;
        }

        /// <summary>Where the tonnes felled are in the save: after the format, the extent, the day and whether it is seeded.</summary>
        const int TonnesAt = 1 + 4 * 4 + 8 + 1;

        static ForestStands Read(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            return ForestStands.Read(r);
        }

        /// <summary>A command that builds on some ground: fells its wood, pays 1,000 for it and sells the timber for 400.</summary>
        static double Build(ForestStands s, GroundClearing on, ulong tick, int issuer = Player, byte payer = 1)
        {
            s.OpenJournal(issuer, tick, payer);
            double tonnes = s.FellBuilt(s.Survey(on));
            if (tonnes > 0) s.NoteMoney(1_000, 400, 0);
            s.CloseJournal();
            return tonnes;
        }

        static ForestStands.FellingMoney Undo(ForestStands s, long felling, GroundClearing before, GroundClearing after) =>
            s.EndTakingBack(s.BeginTakingBack(Player, felling, _ => before), after);

        [Test]
        public void NoRoundaboutFellsAHectare()
        {
            // So the roundabout tool asks for no permit of its own: the largest is about 0.4 ha, its island counted.
            foreach (RoundaboutSize size in RoundaboutDesign.Sizes)
            {
                float r = RoundaboutDesign.Spec(size).OuterRadius;
                Assert.That(Math.PI * r * r / 10_000.0, Is.LessThan(0.5 * WoodlandFelling.PermitHectares), size.ToString());
            }
        }

        // ---------- undo ----------

        [Test]
        public void BuildingAndUndoingLeavesEverythingAsItWas()
        {
            ForestStands s = Woods();
            GroundClearing road = Rects((0f, 100f, 512f, 117f)), none = new GroundClearing();
            foreach ((float x, float z) in s.Survey(road).NeedPermit) s.Permit(x, z);
            byte[] before = Trees(s);
            Assert.That(Build(s, road, 5), Is.GreaterThan(0));
            long felling = s.LastFelling;
            Assert.That(s.PermitCount, Is.EqualTo(0), "used by the road");
            Assert.That(s.JournalNetCents(Player, felling), Is.EqualTo(600), "what the undo button promises");
            s.Reconcile(road); // a day may end in between
            s = Read(Bytes(s)); // and a save
            ForestStands.FellingMoney money = Undo(s, felling, road, none);
            Assert.That(money.FeeCents, Is.EqualTo(1_000));
            Assert.That(money.TimberCents, Is.EqualTo(400));
            Assert.That(Trees(s), Is.EqualTo(before), "the same trees, permits and tonnes");
            Assert.That(Undo(s, felling, road, none).NetCents, Is.EqualTo(0), "only once");
        }

        [Test]
        public void HalfUndoneGivesBackItsShareAndTheRestTheLastCent()
        {
            ForestStands s = Woods();
            GroundClearing both = Rects((0f, 0f, 64f, 16f), (128f, 0f, 192f, 16f)), one = Rects((0f, 0f, 64f, 16f));
            byte[] before = Trees(s);
            Build(s, both, 5);
            ForestStands.FellingMoney first = Undo(s, s.LastFelling, both, one), second = Undo(s, s.LastFelling, one, new GroundClearing());
            Assert.That(first.FeeCents, Is.EqualTo(500));
            Assert.That(first.FeeCents + second.FeeCents, Is.EqualTo(1_000));
            Assert.That(first.TimberCents + second.TimberCents, Is.EqualTo(400));
            Assert.That(Trees(s), Is.EqualTo(before));
        }

        [Test]
        public void AnotherPlayersUndoTouchesNothing()
        {
            ForestStands s = Woods();
            GroundClearing road = Rects((0f, 100f, 512f, 117f));
            Build(s, road, 5, issuer: 1);
            byte[] built = Bytes(s);
            Assert.That(Undo(s, s.LastFelling, road, new GroundClearing()).NetCents, Is.EqualTo(0));
            Assert.That(Bytes(s), Is.EqualTo(built));
        }

        [Test]
        public void TakenAwayLaterItGrowsBackYoungAndSellsNoTimberTwice()
        {
            ForestStands s = Woods();
            s.TryGet(0, 1, out Stand whole);
            GroundClearing road = Rects((0f, 64f, 512f, 128f)), none = new GroundClearing();
            double sold = Build(s, road, 5);
            s.Reconcile(road);
            s.Reconcile(none); // bulldozed within the minute: whether it is undone is not known yet
            Assert.That(s.TryGet(0, 1, out _), Is.False, "its ground stays felled while an undo may still come");
            s.ExpireJournal(5 + UndoTicks, UndoTicks);
            Assert.That(s.JournalExpired, Is.False);
            s.ExpireJournal(6 + UndoTicks, UndoTicks);
            Assert.That(s.JournalExpired, Is.True, "the next daily pass is due");
            s = Read(Bytes(s));
            Assert.That(s.JournalExpired, Is.True, "on a machine that joins too");
            s.Reconcile(none);
            Assert.That(s.TryGet(0, 1, out Stand young), Is.True);
            Assert.That(young.CubicMetres, Is.LessThan(whole.CubicMetres * 0.01));
            Assert.That(Build(s, road, 500), Is.LessThan(sold * 0.01), "built again there is nothing more to sell");
        }

        [Test]
        public void TheDailyBillIsMadeOnceAndGoesWithTheUndo()
        {
            ForestStands s = Woods();
            GroundClearing thing = Rects((0f, 0f, 64f, 64f));
            byte[] before = Trees(s);
            Build(s, new GroundClearing(), 5); // the command that placed it felled nothing itself
            long placed = s.LastFelling;
            s.OpenJournal(ForestStands.DailyBill, 7);
            ForestStands.Felling left = s.Reconcile(thing);
            Assert.That(left.Any, Is.True, "nobody felled for it");
            s.FellBuilt(left);
            s.NoteMoney(1_000, 400, 0);
            s.CloseJournal();
            Assert.That(s.Reconcile(thing).IsEmpty, Is.True, "once");
            Assert.That(Undo(s, placed, thing, new GroundClearing()).NetCents, Is.EqualTo(600), "the undo of what was built before the bill");
            Assert.That(Trees(s), Is.EqualTo(before));
        }

        [Test]
        public void CommandsOfOneTickAreUndoneEachAlone()
        {
            // Orders given while the game is paused all apply in its next tick: a dam, then a road over its valley.
            ForestStands s = Woods();
            GroundClearing valley = Rects((0f, 0f, 300f, 300f)), road = Rects((0f, 400f, 512f, 417f)), none = new GroundClearing();
            s.OpenJournal(Player, 100);
            ForestStands.Felling wood = s.Survey(valley);
            s.FellBuilt(wood);
            s.NoteMoney(50_000, 9_000, 0);
            s.Hold(7, wood);
            s.CloseJournal();
            long dam = s.LastFelling;
            byte[] ordered = Trees(s);
            Build(s, road, 100);
            Assert.That(s.JournalNetCents(Player, s.LastFelling), Is.EqualTo(600), "the button shows the road's own amount");
            Assert.That(s.JournalNetCents(Player, dam), Is.EqualTo(41_000));
            s = Read(Bytes(s));
            Assert.That(Undo(s, s.LastFelling, road, none).NetCents, Is.EqualTo(600));
            Assert.That(Trees(s), Is.EqualTo(ordered), "the dam's valley stays felled");
            Assert.That(Undo(s, 0, valley, none).NetCents, Is.EqualTo(0), "an undo that names no command takes nothing back");
        }

        [Test]
        public void WorksOverOneAnotherComeBackInAnyOrder()
        {
            foreach (bool newestFirst in new[] { true, false })
            {
                ForestStands s = Woods();
                byte[] before = Trees(s);
                GroundClearing a = Rects((0f, 0f, 100f, 100f)), b = Rects((50f, 50f, 150f, 150f)), both = Rects((0f, 0f, 100f, 100f), (50f, 50f, 150f, 150f)), none = new GroundClearing();
                Build(s, a, 5);
                long first = s.LastFelling;
                Build(s, b, 6, payer: 2);
                long second = s.LastFelling;
                long net = Undo(s, newestFirst ? second : first, both, newestFirst ? a : b).NetCents;
                s = Read(Bytes(s));
                net += Undo(s, newestFirst ? first : second, newestFirst ? a : b, none).NetCents;
                Assert.That(net, Is.EqualTo(1_200), "every cent");
                Assert.That(s.FelledTonnes, Is.EqualTo(0).Within(1e-9));
                byte[] after = Trees(s);
                Array.Clear(before, TonnesAt, sizeof(double));
                Array.Clear(after, TonnesAt, sizeof(double)); // the sum may keep a rounding
                Assert.That(after, Is.EqualTo(before), newestFirst ? "newest first" : "oldest first");
            }
        }

        [Test]
        public void TheMoneyGoesBackToWhoPaid()
        {
            // The bill of the day is the main municipality's, whoever undoes the work it was for.
            ForestStands s = Woods();
            GroundClearing thing = Rects((0f, 0f, 64f, 64f)), road = Rects((0f, 0f, 64f, 64f), (128f, 0f, 192f, 16f)), none = new GroundClearing();
            Build(s, Rects((128f, 0f, 192f, 16f)), 5, payer: 3);
            long felling = s.LastFelling;
            s.OpenJournal(ForestStands.DailyBill, 7, 1);
            s.FellBuilt(s.Reconcile(road));
            s.NoteMoney(900, 100, 0);
            s.CloseJournal();
            s = Read(Bytes(s));
            ForestStands.TakingBack taking = s.BeginTakingBack(Player, felling, _ => road);
            Assert.That(s.EndTakingBack(taking, none).NetCents, Is.EqualTo(1_400));
            Assert.That(taking.ByPayer.Count, Is.EqualTo(2));
            Assert.That(taking.ByPayer[3].NetCents, Is.EqualTo(600));
            Assert.That(taking.ByPayer[1].NetCents, Is.EqualTo(800));
        }

        // ---------- permits and joining ----------

        [Test]
        public void TheDailyBillUsesNoPermit()
        {
            ForestStands s = Woods();
            Assert.That(s.Permit(10f, 10f), Is.True);
            s.OpenJournal(ForestStands.DailyBill, 7);
            Assert.That(s.FellBuilt(s.Reconcile(Rects((0f, 0f, 20f, 8f)))), Is.GreaterThan(0), "an edge of the stand");
            s.CloseJournal();
            Assert.That(s.PermitCount, Is.EqualTo(1), "the work it was given for is still to come");
        }

        /// <summary>The canopy in the middle of every part of the stands.</summary>
        static List<float> Canopy(ForestStands s)
        {
            var all = new List<float>();
            for (float z = 4f; z < 512f; z += 8f)
            for (float x = 4f; x < 512f; x += 8f)
                all.Add(s.CanopyAt(x, z));
            return all;
        }

        [Test]
        public void AFirmsFellingShowsAtOnceAndIsNoReasonToLookAtWhatIsBuilt()
        {
            ForestStands s = Woods();
            uint seen = s.Revision, grown = s.GrownRevision;
            Assert.That(s.Fell(256f, 256f, 400f, 300), Is.GreaterThan(0));
            Assert.That(s.Revision, Is.Not.EqualTo(seen), "or a machine that joins has other trees than the host");
            Assert.That(s.ChangedSince(seen, new List<LayerArea>()), Is.True, "only where it felled");
            Assert.That(s.GrownRevision, Is.EqualTo(grown));
            seen = s.Revision;
            Assert.That(s.Fell(256f, 256f, 400f, 0), Is.EqualTo(0));
            Assert.That(s.Revision, Is.EqualTo(seen));
            s.Grow(1);
            Assert.That(s.GrownRevision, Is.Not.EqualTo(grown));
        }

        [Test]
        public void AFireTakesTheTreesOnceAnHourOnEveryMachine()
        {
            ForestStands host = Woods();
            host.BurnLater(100f, 100f, 1.0);
            Assert.That(host.TakeBurnt(5, now: false), Is.True, "the first at once");
            uint seen = host.Revision;
            List<float> shown = Canopy(host);
            host.BurnLater(300f, 300f, 0.5);
            Assert.That(host.TakeBurnt(5, now: false), Is.False);
            Assert.That(host.Revision, Is.EqualTo(seen));
            ForestStands joined = Read(Bytes(host));
            Assert.That(Canopy(joined), Is.EqualTo(shown), "who joins in that hour sees what the host does");
            Assert.That(joined.TakeBurnt(5, now: false), Is.False);
            Assert.That(host.TakeBurnt(6, now: false), Is.True);
            Assert.That(joined.TakeBurnt(6, now: false), Is.True);
            Assert.That(Canopy(host), Is.Not.EqualTo(shown));
            Assert.That(Bytes(joined), Is.EqualTo(Bytes(host)));
            host.BurnLater(300f, 300f, 0.5);
            Assert.That(host.TakeBurnt(6, now: true), Is.True, "the fire is out");
        }

        [Test]
        public void APermitLastsUntilTheWorkIsBuilt()
        {
            // The review of #1823: widening an old road through a wood was granted, and the permit gone the next morning.
            ForestStands s = Woods(2048f);
            GroundClearing road = Rects((0f, 100f, 2048f, 117f)), wide = Rects((0f, 88f, 2048f, 133f));
            Build(s, road, 1);
            s.ExpireJournal(1_000, UndoTicks);
            s.Reconcile(road);
            foreach ((float x, float z) in s.Survey(wide).NeedPermit) s.Permit(x, z);
            int permits = s.PermitCount;
            Assert.That(permits, Is.GreaterThan(30));
            for (int day = 0; day < 3; day++)
            {
                var more = Rects((0f, 100f, 2048f, 117f), (0f, 600f + 20f * day, 30f, 615f + 20f * day)); // something else is built every day
                s.FellBuilt(s.Reconcile(more));
                Assert.That(s.PermitCount, Is.EqualTo(permits));
                Assert.That(WoodlandFelling.NeedsPermit(s.Survey(wide)), Is.False);
            }

            // In several pieces, one command after the other: the first uses up its own stands' permits only.
            Build(s, Rects((0f, 88f, 1024f, 133f)), 2_000);
            Assert.That(s.PermitCount, Is.EqualTo(permits / 2));
            Assert.That(WoodlandFelling.NeedsPermit(s.Survey(wide)), Is.False);
            Build(s, wide, 2_001);
            Assert.That(s.PermitCount, Is.EqualTo(0));
        }

        [Test]
        public void AMachineThatJoinsStaysTheSameToTheByte()
        {
            // It reconciles on its first day whatever happened; the host only when something changed.
            ForestStands host = Woods(1024f);
            var built = new List<(float, float, float, float)> { (0f, 100f, 1024f, 117f) };
            var random = new Random(3);
            for (int day = 1; day <= 70; day++)
            {
                if (day % 3 == 0)
                {
                    float x = random.Next(0, 900), z = random.Next(0, 900);
                    built.Add((x, z, x + 40f, z + 25f));
                }

                if (day % 11 == 0) built.RemoveAt(built.Count - 1);
                if (day % 5 == 0) host.Permit(random.Next(0, 1024), random.Next(0, 1024));
                if (day % 7 == 0) host.Fell(500f, 500f, 400f, 200);
                GroundClearing ground = Rects(built.ToArray());
                host.FellBuilt(host.Reconcile(ground));
                ForestStands joined = Read(Bytes(host));
                joined.OpenJournal(ForestStands.DailyBill, 1);
                Assert.That(joined.Reconcile(ground).IsEmpty, Is.True, $"day {day}");
                joined.CloseJournal();
                Assert.That(Bytes(joined), Is.EqualTo(Bytes(host)), $"day {day}");
                host.StepDay(day);
            }
        }

        [Test]
        public void ASecondPassOverTheSameWorksRaisesNoRevision()
        {
            ForestStands s = Woods();
            GroundClearing road = Rects((0f, 100f, 512f, 117f));
            s.FellBuilt(s.Reconcile(road));
            uint revision = s.Revision;
            Assert.That(s.Reconcile(road).IsEmpty, Is.True);
            Assert.That(s.Revision, Is.EqualTo(revision));

            // Over ground without a tree nothing looks different, so nothing is worked out again.
            ForestStands bare = Woods();
            bare.ClearFell(32f, 32f);
            bare.CanopyChanged();
            revision = bare.Revision;
            Assert.That(bare.FellBuilt(bare.Survey(Rects((0f, 0f, 64f, 64f)))), Is.EqualTo(0));
            Assert.That(bare.Revision, Is.EqualTo(revision));
        }

        [Test]
        public void AnOrderedReservoirIsFelledOnceAndHeldUntilTheWaterComes()
        {
            ForestStands s = Woods();
            GroundClearing lake = Rects((0f, 0f, 200f, 200f)), road = Rects((0f, 100f, 200f, 117f));
            ForestStands.Felling wood = s.Survey(lake);
            Assert.That(s.FellBuilt(wood), Is.GreaterThan(0));
            s.Hold(4, wood);
            s = Read(Bytes(s));
            Assert.That(s.Held, Is.EquivalentTo(new[] { 4 }));
            s.Reconcile(new GroundClearing());
            Assert.That(s.Survey(road).Any, Is.False, "a road there before the water pays nothing again");
            Assert.That(s.BuiltOverAt(5f, 5f), Is.EqualTo(1f));
            s.Release(4);
            s.Reconcile(new GroundClearing());
            Assert.That(s.BuiltOverAt(5f, 5f), Is.EqualTo(0f), "a dam given up leaves young growth");
        }

        // ---------- the ground ----------

        [Test]
        public void WorksTogetherCountSharedGroundOnce()
        {
            ForestStands s = Woods();
            ForestStands.Felling a = s.Survey(Rects((0f, 100f, 512f, 117f))), b = s.Survey(Rects((100f, 0f, 117f, 512f)));
            ForestStands.Felling both = s.Together(new[] { a, null, b }), drawn = s.Survey(Rects((0f, 100f, 512f, 117f), (100f, 0f, 117f, 512f)));
            Assert.That(both.Hectares, Is.EqualTo(drawn.Hectares).Within(1e-9));
            Assert.That(both.Hectares, Is.LessThan(a.Hectares + b.Hectares));
            Assert.That(both.Tonnes, Is.EqualTo(drawn.Tonnes).Within(1e-6));
        }

        [Test]
        public void AnOutlineClearsWhatIsInsideIt()
        {
            // An L with a slanting side, as a solar farm's site is drawn.
            float[] xs = { 0f, 200f, 200f, 100f, 60f, 0f }, zs = { 0f, 0f, 100f, 100f, 220f, 200f };
            var ground = new GroundClearing();
            ground.AddOutline(xs, zs);
            int inside = 0;
            for (float z = -10f; z < 240f; z += 4f)
            for (float x = -10.3f; x < 220f; x += 3.7f)
            {
                bool want = false;
                float line = (float)Math.Floor(z / GroundClearing.StripMetres) * GroundClearing.StripMetres + 0.5f * GroundClearing.StripMetres;
                for (int i = 0, j = xs.Length - 1; i < xs.Length; j = i++)
                {
                    if (zs[i] > line != zs[j] > line && x < (xs[j] - xs[i]) * (line - zs[i]) / (zs[j] - zs[i]) + xs[i]) want = !want;
                }

                if (want) inside++;
                Assert.That(ground.Covers(x, z), Is.EqualTo(want), $"{x}, {z}");
            }

            Assert.That(inside * 4.0 * 3.7, Is.EqualTo(29_000.0).Within(1_500.0), "about its area");
            var line2 = new GroundClearing();
            line2.AddOutline(new[] { 0f, 10f }, new[] { 0f, 10f });
            Assert.That(line2.Count, Is.EqualTo(0));
        }

        [Test]
        public void MarkingAMapAgreesWithAskingPointByPoint()
        {
            var random = new Random(7);
            var ground = new GroundClearing();
            for (int n = 0; n < 200; n++)
            {
                float turn = (float)(random.NextDouble() * 360);
                GreenCover.SinCosDegrees(turn, out float sin, out float cos);
                ground.AddRect((float)random.NextDouble() * 1100f - 550f, (float)random.NextDouble() * 1100f - 550f, (float)random.NextDouble() * 80f, (float)random.NextDouble() * 20f, sin, cos);
            }

            const int blocks = 16;
            const float origin = -512.5f;
            var parts = new ulong[blocks * blocks];
            var touched = new List<int>();
            ground.Mark(origin, origin, 64f, blocks, blocks, parts, touched);
            int covered = 0;
            for (int k = 0; k < parts.Length; k++)
            {
                Assert.That(touched.Contains(k), Is.EqualTo(parts[k] != 0));
                for (int p = 0; p < 64; p++)
                {
                    float x = origin + k % blocks * 64f + (p % 8 + 0.5f) * 8f, z = origin + k / blocks * 64f + (p / 8 + 0.5f) * 8f;
                    bool marked = (parts[k] >> p & 1ul) != 0;
                    if (marked) covered++;
                    Assert.That(marked, Is.EqualTo(ground.Covers(x, z)), $"{x}, {z}");
                }
            }

            Assert.That(covered, Is.GreaterThan(500));

            // Kept to a box, it is the same inside.
            var near = new GroundClearing { Within = new LayerArea(-100f, -100f, 100f, 100f) };
            near.AddRect(500f, 500f, 10f, 10f, 1f, 0f);
            near.AddRect(105f, 0f, 10f, 10f, 1f, 0f);
            Assert.That(near.Count, Is.EqualTo(1));
            Assert.That(near.Covers(99f, 0f), Is.True);
        }

        // ---------- the cover ----------

        [Test]
        public void TheCoverWorkedOutInPartIsTheWholeOnesToTheBit()
        {
            ForestStands s = Woods(1024f);
            byte Plan(float x, float z) => x < 700f ? Natural : Residential;
            float Left(float x, float z) => s.StandsAt(x, z, out _) ? s.CanopyAt(x, z) : -1f;
            var sources = new List<GreenCover.Source>();
            var random = new Random(5);
            for (int n = 0; n < 300; n++)
            {
                sources.Add(new GreenCover.Source((float)random.NextDouble() * 1024f, (float)random.NextDouble() * 1024f, 4f + n % 30, 6f, n * 7f, 0.7f,
                    n % 3 == 0 ? GreenCover.Shape.Rectangle : GreenCover.Shape.Ellipse));
            }

            foreach (float cell in new[] { 8f, 30f })
            {
                var layers = new NumberLayerSet(0f, 0f, 1024f, 1024f, cell);
                NumberLayer trees = GreenCover.TreeCover(layers), green = GreenCover.GreenSpace(layers);
                GreenCover.Rebuild(trees, green, Plan, sources, s.CanopyAt, Left);
                uint seen = s.Revision;
                float x = cell * 10f;
                s.FellBuilt(s.Survey(Rects((0f, x, 1024f, x + 17f), (x, 0f, x + 30f, 200f))));
                s.Fell(500f, 500f, 300f, 300); // a firm's felling is a change of its own
                s.BurnAt(900f, 900f, 0.5);
                s.CanopyChanged();
                var areas = new List<LayerArea>();
                Assert.That(s.ChangedSince(seen, areas), Is.True);
                Assert.That(areas.Count, Is.GreaterThan(5).And.LessThan(120));
                GreenCover.Refresh(trees, green, Plan, sources, s.CanopyAt, Left, areas);

                var fresh = new NumberLayerSet(0f, 0f, 1024f, 1024f, cell);
                NumberLayer trees2 = GreenCover.TreeCover(fresh), green2 = GreenCover.GreenSpace(fresh);
                GreenCover.Rebuild(trees2, green2, Plan, sources, s.CanopyAt, Left);
                foreach ((NumberLayer part, NumberLayer whole) in new[] { (trees, trees2), (green, green2) })
                {
                    for (int j = 0; j < whole.CellsZ; j++)
                    for (int i = 0; i < whole.CellsX; i++)
                        Assert.That(part.Get(i, j), Is.EqualTo(whole.Get(i, j)), $"{whole.Name} {i}, {j}");
                }
            }
        }

        [Test]
        public void GrowthIsAChangeEverywhere()
        {
            ForestStands s = Woods();
            uint seen = s.Revision;
            var areas = new List<LayerArea>();
            Assert.That(s.ChangedSince(seen, areas), Is.True);
            Assert.That(areas, Is.Empty);
            s.Grow(1);
            Assert.That(s.ChangedSince(seen, areas), Is.False);
        }

        [Test]
        public void ASwapCostsByTheHectaresThatStand()
        {
            ForestStands s = Woods();
            var area = OpenSquare.Core.Roads.AreaSelection.Drag(0f, 0f, 512f, 512f);
            long whole = WoodlandSwap.FeeCents(s, area, TreeKind.Broadleaf, 300_000);
            int stands = WoodlandSwap.Find(s, area, TreeKind.Broadleaf, out _).Count;
            Assert.That(whole, Is.EqualTo(WoodlandClearing.FeeCents(stands, 300_000)));
            s.FellBuilt(s.Survey(Rects((0f, 0f, 512f, 256f))));
            Assert.That(WoodlandSwap.FeeCents(s, area, TreeKind.Broadleaf, 300_000), Is.LessThan(whole));
            Assert.That(WoodlandClearing.Tonnes(s, area), Is.GreaterThan(0));
        }
    }
}
