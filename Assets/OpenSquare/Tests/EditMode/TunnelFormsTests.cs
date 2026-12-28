using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Forms of tunnels, floating tunnels, digging prices against real ones, and an entrance for each end (#1679).</summary>
    public class TunnelFormsTests
    {
        static readonly TunnelRules Rules = new TunnelRules();
        static readonly DigRates Rates = new DigRates();

        sealed class Ground : IGroundModel
        {
            readonly Func<float, DigClass> m_Class;
            public Ground(DigClass c) { m_Class = _ => c; }
            public Ground(Func<float, DigClass> c) { m_Class = c; }
            public DigClass DigClassAt(float x, float z, float depth) => m_Class(x);
            public float WaterTableDepth(float x, float z) => 10f;
        }

        static RoadTunnelNeeds Road(int lanes) =>
            new RoadTunnelNeeds { Lanes = lanes, LaneWidth = 3.5f, Clearance = 4.7f, JetFans = true, Divided = lanes >= 4 };

        /// <summary>A road's bores as the simulation gives them, on two decks when asked for.</summary>
        static TunnelDesigner.SectionFor Roads(int lanes, float length, TunnelForm form = TunnelForm.Auto) => (shape, ground) =>
            form == TunnelForm.DoubleDeck && Road(lanes).Divided && (shape == TunnelShape.Circular || shape == TunnelShape.Box)
                ? TunnelProfiles.DoubleDeck(Road(lanes), shape, Rules)
                : TunnelProfiles.Road(Road(lanes), shape, TunnelLayout.Auto, length, ground, Rules);

        static TunnelDesigner.SectionFor Rails(RailKind kind, float length, TunnelLayout layout = TunnelLayout.TwinBore) =>
            (shape, ground) => TunnelProfiles.Rail(kind, 2, Electrification.Overhead, RailRules.StandardGaugeMm, shape, layout, length, ground, RailRules.Default(), Rules);

        static List<Vector3> Level(float length, float depth)
        {
            var route = new List<Vector3>();
            int n = Math.Max(20, (int)(length / 100f));
            for (int i = 0; i <= n; i++) route.Add(new Vector3(length * i / n, -depth, 0f));
            return route;
        }

        static TunnelDesign Design(float length, float depth, TunnelDesigner.SectionFor sections, DigClass ground, DigMethod? method, bool rail, TunnelWish wish = default,
            float wet = 0f, float sea = 0f, TunnelUse use = TunnelUse.Road, float kmh = 0f)
        {
            float a = (length - wet) * 0.5f, b = a + wet;
            return TunnelDesigner.Design(Level(length, depth), sections, method, rail, !rail, false, new Ground(ground),
                (x, z) => x > a && x < b ? -sea : 0f, (x, z) => x > a && x < b ? 0f : float.NaN, Rates, Rules, use, kmh, wish);
        }

        static double PerKm(in TunnelDesign d)
        {
            Assert.That(d.Problem, Is.Null);
            return d.CostCents / 1e8 / (d.Dig.Length / 1000.0);
        }

        // ---- forms ----------------------------------------------------------

        [Test]
        public void TheChannelTunnelsBoresHaveAServiceBoreBetween()
        {
            TunnelDesign d = Design(50_000f, 80f, Rails(RailKind.HighSpeed, 50_000f), DigClass.SoftRock, DigMethod.TunnelBoring, true, use: TunnelUse.HighSpeed);
            Assert.That(d.Form, Is.EqualTo(TunnelForm.ServiceBore), "the game picks it for very long railways");
            TunnelSection s = d.Section;
            Assert.That(s.HasService);
            Assert.That(s.ServiceInner, Is.EqualTo(4.8f));
            Assert.That(s.ServiceOuter, Is.InRange(5.2f, 5.9f));
            Assert.That(s.BoreSpacing, Is.InRange(25f, 36f), "30 m in the Channel Tunnel, whose bores are smaller");
            Assert.That(d.Equipment.ServiceBore, Is.EqualTo(50_000f).Within(1f));
            Assert.That(d.Equipment.EscapeGallery, Is.Zero, "the service bore is the way out");
            Assert.That(d.Equipment.CrossPassages, Is.GreaterThan(80));

            Assert.That(Design(20_000f, 80f, Rails(RailKind.HighSpeed, 20_000f), DigClass.SoftRock, DigMethod.TunnelBoring, true, use: TunnelUse.HighSpeed).Form,
                Is.EqualTo(TunnelForm.Plain));
            Assert.That(Design(50_000f, 80f, Rails(RailKind.HighSpeed, 50_000f), DigClass.SoftRock, DigMethod.TunnelBoring, true,
                new TunnelWish { Form = TunnelForm.Plain }, use: TunnelUse.HighSpeed).Section.HasService, Is.False, "unless told not to");
        }

        [Test]
        public void ASingleBoreHasItsServiceBoreBeside()
        {
            TunnelDesign d = Design(8_000f, 80f, Roads(2, 8_000f), DigClass.HardRock, DigMethod.DrillAndBlast, false, new TunnelWish { Form = TunnelForm.ServiceBore });
            Assert.That(d.Problem, Is.Null);
            Assert.That(d.Section.Bores, Is.EqualTo(1));
            Assert.That(d.Section.ServiceOffset - d.Section.ServiceOuter * 0.5f, Is.GreaterThan(d.Section.OuterWidth * 0.5f + 1f), "ground between them");
            Assert.That(d.Equipment.CrossPassages, Is.EqualTo(15));
            Assert.That(d.Equipment.ExitShafts + d.Equipment.EscapeGallery, Is.Zero);

            var works = new List<UndergroundVolume>();
            TunnelWorks.Volumes(new UndergroundOwner(UndergroundKind.Tunnel, 1), d.Section,
                new TunnelWork { Kind = TunnelWorkKind.CrossPassage, Forward = Vector2.UnitY }, works);
            Assert.That(works.Count, Is.EqualTo(1), "a passage to the service bore");
        }

        [Test]
        public void ABoxHasItsServicePassageBetweenTheCells()
        {
            TunnelSection plain = Roads(4, 1000f)(TunnelShape.Box, DigClass.Soil);
            TunnelSection box = TunnelProfiles.WithService(plain, DigClass.Soil, Rules);
            Assert.That(box.HasService, Is.False);
            Assert.That(box.ServiceCell, Is.EqualTo(Rules.ServiceCellWidth));
            Assert.That(box.TotalWidth, Is.EqualTo(plain.TotalWidth + Rules.ServiceCellWidth - TunnelProfiles.BoxGallery).Within(1e-3));
            TunnelDesign one = Design(600f, 9f, Roads(2, 600f), DigClass.Soil, DigMethod.CutAndCover, false, new TunnelWish { Form = TunnelForm.ServiceBore });
            Assert.That(one.Problem, Is.Not.Null, "one cell has nowhere between");
        }

        [Test]
        public void TwoDecksOfTwoLanesAreAsWideAsTheEurasiaTunnel()
        {
            TunnelSection s = TunnelProfiles.DoubleDeck(Road(4), TunnelShape.Circular, Rules);
            Assert.That(s.InnerWidth, Is.InRange(11f, 12.6f), "12.0 m inside");
            Assert.That(s.Bores, Is.EqualTo(1));
            Assert.That(s.PerBore, Is.EqualTo(2));
            Assert.That(s.HeightLimit, Is.EqualTo(2.8f).Within(1e-3));
            Assert.That(s.DeckRise, Is.InRange(3.2f, 4.2f));
            s.DeckShift(backward: true, -3.5f, out float sideways, out float up);
            Assert.That((sideways, up), Is.EqualTo((3.5f, s.DeckRise)));

            var wish = new TunnelWish { Form = TunnelForm.DoubleDeck };
            TunnelDesign decks = Design(5_000f, 60f, Roads(4, 5_000f, wish.Form), DigClass.SoftRock, DigMethod.TunnelBoring, false, wish);
            TunnelDesign twin = Design(5_000f, 60f, Roads(4, 5_000f), DigClass.SoftRock, DigMethod.TunnelBoring, false);
            Assert.That(decks.Problem, Is.Null);
            Assert.That(decks.CostCents, Is.LessThan(twin.CostCents), "one machine instead of two");
            Assert.That(decks.Equipment.SpeedLimitKmh, Is.EqualTo(70));
        }

        [Test]
        public void OnlyADividedRoadHasTwoDecks()
        {
            var wish = new TunnelWish { Form = TunnelForm.DoubleDeck };
            TunnelDesign road = Design(3_000f, 60f, Roads(2, 3_000f, wish.Form), DigClass.SoftRock, null, false, wish);
            Assert.That(road.Problem, Is.EqualTo("Only a divided road can have one carriageway over the other."));
            TunnelDesign blast = Design(3_000f, 60f, Roads(4, 3_000f, wish.Form), DigClass.HardRock, DigMethod.DrillAndBlast, false, wish);
            Assert.That(blast.Problem, Is.Not.Null);
            Assert.That(Design(3_000f, 60f, Roads(4, 3_000f, wish.Form), DigClass.HardRock, null, false, wish).Method, Is.EqualTo(DigMethod.TunnelBoring), "the game digs it the way it can");
        }

        [Test]
        public void AFlatArchIsWideAndLowAndBlasted()
        {
            var wish = new TunnelWish { Form = TunnelForm.FlatArch };
            TunnelDesign d = Design(2_000f, 60f, Roads(4, 2_000f), DigClass.HardRock, null, false, wish);
            Assert.That(d.Problem, Is.Null);
            Assert.That(d.Method, Is.EqualTo(DigMethod.DrillAndBlast));
            Assert.That(d.Section.Shape, Is.EqualTo(TunnelShape.FlatArch));
            Assert.That(d.Section.Bores, Is.EqualTo(1), "every lane under one arch");
            TunnelSection round = TunnelProfiles.Road(Road(4), TunnelShape.Horseshoe, TunnelLayout.SingleBore, 2_000f, DigClass.HardRock, Rules);
            Assert.That(d.Section.InnerHeight, Is.LessThan(round.InnerHeight - 1f));
            Assert.That(d.Section.ArchRise, Is.LessThan(round.ArchRise));
            Assert.That(d.Section.InnerWidth, Is.EqualTo(round.InnerWidth));

            Assert.That(Design(2_000f, 60f, Roads(4, 2_000f), DigClass.Soil, null, false, wish).Problem, Is.Not.Null, "no arch in soil");
            Assert.That(Design(2_000f, 60f, Roads(8, 2_000f), DigClass.HardRock, null, false, wish).Problem, Is.Not.Null, "eight lanes are too wide");
        }

        [Test]
        public void ALineBesideABoxSharesItsWall()
        {
            TunnelSection road = Roads(4, 1000f)(TunnelShape.Box, DigClass.Soil), rail = Rails(RailKind.Heavy, 1000f)(TunnelShape.Box, DigClass.Soil);
            float offset = TunnelProfiles.SharedOffset(road, rail);
            TunnelSection a = TunnelProfiles.Shared(road, rail, offset), b = TunnelProfiles.Shared(rail, road, -offset);
            Assert.That(a.SharedRight && !a.SharedLeft && b.SharedLeft && !b.SharedRight);
            Assert.That(a.RightFace, Is.EqualTo(offset + b.LeftFace).Within(1e-3), "the two parts meet in the middle of the wall");
            Assert.That(a.TotalWidth + b.TotalWidth, Is.EqualTo(road.TotalWidth + rail.TotalWidth - 2f * road.Lining + TunnelProfiles.BoxInnerWall).Within(1e-3));
            Assert.That(a.TotalWidth + b.TotalWidth, Is.InRange(36f, 48f), "Øresund's four lanes and two tracks are 38.8 m wide");
            Assert.That(SharedStructures.SharedBoxCost(200e6, 40e6, 60e6), Is.EqualTo(90e6).Within(1.0));
            Assert.That(Design(600f, 9f, Roads(4, 600f), DigClass.Soil, null, false, new TunnelWish { Form = TunnelForm.SharedBox }).Problem, Is.Not.Null, "it takes two lines");
        }

        // ---- floating -------------------------------------------------------

        /// <summary>A fjord between x 1000 and 3000 with walls as steep as cliffs, <paramref name="deep"/> m of water; land at +20.</summary>
        static TunnelDesign Fjord(float deep, float depth, DigMethod? method, TunnelMooring mooring = TunnelMooring.None, float shelf = 0f)
        {
            float Bed(float x, float z)
            {
                if (x < 1000f || x > 3000f) return 20f;
                float d = Math.Min(x - 1000f, 3000f - x);
                return d < shelf ? -depth - 6f : -Math.Min(deep, d * 2f + 5f);
            }

            var route = new List<Vector3>();
            for (int i = 0; i <= 80; i++) route.Add(new Vector3(i * 50f, -depth, 0f));
            return TunnelDesigner.Design(route, Roads(2, 4000f), method, false, true, false, new Ground(DigClass.HardRock),
                Bed, (x, z) => x >= 1000f && x <= 3000f ? 0f : float.NaN, Rates, Rules, wish: new TunnelWish { Mooring = mooring });
        }

        [Test]
        public void AFjordTooDeepForTheOthersIsCrossedAfloat()
        {
            TunnelDesign d = Fjord(400f, 40f, null);
            Assert.That(d.Problem, Is.Null);
            Assert.That(d.Method, Is.EqualTo(DigMethod.Floating));
            for (int m = 0; m < (int)DigMethod.Floating; m++) Assert.That(d.Dig.Estimates[m].Feasible, Is.False, ((DigMethod)m).ToString());
            Assert.That(d.Section.Shape, Is.EqualTo(TunnelShape.Circular));
            Assert.That(d.Mooring, Is.EqualTo(TunnelMooring.Tethers));
            Assert.That(d.Dig.LengthAfloat, Is.InRange(1_800f, 2_000f));
            Assert.That(d.Equipment.UpkeepPerYearCents, Is.GreaterThan((long)(d.Dig.LengthAfloat * Rules.FloatingUpkeepPerMetreYearCents)));
            Assert.That(d.CostCents / 1e8 / 4.0, Is.InRange(100.0, 500.0), "dear, but nobody knows how dear");
            Assert.That(TunnelConstruction.SetupDays(DigMethod.Floating, Rates), Is.EqualTo(Rates.FloatingSetupDays));
            Assert.That(Fjord(900f, 40f, null).Mooring, Is.EqualTo(TunnelMooring.Pontoons), "too deep for cables");
        }

        [Test]
        public void AFloatingTunnelIsRefusedWhereItMakesNoSense()
        {
            string Reason(TunnelDesign d) => d.Dig.Estimate(DigMethod.Floating).Reason;
            Assert.That(Reason(Fjord(400f, 20f, null)), Does.Contain("ships"));
            Assert.That(Reason(Fjord(80f, 40f, null)), Does.Contain("too deep for the other methods"));
            Assert.That(Reason(Fjord(900f, 40f, null, TunnelMooring.Tethers)), Does.Contain("cables"));
            Assert.That(Reason(Fjord(400f, 40f, null, shelf: 500f)), Does.Contain("steeper shore"));
            Assert.That(Design(2_000f, 40f, Roads(2, 2_000f), DigClass.HardRock, DigMethod.Floating, false).Problem, Is.Not.Null, "on dry land");
        }

        [Test]
        public void AChoiceForOneRoadLeavesTheChoicesKeptForAnother()
        {
            // Kept for a motorway: two decks, daylight screens, shuttles from the railway before it.
            var kept = new TunnelWish
            {
                Form = TunnelForm.DoubleDeck, Fittings = TunnelFittings.WideShuttles | TunnelFittings.Cooling, PortalStart = TunnelPortalKind.Hood, HoodStart = 120f,
                PortalEnd = TunnelPortalKind.DaylightScreens, NoSidewalks = true,
            };
            // A footpath can have none of it, and its ramps are set gentle.
            var shown = new TunnelWish { NoSidewalks = true };
            TunnelWish chosen = shown;
            chosen.Ramps = RampSlope.Gentle;
            TunnelWish after = kept.With(shown, chosen);
            Assert.That(after.Ramps, Is.EqualTo(RampSlope.Gentle));
            after.Ramps = kept.Ramps;
            Assert.That(after.Same(kept), Is.True, "all the rest is as it was");

            // One fitting turned on, the other shown and turned off, a third not shown.
            shown.Fittings = TunnelFittings.Cooling;
            chosen = shown;
            chosen.Fittings = TunnelFittings.ReliefDucts;
            Assert.That(kept.With(shown, chosen).Fittings, Is.EqualTo(TunnelFittings.WideShuttles | TunnelFittings.ReliefDucts));

            // An entrance picked takes the place of the one kept, with its hood.
            chosen = shown;
            chosen.PortalStart = TunnelPortalKind.Arch;
            after = kept.With(shown, chosen);
            Assert.That((after.PortalStart, after.HoodStart, after.PortalEnd), Is.EqualTo((TunnelPortalKind.Arch, 0f, TunnelPortalKind.DaylightScreens)));

            // What is shown as kept is set as chosen.
            Assert.That(kept.With(kept, default).Same(default), Is.True);
        }

        [Test]
        public void ARoadAcrossAFjordDivesOnlyAsDeepAsShipsNeed()
        {
            var samples = new List<TunnelDive.Sample>();
            for (float s = 0f; s <= 6000f; s += 10f)
            {
                bool wet = s > 1500f && s < 4500f;
                samples.Add(new TunnelDive.Sample { S = s, Road = 5f, Ground = wet ? -Math.Min(500f, Math.Min(s - 1500f, 4500f - s) * 3f + 10f) : 60f, Wet = wet, Surface = 0f });
            }

            var bends = new List<(float s, float height)>();
            Assert.That(TunnelDive.Bends(samples, 5f, 5f, 10f, 6f, 0.05f, 1f, 8f, bends), Is.False, "500 m is too deep to dive under");
            Assert.That(TunnelDive.Bends(samples, 5f, 5f, 10f, 6f, 0.05f, 1f, 8f, bends, floatTop: 8f, shipDepth: 25f), Is.True);
            Assert.That(bends[0].height, Is.EqualTo(-25f - 8f - 1f).Within(1e-3));
            Assert.That(bends.Count, Is.EqualTo(2));
        }

        // ---- prices -----------------------------------------------------------

        /// <summary>Millions of euros a kilometre against the real tunnels, in today's money: <see cref="DigRates"/> has the sources and how they were brought to today.</summary>
        [Test]
        public void DiggingCostsAboutWhatRealTunnelsDid()
        {
            var seen = new List<string>();
            var wrong = new List<string>();
            void Near(string name, double real, double low, double high, in TunnelDesign d)
            {
                double got = PerKm(d);
                seen.Add($"{name}: real {real:0}, game {got:0}");
                if (got < low || got > high) wrong.Add(seen[seen.Count - 1]);
            }

            TunnelDesign Rail(float km, float depth, DigClass ground, DigMethod method, float wet = 0f, float sea = 0f, RailKind kind = RailKind.HighSpeed) =>
                Design(km * 1000f, depth, Rails(kind, km * 1000f), ground, method, true, new TunnelWish { Form = TunnelForm.Plain }, wet, sea,
                    TunnelUses.Of(kind), 250f);
            TunnelDesign Lanes(int lanes, float km, float depth, DigClass ground, DigMethod method, float wet = 0f, float sea = 0f) =>
                Design(km * 1000f, depth, Roads(lanes, km * 1000f), ground, method, false, default, wet, sea, kmh: 80f);

            Near("Westerschelde, 2+2, bored in soil", 172, 110, 260, Lanes(4, 6.6f, 50f, DigClass.Soil, DigMethod.TunnelBoring, 4_500f, 20f));
            Near("Katzenberg, two tracks, bored in soft rock", 97, 70, 190, Rail(9.4f, 60f, DigClass.SoftRock, DigMethod.TunnelBoring));
            Near("HS2's guide, two tracks, bored in soft ground", 118, 80, 200, Rail(7f, 35f, DigClass.Soil, DigMethod.TunnelBoring));
            Near("Rennsteig, 2+2, blasted in rock", 49, 35, 120, Lanes(4, 7.9f, 150f, DigClass.HardRock, DigMethod.DrillAndBlast));
            Near("Hamburg-Altona, 4+4, cut and cover", 354, 180, 450, Lanes(8, 2.2f, 8.5f, DigClass.Soil, DigMethod.CutAndCover));
            Near("Warnow, 2+2, immersed", 527, 200, 700, Lanes(4, 0.79f, 18f, DigClass.Soil, DigMethod.ImmersedTube, 650f, 9f));
            Near("a long 2+2 immersed crossing (two thirds of Drogden's width)", 185, 110, 260, Lanes(4, 4f, 20f, DigClass.Soil, DigMethod.ImmersedTube, 3_500f, 10f));
            foreach (string line in seen) TestContext.WriteLine(line);
            Assert.That(wrong, Is.Empty, string.Join("\n", seen));
        }

        // ---- entrances ---------------------------------------------------------

        [Test]
        public void EachEndGetsTheEntranceItsGroundAsksFor()
        {
            // A cliff of rock at the start, a gentle slope of soil at the end.
            float Surface(float x, float z) => x < 60f ? 6f + x * 2f : Math.Max(8f, 126f - Math.Max(0f, x - 1500f) * 0.11f);
            var route = Level(2_670f, 0f);
            TunnelDesign Of(TunnelUse use, float kmh, TunnelWish wish = default, bool joined = false) => TunnelDesigner.Design(route, Rails(RailKind.Metro, 2_670f), DigMethod.DrillAndBlast, true, false, false,
                new Ground(x => x < 2_500f ? DigClass.HardRock : DigClass.Soil), Surface, null, Rates, Rules, use, kmh, wish, joinedEnd: joined);

            TunnelEquipment e = Of(TunnelUse.Metro, 80f).Equipment;
            Assert.That(e.PortalStart, Is.EqualTo(TunnelPortalKind.CliffFace));
            Assert.That(e.PortalEnd, Is.EqualTo(TunnelPortalKind.OpenBox), "the shallow end is dug from the surface");
            Assert.That(e.Portals, Is.EqualTo(2));

            TunnelEquipment chosen = Of(TunnelUse.Metro, 80f, new TunnelWish { PortalStart = TunnelPortalKind.Arch }).Equipment;
            Assert.That(chosen.PortalStart, Is.EqualTo(TunnelPortalKind.Arch));
            Assert.That(chosen.PortalEnd, Is.EqualTo(e.PortalEnd));
            Assert.That(chosen.PortalsCents, Is.Not.EqualTo(e.PortalsCents));
            Assert.That(Of(TunnelUse.Metro, 80f, new TunnelWish { PortalEnd = TunnelPortalKind.VentedHood }).Equipment.Problem, Is.Not.Null, "a metro has no hood");

            TunnelEquipment joined = Of(TunnelUse.Metro, 80f, joined: true).Equipment;
            Assert.That(joined.PortalEnd, Is.EqualTo(TunnelPortalKind.Auto), "it goes on underground");
            Assert.That(joined.Portals, Is.EqualTo(1));
            Assert.That(joined.PortalsCents, Is.LessThan(e.PortalsCents));

            Assert.That(Of(TunnelUse.LightRail, 50f, new TunnelWish { InStreetEnd = true }).Equipment.PortalEnd, Is.EqualTo(TunnelPortalKind.StreetRamp));
        }

        [Test]
        public void APlayersHoodReplacesTheOneTrainsNeed()
        {
            var site = new PortalSite { Use = TunnelUse.HighSpeed, SpeedKmh = 300f, FreeArea = 55f, Length = 5000f };
            Assert.That(TunnelPortals.Choose(site, TunnelPortalKind.Auto, 0f, out TunnelPortalKind kind, out float hood));
            float needed = hood;
            Assert.That((kind, hood > 20f), Is.EqualTo((TunnelPortalKind.Hood, true)));
            Assert.That(TunnelPortals.Choose(site, TunnelPortalKind.Headwall, 0f, out kind, out hood));
            Assert.That((kind, hood), Is.EqualTo((TunnelPortalKind.Headwall, 0f)), "trains slow down instead");
            Assert.That(TunnelPortals.Choose(site, TunnelPortalKind.Hood, 90f, out kind, out hood));
            Assert.That((kind, hood), Is.EqualTo((TunnelPortalKind.VentedHood, 90f)), "a long one is vented");
            Assert.That(TunnelPortals.Choose(site, TunnelPortalKind.StreetRamp, 0f, out kind, out hood), Is.False);
            Assert.That((kind, hood), Is.EqualTo((TunnelPortalKind.Hood, needed)));
        }

        [Test]
        public void DuctsAndCoolingArePricedByTheMetre()
        {
            TunnelDesign plain = Design(20_000f, 80f, Rails(RailKind.HighSpeed, 20_000f), DigClass.SoftRock, DigMethod.TunnelBoring, true, use: TunnelUse.HighSpeed);
            TunnelDesign fitted = Design(20_000f, 80f, Rails(RailKind.HighSpeed, 20_000f), DigClass.SoftRock, DigMethod.TunnelBoring, true,
                new TunnelWish { Fittings = TunnelFittings.ReliefDucts | TunnelFittings.Cooling }, use: TunnelUse.HighSpeed);
            Assert.That(fitted.CostCents - plain.CostCents, Is.EqualTo(20_000L * (Rules.ReliefDuctPerMetreCents + Rules.CoolingPerMetreCents)).Within(100_000));
            Assert.That(fitted.Equipment.Fittings, Is.EqualTo(TunnelFittings.ReliefDucts | TunnelFittings.Cooling));
            Assert.That(Design(3_000f, 60f, Roads(4, 3_000f), DigClass.HardRock, null, false, new TunnelWish { Fittings = TunnelFittings.Cooling }).Problem, Is.Not.Null);
        }
    }
}
