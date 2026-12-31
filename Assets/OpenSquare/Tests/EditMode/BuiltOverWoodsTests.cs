using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Woods and what is planned and built on them (issue #1823): the plan fells nothing, works do, once, and the ground they leave grows young trees.</summary>
    public class BuiltOverWoodsTests
    {
        const byte Residential = 1, Natural = 6, Protected = 7;
        const long FeePerHa = 300_000, PerTonne = 6_000;

        static ForestStands Woods()
        {
            var s = new ForestStands(0f, 0f, 512f, 512f);
            s.Sync((x, z) => Natural, null, null);
            s.Reconcile(new GroundClearing()); // the first look at what is built: nothing
            return s;
        }

        static GroundClearing Rect(float x0, float z0, float x1, float z1)
        {
            var g = new GroundClearing();
            g.AddRect((x0 + x1) * 0.5f, (z0 + z1) * 0.5f, (x1 - x0) * 0.5f, (z1 - z0) * 0.5f, 1f, 0f);
            return g;
        }

        static byte[] Bytes(ForestStands s)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) s.Write(w);
            return ms.ToArray();
        }

        static ForestStands Read(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            return ForestStands.Read(r);
        }

        [Test]
        public void APlanChangeAndItsUndoLeaveTheStandsIdentical()
        {
            ForestStands s = Woods();
            WoodlandClearing.Clear(s, AreaSelection.Drag(0f, 0f, 64f, 64f)); // one bare already
            byte[] before = Bytes(s);
            s.Totals(out _, out double timber, out _);
            s.Sync((x, z) => Residential, null, null);
            s.Totals(out _, out double planned, out _);
            Assert.That(planned, Is.EqualTo(timber), "nothing is felled by a plan");
            Assert.That(s.FelledTonnes, Is.EqualTo(Read(before).FelledTonnes));
            Assert.That(s.StandsAt(100f, 100f, out StandUse use), Is.True, "and it is still drawn");
            Assert.That(use, Is.EqualTo(StandUse.Planned));
            s.Sync((x, z) => Natural, null, null);
            Assert.That(Bytes(s), Is.EqualTo(before));

            // The same for a reserve, and through a save in between.
            s.Sync((x, z) => Protected, null, null);
            before = Bytes(s);
            s.Sync((x, z) => Residential, null, null);
            s = Read(Bytes(s));
            s.Sync((x, z) => Protected, null, null);
            Assert.That(Bytes(s), Is.EqualTo(before));
        }

        [Test]
        public void BothWaysOfClearingCostTheSame()
        {
            ForestStands bulldozed = Woods(), built = Woods();
            AreaSelection area = AreaSelection.Drag(0f, 0f, 128f, 128f);
            long fee = WoodlandClearing.FeeCents(bulldozed, area, FeePerHa);
            WoodlandClearing.Clear(bulldozed, area, out double tonnes);

            built.Sync((x, z) => Residential, null, null);
            ForestStands.Felling felling = built.Survey(Rect(0f, 0f, 128f, 128f));
            Assert.That(WoodlandFelling.FeeCents(felling.Hectares, FeePerHa), Is.EqualTo(fee));
            Assert.That(felling.Tonnes, Is.EqualTo(tonnes).Within(1e-3));
            Assert.That(built.FellBuilt(felling), Is.EqualTo(tonnes).Within(1e-3));
            Assert.That(WoodlandFelling.TimberCents(built.FelledTonnes, PerTonne), Is.EqualTo(WoodlandFelling.TimberCents(bulldozed.FelledTonnes, PerTonne)).Within(1));
        }

        [Test]
        public void ARoadTakesItsShareOffTimberCanopyAndGrowth()
        {
            ForestStands s = Woods();
            s.TryGet(0, 0, out Stand whole);
            s.Totals(out double hectares, out _, out _);
            // 16 m wide through the first stand: two of its eight rows of parts.
            ForestStands.Felling road = s.Survey(Rect(0f, 16f, 64f, 32f));
            Assert.That(road.Hectares, Is.EqualTo(0.1024).Within(1e-9));
            Assert.That(WoodlandFelling.NeedsPermit(road), Is.False, "a short piece");
            double tonnes = s.FellBuilt(road);
            Assert.That(tonnes, Is.EqualTo(0.1024 * whole.VolumePerHa * ForestStands.TonnesPerCubicMetre).Within(1e-3));
            s.TryGet(0, 0, out Stand rest);
            Assert.That(rest.Standing, Is.EqualTo(0.75f));
            Assert.That(rest.VolumePerHa, Is.EqualTo(whole.VolumePerHa), "the trees beside it are as they were");
            Assert.That(s.BuiltOverAt(5f, 5f), Is.EqualTo(0.25f));
            Assert.That(s.CanopyAt(20f, 20f), Is.EqualTo(0f));
            Assert.That(s.CanopyAt(20f, 50f), Is.GreaterThan(0f));
            s.Totals(out double left, out _, out _);
            Assert.That(left, Is.EqualTo(hectares - 0.1024).Within(1e-9));

            Assert.That(s.FellBuilt(s.Survey(Rect(0f, 16f, 64f, 32f))), Is.EqualTo(0), "the timber is sold once");
            byte[] bytes = Bytes(s);
            Assert.That(Bytes(Read(bytes)), Is.EqualTo(bytes));
            Assert.That(Read(bytes).BuiltOverAt(5f, 5f), Is.EqualTo(0.25f), "saved");
        }

        [Test]
        public void WhatIsTakenAwayGrowsBackYoungOnNaturalLandOnly()
        {
            ForestStands s = Woods();
            s.TryGet(0, 0, out Stand whole);
            GroundClearing plot = Rect(0f, 0f, 64f, 32f);
            s.FellBuilt(s.Survey(plot));
            Assert.That(s.Reconcile(plot).Any, Is.False, "billed by its own work already");
            Assert.That(s.BuiltOverAt(5f, 5f), Is.EqualTo(0.5f));
            s.Reconcile(new GroundClearing());
            s.TryGet(0, 0, out Stand back);
            Assert.That(back.Standing, Is.EqualTo(1f));
            Assert.That(back.CubicMetres, Is.EqualTo(whole.CubicMetres * 0.5).Within(1e-2), "no timber comes back, only ground");
            Assert.That(back.AgeYears, Is.LessThan(whole.AgeYears));

            ForestStands homes = Woods();
            homes.Sync((x, z) => Residential, null, null);
            homes.FellBuilt(homes.Survey(plot));
            homes.Reconcile(new GroundClearing());
            Assert.That(homes.BuiltOverAt(5f, 5f), Is.EqualTo(0.5f), "a plot pulled down in a town grows no wood");
            homes.Sync((x, z) => Natural, null, null);
            homes.Reconcile(new GroundClearing());
            Assert.That(homes.BuiltOverAt(5f, 5f), Is.EqualTo(0f));
        }

        [Test]
        public void AboveAHectareAPermitIsNeededAndUsedOnce()
        {
            ForestStands s = Woods();
            GroundClearing works = Rect(0f, 0f, 256f, 48f); // 1.23 ha in four stands
            ForestStands.Felling felling = s.Survey(works);
            Assert.That(WoodlandFelling.NeedsPermit(felling), Is.True);
            Assert.That(felling.NeedPermit.Count, Is.EqualTo(4));
            foreach ((float x, float z) in felling.NeedPermit) Assert.That(s.Permit(x, z), Is.True);
            s = Read(Bytes(s));
            Assert.That(s.PermitCount, Is.EqualTo(4));
            felling = s.Survey(works);
            Assert.That(WoodlandFelling.NeedsPermit(felling), Is.False);
            Assert.That(felling.Hectares, Is.GreaterThan(1.0), "the fee is still due");
            s.Reconcile(Rect(0f, 0f, 16f, 16f));
            Assert.That(s.PermitCount, Is.EqualTo(4), "a small work beside it uses none");
            s.OpenJournal(0, 1_000, 100);
            s.FellBuilt(s.Survey(works));
            s.CloseJournal();
            Assert.That(s.PermitCount, Is.EqualTo(0));
        }

        [Test]
        public void AnOldGameHasWhatIsBuiltTakenOffWithoutASale()
        {
            var s = new ForestStands(0f, 0f, 512f, 512f);
            s.Sync((x, z) => Natural, null, null);
            GroundClearing town = Rect(0f, 0f, 200f, 200f);
            Assert.That(s.Reconcile(town).Any, Is.False);
            Assert.That(s.FelledTonnes, Is.EqualTo(0));
            Assert.That(s.TryGetAt(20f, 20f, out _), Is.False, "nothing of it stands");
            Assert.That(s.CanopyAt(20f, 20f), Is.EqualTo(0f));
            Assert.That(s.Reconcile(Rect(0f, 0f, 300f, 200f)).Any, Is.True, "later works are felled and paid");
        }

        [Test]
        public void TheEditorPaintsGrownWoods()
        {
            var s = new ForestStands(0f, 0f, 512f, 512f);
            s.Sync((x, z) => Residential, null, null);
            s.Sync((x, z) => Natural, null, null, null, grown: true);
            Assert.That(s.TryGet(1, 1, out Stand stand), Is.True);
            Assert.That(stand.VolumePerHa, Is.GreaterThan(0f));
            s.Sync((x, z) => ForestStands.LandTreeless, null, null, null, grown: true);
            Assert.That(s.Count, Is.EqualTo(0));
        }
    }
}
