using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>What a player picks for the tunnels of a funicular, a monorail or a canal (#1763): entrances, bores, how they are dug and what they carry.</summary>
    public class LineTunnelWishTests
    {
        static readonly MonorailType Straddle = MonorailCatalog.Type(MonorailCatalog.Straddle), Suspended = MonorailCatalog.Type(MonorailCatalog.Suspended);

        // A ridge 70 m high across the middle of a line along +Z from 0 to 2000.
        static float Ridge(float x, float z) => 70f * (float)Math.Exp(-Math.Pow((z - 1000f) / 200f, 2));

        /// <summary>Rock from the surface down, above the water table: every way of digging on land is possible in it.</summary>
        sealed class Rock : IGroundModel
        {
            public DigClass DigClassAt(float x, float z, float depthBelowSurface) => DigClass.SoftRock;

            public float WaterTableDepth(float x, float z) => 1000f;
        }

        static LineTunnelPlan Monorail(MonorailType type, LineTunnelWish wish = default, IGroundModel ground = null)
        {
            MonorailLayout layout = MonorailLayout.Plan(type, new List<MonorailWaypoint> { new MonorailWaypoint(0f, 0f, true), new MonorailWaypoint(0f, 2000f, true) }, Ridge, new[] { 0f });
            Assert.That(layout.Problem, Is.Null);
            return LineTunnelPlanner.Plan(MonorailTunnels.Route(layout.Supports, 5f), TunnelUse.Monorail, type.TopSpeedMs * 3.6f, MonorailTunnels.TunnelFrom(type),
                MonorailTunnels.Bore(type, wish.Layout), null, null, ground ?? new StandInGround(), Ridge, (x, z) => float.NaN, wish: wish);
        }

        static LineTunnelPlan Straight(TunnelUse use, LineTunnelWish wish, IGroundModel ground = null)
        {
            FunicularType hill = Funiculars.Type("funicular.hill");
            var route = new List<System.Numerics.Vector3>();
            for (int i = 0; i <= 400; i++) route.Add(new System.Numerics.Vector3(0f, 2f, i * 5f));
            return LineTunnelPlanner.Plan(route, use, 20f, FunicularTunnels.TunnelFrom(hill), FunicularTunnels.Bore(hill), null, null, ground ?? new StandInGround(), Ridge, (x, z) => float.NaN, wish: wish);
        }

        [Test]
        public void EachEndHasTheEntranceAskedForAtItsOwnPrice()
        {
            var wish = new LineTunnelWish { PortalStart = TunnelPortalKind.OpenBox, PortalEnd = TunnelPortalKind.CliffFace };
            LineTunnelPlan plan = Monorail(Straddle, wish);
            Assert.That(plan.Problem, Is.Null);
            LineTunnelPiece only = plan.Pieces.Single();
            Assert.That(only.PortalStart, Is.EqualTo(TunnelPortalKind.OpenBox));
            Assert.That(only.PortalEnd, Is.EqualTo(TunnelPortalKind.CliffFace));
            TunnelRules rules = TunnelRules.Current;
            float width = only.Section.TotalWidth;
            Assert.That(only.PortalsCents, Is.EqualTo(TunnelEntranceWorks.PriceCents(rules, TunnelUse.Monorail, TunnelPortalKind.OpenBox, 0f, width)
                + TunnelEntranceWorks.PriceCents(rules, TunnelUse.Monorail, TunnelPortalKind.CliffFace, 0f, width)));
            LineTunnelPiece turned = Monorail(Straddle, wish.Turned()).Pieces.Single();
            Assert.That(turned.PortalStart, Is.EqualTo(TunnelPortalKind.CliffFace));
            Assert.That(turned.PortalEnd, Is.EqualTo(TunnelPortalKind.OpenBox));
        }

        // Up at one in eight from 300 m on, and down at one in one before 1470 m.
        static float LongWayUp(float x, float z) => z < 300f ? 0f : Math.Min(Math.Min(72f, (z - 300f) * 0.125f), Math.Max(0f, 1470f - z));

        static IEnumerable<TestCaseData> Uses()
        {
            foreach (string type in new[] { "funicular.hill", MonorailCatalog.Straddle, MonorailCatalog.Suspended, "canal" }) yield return new TestCaseData(type);
        }

        static LineTunnelPlan Through(string type, LineTunnelWish wish, IReadOnlyList<(float from, float to)> open = null)
        {
            var route = new List<System.Numerics.Vector3>();
            for (int i = 0; i <= 400; i++) route.Add(new System.Numerics.Vector3(0f, 2f, i * 5f));
            TunnelUse use = type == "canal" ? TunnelUse.Canal : type == "funicular.hill" ? TunnelUse.Funicular : TunnelUse.Monorail;
            float from = use == TunnelUse.Canal ? CanalTunnels.TunnelFrom(CanalTunnels.FirstClass, false, true)
                : use == TunnelUse.Funicular ? FunicularTunnels.TunnelFrom(Funiculars.Type(type)) : MonorailTunnels.TunnelFrom(MonorailCatalog.Type(type));
            TunnelDesigner.SectionFor bore = use == TunnelUse.Canal ? CanalTunnels.Bore(CanalTunnels.FirstClass, false, true)
                : use == TunnelUse.Funicular ? FunicularTunnels.Bore(Funiculars.Type(type)) : MonorailTunnels.Bore(MonorailCatalog.Type(type));
            // Water lies all the way along, as before a canal's tunnel: only the others mind.
            return LineTunnelPlanner.Plan(route, use, 20f, from, bore, null, null, new StandInGround(), LongWayUp, (x, z) => use == TunnelUse.Canal ? 2f : float.NaN, wish: wish, open: open);
        }

        [TestCaseSource(nameof(Uses))]
        public void MouthsFollowTheRuleOfEveryTunnel(string type)
        {
            LineTunnelPlan plan = Through(type, default);
            Assert.That(plan.Problem, Is.Null);
            LineTunnelPiece only = plan.Pieces.Single();
            Assert.That((only.ApproachStart, only.ApproachEnd), Is.EqualTo((MouthApproach.Cutting, MouthApproach.Straight)), "a gentle rise, and a steep one");
            Assert.That(only.OutStart, Is.Zero);
            Assert.That(only.OutEnd, Is.GreaterThan(3f), "the box stands out of the slope");
            Assert.That(plan.Holds(only.To - 1f) && !plan.Buried(only.To - 1f), Is.True, "with no hill over it there");
            Assert.That(1470f - only.To, Is.EqualTo(3f).Within(1f), "at the foot, a metre under the ground");

            LineTunnelPiece cut = Through(type, new LineTunnelWish { ApproachEnd = MouthApproach.Cutting }).Pieces.Single();
            Assert.That(cut.ApproachEnd, Is.EqualTo(MouthApproach.Cutting));
            Assert.That(only.To - cut.To, Is.EqualTo(only.OutEnd).Within(0.6f));
            Assert.That(Through(type, new LineTunnelWish { PortalEnd = TunnelPortalKind.OpenBox }).Pieces.Single().ApproachEnd, Is.EqualTo(MouthApproach.Cutting), "a box stands at the end of its ramp");

            Assert.That(Through(type, new LineTunnelWish { ApproachStart = MouthApproach.Straight }).Problem, Is.EqualTo(TunnelMouthPlacing.TooFlat));
            LineTunnelPiece kept = Through(type, default, new List<(float, float)> { (0f, 40f), (1462f, 1500f) }).Pieces.Single();
            Assert.That(kept.ApproachEnd, Is.EqualTo(MouthApproach.Cutting), "a station stands in the way");
        }

        [Test]
        public void WithNothingPickedTheGameChoosesForEveryUse()
        {
            LineTunnelPiece only = Monorail(Straddle).Pieces.Single();
            Assert.That(only.PortalStart, Is.Not.EqualTo(TunnelPortalKind.Auto));
            Assert.That(only.PortalEnd, Is.Not.EqualTo(TunnelPortalKind.Auto));
            foreach (TunnelUse use in new[] { TunnelUse.Funicular, TunnelUse.Monorail, TunnelUse.Canal })
            {
                TunnelPortalKind[] offered = LineTunnelWish.Entrances(use).ToArray();
                Assert.That(offered[0], Is.EqualTo(TunnelPortalKind.Auto));
                Assert.That(offered, Has.Member(TunnelPortalKind.CliffFace).And.Member(TunnelPortalKind.OpenBox).And.Member(TunnelPortalKind.Arch));
                Assert.That(offered, Has.No.Member(TunnelPortalKind.VentedHood));
            }
        }

        [Test]
        public void AMonorailMayHaveABoreForEachWayAndAServiceBore()
        {
            foreach (MonorailType type in new[] { Straddle, Suspended })
            {
                LineTunnelPlan one = Monorail(type), twin = Monorail(type, new LineTunnelWish { Layout = TunnelLayout.TwinBore, Form = TunnelForm.Plain, Dig = LineTunnelWish.DigOf(DigMethod.TunnelBoring) });
                Assert.That(twin.Problem, Is.Null, type.Id);
                Assert.That(one.Pieces[0].Section.Bores, Is.EqualTo(1), type.Id);
                Assert.That(twin.Pieces[0].Section.Bores, Is.EqualTo(2), type.Id);
                Assert.That(twin.Pieces[0].Method, Is.EqualTo(DigMethod.TunnelBoring), type.Id);
                LineTunnelPlan rescue = Monorail(type, new LineTunnelWish { Layout = TunnelLayout.TwinBore, Form = TunnelForm.ServiceBore, Dig = LineTunnelWish.DigOf(DigMethod.TunnelBoring) });
                Assert.That(rescue.Problem, Is.Null, type.Id);
                Assert.That(rescue.Pieces[0].Section.HasService, Is.True, type.Id);
                Assert.That(rescue.CostCents, Is.GreaterThan(twin.CostCents), type.Id);
                LineTunnelPiece p = rescue.Pieces[0];
                Assert.That(LineTunnelPiece.BoreMetres(p.Section, p.Length), Is.GreaterThan(2f * p.Length), type.Id);

                var bores = new List<TunnelBore>();
                LineTunnelBores.Add(p.Use, p.Section, p.Method, p.Route, TunnelMouth.Opens(p.PortalStart), TunnelMouth.Opens(p.PortalEnd), BoreLineSet.None, type.BeamGaugeM, 1, bores);
                Assert.That(bores.Count, Is.EqualTo(3), type.Id + ": one for each beam and the service bore");
                Assert.That(bores.All(b => b.Start.Open && b.End.Open), Is.True, type.Id);
            }
        }

        [Test]
        public void AMonorailsWaysDownMayBeGentlerAndAreThenLonger()
        {
            foreach (MonorailType type in new[] { Straddle, Suspended })
            {
                var points = new List<MonorailWaypoint> { new MonorailWaypoint(0f, 0f, true), new MonorailWaypoint(0f, 3000f, true) };
                float Steepest(float ramp)
                {
                    MonorailLayout layout = MonorailLayout.Plan(type, points, (x, z) => 0f, new[] { 20f }, null, ramp);
                    Assert.That(layout.Problem, Is.Null, type.Id);
                    float most = 0f;
                    for (int i = 1; i < layout.Supports.Count; i++)
                    {
                        MonorailSupport a = layout.Supports[i - 1], b = layout.Supports[i];
                        if (a.Y < 0f && b.Y < 0f && b.Z - a.Z > 1f) most = Math.Max(most, Math.Abs(b.Y - a.Y) / (b.Z - a.Z));
                    }

                    return most;
                }

                float full = Steepest(1f), half = Steepest(new LineTunnelWish { Ramp = 50 }.RampShare);
                Assert.That(full, Is.GreaterThan(type.MaxGradient * 0.6f), type.Id);
                Assert.That(half, Is.LessThanOrEqualTo(type.MaxGradient * 0.5f + 1e-3f), type.Id);
                Assert.That(default(LineTunnelWish).RampShare, Is.EqualTo(1f));
            }

            Assert.That(new LineTunnelWish { Ramp = 5 }.Known, Is.False);
            Assert.That(new LineTunnelWish { Ramp = 101 }.Known, Is.False);
        }

        [Test]
        public void WhatALineCannotHaveIsRefusedWithAReason()
        {
            Assert.That(new LineTunnelWish { Layout = TunnelLayout.TwinBore }.Problem(TunnelUse.Funicular), Is.Not.Null);
            Assert.That(new LineTunnelWish { Layout = TunnelLayout.TwinBore }.Problem(TunnelUse.Monorail), Is.Null);
            Assert.That(new LineTunnelWish { Lines = BoreLineSet.None.With(BoreLine.Water) }.Problem(TunnelUse.Canal), Is.Not.Null);
            Assert.That(new LineTunnelWish { Lines = BoreLineSet.None.With(BoreLine.Water) }.Problem(TunnelUse.Funicular), Is.Null);
            Assert.That(new LineTunnelWish { PortalStart = (TunnelPortalKind)200 }.Known, Is.False);
            Assert.That(new LineTunnelWish { Dig = 200 }.Problem(TunnelUse.Canal), Is.Not.Null);
            Assert.That(Monorail(Straddle, new LineTunnelWish { PortalStart = TunnelPortalKind.Hood }).Problem, Is.Not.Null, "no hood on a monorail's tunnel");
            Assert.That(Straight(TunnelUse.Funicular, new LineTunnelWish { Form = TunnelForm.ServiceBore }).Problem, Is.Not.Null);
        }

        [Test]
        public void LinesArePaidForWithTheTunnelAndMustHaveRoomAndBeSafe()
        {
            BoreLineSet some = BoreLineSet.None.With(BoreLine.Fibre).With(BoreLine.LowVoltage);
            LineTunnelPlan bare = Monorail(Straddle), with = Monorail(Straddle, new LineTunnelWish { Lines = some });
            Assert.That(with.Problem, Is.Null);
            Assert.That(with.LinesCents, Is.EqualTo(LineTunnelLines.LayCents(some, with.Length)).Within(100));
            Assert.That(with.CostCents - bare.CostCents, Is.EqualTo(with.LinesCents).Within(100));
            Assert.That(Monorail(Straddle, new LineTunnelWish { Lines = BoreLineSet.None.With(BoreLine.Gas) }).Problem, Is.Not.Null, "gas needs a bore of its own");
            BoreLineSet all = BoreLineSet.None;
            foreach (BoreLine line in BoreLines.All) all = all.With(line);
            Assert.That(Straight(TunnelUse.Funicular, new LineTunnelWish { Lines = all }).Problem, Is.Not.Null, "a funicular's bore has no room for all");
            Assert.That(Straight(TunnelUse.Funicular, new LineTunnelWish { Lines = some }).Problem, Is.Null);
            Assert.That(LineTunnelLines.ChangeCents(BoreLine.Fibre, true, 500.0), Is.GreaterThan(LineTunnelLines.LayCents(BoreLineSet.None.With(BoreLine.Fibre), 500.0)),
                "dearer in a standing tunnel");
        }

        [Test]
        public void ThePipesAndCablesOfferedAreThoseThePlannerTakes()
        {
            FunicularType hill = Funiculars.Type("funicular.hill");
            LineTunnelWish Dug(DigMethod? by, TunnelLayout layout = TunnelLayout.Auto, TunnelForm form = TunnelForm.Auto) =>
                new LineTunnelWish { Dig = LineTunnelWish.DigOf(by), Layout = layout, Form = form };
            var rock = new Rock();   // what is compared is the room in the bores, not the ground
            foreach (BoreLine line in BoreLines.All)
            {
                foreach (DigMethod by in new[] { DigMethod.TunnelBoring, DigMethod.DrillAndBlast })
                {
                    LineTunnelWish wish = Dug(by);
                    LineTunnelWish with = wish;
                    with.Lines = BoreLineSet.None.With(line);
                    Assert.That(LineTunnelOffers.LineRefusal(TunnelUse.Funicular, wish, line, FunicularTunnels.Bore(hill)), Is.EqualTo(Straight(TunnelUse.Funicular, with, rock).Problem), $"funicular, {line}, {by}");
                    foreach ((TunnelLayout layout, TunnelForm form) in new[] { (TunnelLayout.SingleBore, TunnelForm.Plain), (TunnelLayout.TwinBore, TunnelForm.Plain), (TunnelLayout.TwinBore, TunnelForm.ServiceBore) })
                    {
                        wish = with = Dug(by, layout, form);
                        with.Lines = BoreLineSet.None.With(line);
                        Assert.That(LineTunnelOffers.LineRefusal(TunnelUse.Monorail, wish, line, MonorailTunnels.Bore(Straddle, layout)), Is.EqualTo(Monorail(Straddle, with, rock).Problem), $"monorail, {line}, {by}, {layout}, {form}");
                    }
                }
            }

            LineTunnelWish any = default;
            Assert.That(LineTunnelOffers.LineRefusal(TunnelUse.Funicular, any, BoreLine.Gas, FunicularTunnels.Bore(hill)), Is.Not.Null, "one bore has no place apart, whatever digs it");
            Assert.That(LineTunnelOffers.LineRefusal(TunnelUse.Funicular, any, BoreLine.Fibre, FunicularTunnels.Bore(hill)), Is.Null);
            any.Lines = BoreLineSet.None.With(BoreLine.Gas);
            Assert.That(LineTunnelOffers.LineRefusal(TunnelUse.Funicular, any, BoreLine.Gas, FunicularTunnels.Bore(hill)), Is.Null, "one that is chosen can be taken out");
        }

        [Test]
        public void AFlatArchIsOfferedOnlyWhereItIsBlasted()
        {
            foreach (string type in new[] { "funicular.hill", MonorailCatalog.Straddle, MonorailCatalog.Suspended, "canal" })
            {
                TunnelUse use = type == "canal" ? TunnelUse.Canal : type == "funicular.hill" ? TunnelUse.Funicular : TunnelUse.Monorail;
                TunnelDesigner.SectionFor Bores(TunnelLayout layout) => use == TunnelUse.Canal ? CanalTunnels.Bore(CanalTunnels.FirstClass, false, true)
                    : use == TunnelUse.Funicular ? FunicularTunnels.Bore(Funiculars.Type(type)) : MonorailTunnels.Bore(MonorailCatalog.Type(type), layout);
                var wish = new LineTunnelWish { Layout = TunnelLayout.SingleBore, Form = TunnelForm.FlatArch, Ramp = 50 };
                foreach (DigMethod by in LineTunnelWish.Methods)
                {
                    wish.Dig = LineTunnelWish.DigOf(by);
                    string why = LineTunnelOffers.FormRefusal(use, TunnelForm.FlatArch, by, Bores(TunnelLayout.SingleBore));
                    Assert.That(why == null, Is.EqualTo(by == DigMethod.DrillAndBlast), $"{type}, {by}: {why}");
                    LineTunnelWish asked = LineTunnelOffers.Fitting(use, wish, Bores);
                    Assert.That((asked.Layout, asked.Form), Is.EqualTo(why == null ? (TunnelLayout.SingleBore, TunnelForm.FlatArch) : (TunnelLayout.Auto, TunnelForm.Auto)), $"{type}, {by}");
                    Assert.That((asked.Method, asked.Ramp), Is.EqualTo(((DigMethod?)by, (byte)50)), "the rest is asked as picked");
                }

                Assert.That(LineTunnelOffers.FormRefusal(use, TunnelForm.FlatArch, null, Bores(TunnelLayout.SingleBore)), Is.Null, "left to the ground, it is blasted");
            }

            // Twin bores picked for a monorail are not asked of a funicular.
            var twin = new LineTunnelWish { Layout = TunnelLayout.TwinBore, Form = TunnelForm.Plain };
            Assert.That(LineTunnelOffers.Fitting(TunnelUse.Monorail, twin, null).Same(twin), Is.True);
            Assert.That(LineTunnelOffers.Fitting(TunnelUse.Funicular, twin, null).Same(default), Is.True);
        }

        [Test]
        public void TheWishIsKeptWithARequestToTheState()
        {
            var wish = new LineTunnelWish
            {
                Dig = LineTunnelWish.DigOf(DigMethod.DrillAndBlast), Layout = TunnelLayout.TwinBore, Form = TunnelForm.ServiceBore, PortalStart = TunnelPortalKind.Arch,
                PortalEnd = TunnelPortalKind.Sloped, Lines = BoreLineSet.None.With(BoreLine.Water).With(BoreLine.CableTv), Walls = true, Ramp = 75,
                ApproachStart = MouthApproach.Straight, ApproachEnd = MouthApproach.Cutting,
            };
            var bytes = new MemoryStream();
            using var o = new BinaryWriter(bytes);
            wish.Write(o);
            o.Flush();
            bytes.Position = 0;
            LineTunnelWish read = LineTunnelWish.Read(new BinaryReader(bytes));
            Assert.That(read.Same(wish), Is.True);
            Assert.That(read.Method, Is.EqualTo(DigMethod.DrillAndBlast));
            Assert.That(read.Turned().ApproachStart, Is.EqualTo(MouthApproach.Cutting), "laid from the other end");
            Assert.That(new LineTunnelWish { ApproachEnd = (MouthApproach)9 }.Known, Is.False);
            Assert.That(bytes.Position, Is.EqualTo(bytes.Length));
            Assert.That(default(LineTunnelWish).Method, Is.Null);
        }

        [Test]
        public void AFunicularsCuttingsCostWhatIsDug()
        {
            FunicularType hill = Funiculars.Type("funicular.hill");
            FunicularTrack track = FunicularTrack.Plan(hill, new List<(float x, float z)> { (0f, 0f), (300f, 0f) });
            Assert.That(track.Problem, Is.Null);
            float Ground(float s) => s * 0.3f;
            FunicularTunnels.SetGrades(track, new FunicularDig { Tunnel = true, BottomDepth = 5f, TopDepth = 5f }, Ground);
            var ground = new float[31];
            for (int i = 0; i < ground.Length; i++) ground[i] = Ground(track.HorizontalM * i / 30f);
            FunicularProfile p = Funiculars.Profile(track, ground, FunicularTunnels.TunnelFrom(hill));
            Assert.That(p.MeanCutM, Is.EqualTo(5f).Within(0.1f), "5 m below the ground all the way, and no tunnel");
            long estimate = Funiculars.BuildCostCents(hill, p);
            p.CuttingsPriced = true;
            p.CuttingCents = 123_456_789;
            long dug = Funiculars.BuildCostCents(hill, p);
            p.CuttingCents = 0;
            Assert.That(dug - Funiculars.BuildCostCents(hill, p), Is.EqualTo(123_456_789));
            Assert.That(Funiculars.BuildCostCents(hill, p), Is.LessThanOrEqualTo(estimate));
        }
    }
}
