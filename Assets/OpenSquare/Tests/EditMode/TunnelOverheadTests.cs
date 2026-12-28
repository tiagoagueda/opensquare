using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The overhead line fixed to a tunnel's roof (#1757): the design the game picks, the room each needs by voltage, the
    /// bore dug for it, the speed it allows, a tunnel from before the choice, and where the supports stand.
    /// </summary>
    public class TunnelOverheadTests
    {
        static readonly TunnelRules Rules = new TunnelRules();
        static readonly RailRules Rail = RailRules.Default();

        static readonly TunnelShape[] Shapes = { TunnelShape.Circular, TunnelShape.Horseshoe, TunnelShape.Box };
        static readonly TunnelLayout[] Layouts = { TunnelLayout.SingleBore, TunnelLayout.TwinBore };

        static OverheadLine Line(RailKind kind, int volts, float kmh)
        {
            RailKindRules k = Rail.Kind(kind);
            return new OverheadLine
            {
                Wired = true, Light = kind == RailKind.LightRail, Volts = volts, Kmh = kmh,
                Clearance = k.Clearance, OverheadClearance = k.OverheadClearance, ContactWire = k.ContactWireHeight,
            };
        }

        static OverheadLine MainLine(float kmh = 160f, int volts = 25_000) => Line(RailKind.Heavy, volts, kmh);

        static OverheadLine Street() => new OverheadLine { Wired = true, Street = true, Kmh = 50f };

        static TunnelSection Bores(RailKind kind, int volts, TunnelOverhead design, TunnelShape shape = TunnelShape.Box, TunnelLayout layout = TunnelLayout.SingleBore) =>
            TunnelProfiles.Rail(kind, 2, Electrification.Overhead, 0, shape, layout, 2000f, DigClass.Soil, Rail, Rules, design, volts);

        // ---- the game's pick ------------------------------------------------------

        [Test]
        public void TheGamePicksByWiresAndSpeed()
        {
            Assert.That(TunnelOverheads.Pick(default, Rules), Is.EqualTo(TunnelOverhead.Unchosen), "no wires, no design");
            Assert.That(TunnelOverheads.Pick(Street(), Rules), Is.EqualTo(TunnelOverhead.SingleWire), "a street's tram or trolleybus wires");
            Assert.That(TunnelOverheads.Pick(Line(RailKind.LightRail, 750, 80f), Rules), Is.EqualTo(TunnelOverhead.SingleWire), "tram track of its own");
            Assert.That(TunnelOverheads.Pick(MainLine(160f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail));
            Assert.That(TunnelOverheads.Pick(MainLine(250f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail), "up to its limit");
            Assert.That(TunnelOverheads.Pick(MainLine(300f), Rules), Is.EqualTo(TunnelOverhead.Catenary), "faster than a conductor rail allows");
            Assert.That(TunnelOverheads.Pick(Line(RailKind.Metro, 1_500, 90f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail));
        }

        [Test]
        public void ThePlayersChoiceIsBuiltWhereTheLineCanHaveIt()
        {
            Assert.That(default(TunnelWish).Overhead, Is.EqualTo(TunnelOverhead.Unchosen), "left to the game unless the player says otherwise");
            Assert.That(TunnelOverheads.Built(TunnelOverhead.Unchosen, MainLine(300f), Rules), Is.EqualTo(TunnelOverhead.Catenary));
            Assert.That(TunnelOverheads.Built(TunnelOverhead.ConductorRail, MainLine(300f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail), "allowed, with its speed limit");
            Assert.That(TunnelOverheads.Built(TunnelOverhead.Catenary, MainLine(120f), Rules), Is.EqualTo(TunnelOverhead.Catenary));
            Assert.That(TunnelOverheads.Built(TunnelOverhead.SingleWire, MainLine(120f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail), "25 kV is no single wire's voltage");
            Assert.That(TunnelOverheads.Built(TunnelOverhead.SingleWire, MainLine(120f, 1_500), Rules), Is.EqualTo(TunnelOverhead.SingleWire));
            Assert.That(TunnelOverheads.Built(TunnelOverhead.ConductorRail, Line(RailKind.LightRail, 750, 80f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail));
            Assert.That(TunnelOverheads.Built(TunnelOverhead.Catenary, Street(), Rules), Is.EqualTo(TunnelOverhead.SingleWire), "a street's wires are single wires");
            Assert.That(TunnelOverheads.Built(TunnelOverhead.Catenary, default, Rules), Is.EqualTo(TunnelOverhead.Unchosen), "nothing to fix without wires");

            Assert.That(TunnelOverheads.Problem(TunnelOverhead.Catenary, default, Rules), Does.Contain("no overhead wires"));
            Assert.That(TunnelOverheads.Problem(TunnelOverhead.ConductorRail, Street(), Rules), Does.Contain("street"));
            Assert.That(TunnelOverheads.Problem(TunnelOverhead.SingleWire, MainLine(), Rules), Does.Contain("low voltages"));
            Assert.That(TunnelOverheads.Problem(TunnelOverhead.SingleWire, MainLine(160f, 0), Rules), Is.Not.Null, "an unknown voltage counts as the highest");
            Assert.That(TunnelOverheads.Problem(TunnelOverhead.Unchosen, default, Rules), Is.Null);
        }

        // ---- room above the wire ------------------------------------------------------

        [Test]
        public void LinesAreGroupedByVoltage()
        {
            TunnelOverheadRules o = Rules.Overhead;
            Assert.That(o.Group(PowerSystem.Dc600V.Volts), Is.EqualTo(0));
            Assert.That(o.Group(PowerSystem.Dc750V.Volts), Is.EqualTo(0));
            Assert.That(o.Group(PowerSystem.Dc1500V.Volts), Is.EqualTo(0));
            Assert.That(o.Group(PowerSystem.Dc3kV.Volts), Is.EqualTo(1));
            Assert.That(o.Group(PowerSystem.Ac15kV16Hz7.Volts), Is.EqualTo(2));
            Assert.That(o.Group(PowerSystem.Ac25kV50Hz.Volts), Is.EqualTo(3));
            Assert.That(o.Group(50_000), Is.EqualTo(3));
            Assert.That(o.Group(0), Is.EqualTo(3), "not known: the most room");
        }

        [Test]
        public void TheRoomAboveTheWireGrowsWithTheVoltage()
        {
            int[] volts = { 1_500, 3_000, 15_000, 25_000 };
            float[] rail = { 0.30f, 0.35f, 0.42f, 0.50f }, catenary = { 1.00f, 1.05f, 1.10f, 1.20f };
            for (int i = 0; i < volts.Length; i++)
            {
                Assert.That(TunnelOverheads.Room(TunnelOverhead.ConductorRail, volts[i], Rules), Is.EqualTo(rail[i]).Within(1e-5f), volts[i] + " V");
                Assert.That(TunnelOverheads.Room(TunnelOverhead.Catenary, volts[i], Rules), Is.EqualTo(catenary[i]).Within(1e-5f), volts[i] + " V");
                Assert.That(TunnelOverheads.Room(TunnelOverhead.SingleWire, volts[i], Rules), Is.EqualTo(0.25f).Within(1e-5f));
            }

            Assert.That(TunnelOverheads.Room(TunnelOverhead.Unchosen, 25_000, Rules), Is.Zero);
            Assert.That(TunnelOverheads.Rise(TunnelOverhead.ConductorRail, Rules), Is.EqualTo(0.11f).Within(1e-5f), "the bar");
            Assert.That(TunnelOverheads.Rise(TunnelOverhead.Catenary, Rules), Is.EqualTo(0.75f).Within(1e-5f), "up to the carrying wire");
            Assert.That(TunnelOverheads.Rise(TunnelOverhead.SingleWire, Rules), Is.Zero);
            foreach (TunnelOverhead design in TunnelOverheads.All)
            {
                Assert.That(TunnelOverheads.Rise(design, Rules), Is.LessThan(TunnelOverheads.Room(design, 600, Rules)), design + ": what holds the wire stays under the roof");
            }
        }

        [Test]
        public void TheWireRunsLowerInATunnel()
        {
            Assert.That(TunnelOverheads.WireHeight(MainLine(), Rules), Is.EqualTo(5.1f).Within(1e-5f), "5.5 m in the open");
            Assert.That(TunnelOverheads.WireHeight(Line(RailKind.Metro, 750, 90f), Rules), Is.EqualTo(3.9f).Within(1e-5f));
            Assert.That(TunnelOverheads.Need(TunnelOverhead.ConductorRail, MainLine(), Rules), Is.EqualTo(5.6f).Within(1e-4f));
            Assert.That(TunnelOverheads.Need(TunnelOverhead.Catenary, MainLine(), Rules), Is.EqualTo(6.3f).Within(1e-4f));
            Assert.That(TunnelOverheads.Need(TunnelOverhead.Catenary, Line(RailKind.HighSpeed, 25_000, 300f), Rules), Is.EqualTo(6.1f).Within(1e-4f));
        }

        // ---- the bore ----------------------------------------------------------------

        [Test]
        public void AConductorRailKeepsTheBoreOfEveryRailwayTheGameHas()
        {
            int checkedPresets = 0;
            foreach (string id in RailPresets.Ids)
            {
                RailCrossSection rail = RailPresets.Get(id);
                if (rail == null || rail.Electrification != Electrification.Overhead) continue;
                checkedPresets++;
                OverheadLine line = TunnelOverheads.Line(rail, 0f, RailRules.Current);
                Assert.That(line.Wired, Is.True, id);
                Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, line, Rules), Is.EqualTo(TunnelOverheads.ClearHeight(TunnelOverhead.Unchosen, line, Rules)), id);
                foreach (TunnelShape shape in Shapes)
                {
                    foreach (TunnelLayout layout in Layouts)
                    {
                        TunnelSection before = TunnelProfiles.Rail(rail, shape, layout, 2000f, DigClass.Soil, RailRules.Current, Rules);
                        TunnelSection with = TunnelProfiles.Rail(rail, shape, layout, 2000f, DigClass.Soil, RailRules.Current, Rules, TunnelOverhead.ConductorRail);
                        Assert.That(with, Is.EqualTo(before), id + " " + shape + " " + layout + ": the same bore, so the same price");
                        if (!TunnelOverheads.Allowed(TunnelOverhead.SingleWire, line, Rules)) continue;
                        Assert.That(TunnelProfiles.Rail(rail, shape, layout, 2000f, DigClass.Soil, RailRules.Current, Rules, TunnelOverhead.SingleWire), Is.EqualTo(before), id + " single wire");
                    }
                }
            }

            Assert.That(checkedPresets, Is.GreaterThan(5), "the game's railways with overhead wires");
        }

        [Test]
        public void TunnelCatenaryDigsATallerBore()
        {
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.Unchosen, MainLine(), Rules), Is.EqualTo(5.6f).Within(1e-5f), "as tunnels were dug");
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, MainLine(), Rules), Is.EqualTo(5.6f).Within(1e-5f));
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.Catenary, MainLine(), Rules), Is.EqualTo(6.3f).Within(1e-4f), "0.7 m taller at 25 kV");
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.Catenary, MainLine(160f, 1_500), Rules), Is.EqualTo(6.1f).Within(1e-4f), "less room at 1.5 kV");
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.Catenary, default, Rules), Is.Zero, "nothing without wires");

            foreach (RailKind kind in new[] { RailKind.Commuter, RailKind.Heavy, RailKind.HighSpeed })
            {
                TunnelSection rail = Bores(kind, 25_000, TunnelOverhead.ConductorRail), catenary = Bores(kind, 25_000, TunnelOverhead.Catenary);
                if (kind != RailKind.HighSpeed)
                {
                    // A high-speed line's box is already taller than its wires need, for the air its trains push.
                    Assert.That(catenary.InnerHeight, Is.GreaterThan(rail.InnerHeight + 0.2f), kind + ": a box is as tall as what runs in it");
                    Assert.That(catenary.OuterHeight * catenary.OuterWidth, Is.GreaterThan(rail.OuterHeight * rail.OuterWidth), kind + ": more to dig, so dearer");
                }

                foreach (TunnelShape shape in Shapes)
                {
                    TunnelSection a = Bores(kind, 25_000, TunnelOverhead.ConductorRail, shape), b = Bores(kind, 25_000, TunnelOverhead.Catenary, shape);
                    Assert.That(b.InnerHeight, Is.GreaterThanOrEqualTo(a.InnerHeight), kind + " " + shape);
                    Assert.That(b.InnerWidth, Is.GreaterThanOrEqualTo(a.InnerWidth), kind + " " + shape);
                    Assert.That(b.OuterHeight * b.OuterWidth, Is.GreaterThanOrEqualTo(a.OuterHeight * a.OuterWidth), kind + " " + shape + ": never less to dig");
                    Assert.That(b.FreeArea, Is.GreaterThanOrEqualTo(a.FreeArea - 0.5f), kind + " " + shape + ": the air keeps its room");
                }
            }

            // A line without wires is not touched by any of it.
            TunnelSection diesel = TunnelProfiles.Rail(RailKind.Heavy, 2, Electrification.None, 0, TunnelShape.Box, TunnelLayout.SingleBore, 2000f, DigClass.Soil, Rail, Rules);
            Assert.That(TunnelProfiles.Rail(RailKind.Heavy, 2, Electrification.None, 0, TunnelShape.Box, TunnelLayout.SingleBore, 2000f, DigClass.Soil, Rail, Rules,
                TunnelOverhead.Catenary, 25_000), Is.EqualTo(diesel));
        }

        [Test]
        public void ABuiltBoreTakesOnlyWhatFitsUnderItsRoof()
        {
            OverheadLine line = MainLine(300f);
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.Catenary, TunnelOverhead.ConductorRail, line, Rules), Is.False, "0.7 m short");
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.Catenary, TunnelOverhead.Unchosen, line, Rules), Is.False, "an older tunnel was not dug for it either");
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.Catenary, TunnelOverhead.Catenary, line, Rules), Is.True);
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, line, Rules), Is.True, "a taller bore takes the lower design");
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.ConductorRail, TunnelOverhead.Unchosen, line, Rules), Is.True, "an older tunnel takes a conductor rail");
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, line, Rules), Is.True);
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.SingleWire, TunnelOverhead.ConductorRail, Line(RailKind.Metro, 750, 90f), Rules), Is.True);
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.Catenary, TunnelOverhead.Unchosen, Street(), Rules), Is.True, "a street's tunnel is sized as a road's");

            // With rules that give the bar more room than the old bores have, an older tunnel no longer takes it.
            TunnelRules roomy = Rules.Clone();
            Assert.That(roomy.Overhead.Set("rail_room_4", 0.9), Is.True);
            Assert.That(TunnelOverheads.Fits(TunnelOverhead.ConductorRail, TunnelOverhead.Unchosen, line, roomy), Is.False);
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, line, roomy), Is.EqualTo(TunnelOverheads.Need(TunnelOverhead.ConductorRail, line, roomy)));
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.Unchosen, line, roomy), Is.EqualTo(TunnelOverheads.ClearHeight(TunnelOverhead.Unchosen, line, Rules)), "as it was dug");
        }

        // ---- speed and supports --------------------------------------------------------

        [Test]
        public void AConductorRailAndASingleWireHoldTrainsBack()
        {
            Assert.That(TunnelOverheads.SpeedLimitKmh(TunnelOverhead.ConductorRail, Rules), Is.EqualTo(250f));
            Assert.That(TunnelOverheads.SpeedLimitKmh(TunnelOverhead.SingleWire, Rules), Is.EqualTo(100f));
            Assert.That(TunnelOverheads.SpeedLimitKmh(TunnelOverhead.Catenary, Rules), Is.Zero, "none");
            Assert.That(TunnelOverheads.SpeedLimitKmh(TunnelOverhead.Unchosen, Rules), Is.Zero);

            Assert.That(TunnelOverheads.Slows(TunnelOverhead.ConductorRail, 300f, Rules), Is.EqualTo(250f), "the tool warns of this");
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.ConductorRail, 250f, Rules), Is.Zero);
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.ConductorRail, 160f, Rules), Is.Zero);
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.Catenary, 350f, Rules), Is.Zero);
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.SingleWire, 120f, Rules), Is.EqualTo(100f));
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.Unchosen, 300f, Rules), Is.Zero, "a tunnel from an older save keeps its speed");
        }

        [Test]
        public void SupportsStandAsFarApartAsTheDesignAllows()
        {
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.ConductorRail, 120f, Rules), Is.EqualTo(10f));
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.ConductorRail, 160f, Rules), Is.EqualTo(10f));
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.ConductorRail, 200f, Rules), Is.EqualTo(8f), "closer under fast trains");
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.Catenary, 300f, Rules), Is.EqualTo(40f));
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.SingleWire, 50f, Rules), Is.EqualTo(12f));
        }

        // ---- saved cities ------------------------------------------------------------

        [Test]
        public void ATunnelFromBeforeTheChoiceIsDrawnWithWhatFitsAndKeepsItsBore()
        {
            Assert.That((TunnelOverhead)0, Is.EqualTo(TunnelOverhead.Unchosen), "what a saved tunnel without the field reads as");
            Assert.That(TunnelOverheads.Drawn(TunnelOverhead.Unchosen, MainLine(160f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail));
            Assert.That(TunnelOverheads.Drawn(TunnelOverhead.Unchosen, MainLine(300f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail), "never catenary: the bore was not dug for it");
            Assert.That(TunnelOverheads.Drawn(TunnelOverhead.Unchosen, Line(RailKind.LightRail, 750, 80f), Rules), Is.EqualTo(TunnelOverhead.SingleWire));
            Assert.That(TunnelOverheads.Drawn(TunnelOverhead.Unchosen, Street(), Rules), Is.EqualTo(TunnelOverhead.SingleWire));
            Assert.That(TunnelOverheads.Drawn(TunnelOverhead.Unchosen, default, Rules), Is.EqualTo(TunnelOverhead.Unchosen), "nothing without wires");
            Assert.That(TunnelOverheads.Drawn(TunnelOverhead.Catenary, MainLine(160f), Rules), Is.EqualTo(TunnelOverhead.Catenary), "what was built");

            // The bore as tunnels were dug: the open line's height less the reduction, never less than the trains need.
            foreach (RailKind kind in new[] { RailKind.LightRail, RailKind.Metro, RailKind.Commuter, RailKind.Heavy, RailKind.HighSpeed, RailKind.Rack })
            {
                RailKindRules k = Rail.Kind(kind);
                float before = System.Math.Max(k.Clearance, k.OverheadClearance - Rules.OverheadReductionInTunnel);
                Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.Unchosen, Line(kind, 25_000, 100f), Rules), Is.EqualTo(before), kind.ToString());
                Assert.That(Bores(kind, 25_000, TunnelOverhead.Unchosen), Is.EqualTo(
                    TunnelProfiles.Rail(kind, 2, Electrification.Overhead, 0, TunnelShape.Box, TunnelLayout.SingleBore, 2000f, DigClass.Soil, Rail, Rules)), kind.ToString());
            }
        }

        [Test]
        public void TheWishIsKeptWithARoadAskedOfTheState()
        {
            var wish = new TunnelWish { Form = TunnelForm.ServiceBore, NoSidewalks = true, HoodStart = 40f, Overhead = TunnelOverhead.Catenary };
            byte[] bytes = Bytes(wish);
            TunnelWish back = TunnelWish.Read(new BinaryReader(new MemoryStream(bytes)));
            Assert.That(back.Same(wish), Is.True);
            Assert.That(back.Overhead, Is.EqualTo(TunnelOverhead.Catenary));
            Assert.That(wish.Same(new TunnelWish { Form = TunnelForm.ServiceBore, NoSidewalks = true, HoodStart = 40f }), Is.False, "another design is another wish");

            // Written before the choice (layout 2): the game picks.
            var older = new byte[bytes.Length - 4];   // without the overhead line, and the ways to the mouths and the ramps of layout 4 (#1763)
            System.Array.Copy(bytes, older, older.Length);
            older[0] = 2;
            TunnelWish old = TunnelWish.Read(new BinaryReader(new MemoryStream(older)));
            Assert.That(old.Overhead, Is.EqualTo(TunnelOverhead.Unchosen));
            Assert.That(old.NoSidewalks, Is.True);
            Assert.That(old.Form, Is.EqualTo(TunnelForm.ServiceBore));

            // A design this game does not know: the game picks.
            bytes[bytes.Length - 4] = 200;
            Assert.That(TunnelWish.Read(new BinaryReader(new MemoryStream(bytes))).Overhead, Is.EqualTo(TunnelOverhead.Unchosen));
        }

        static byte[] Bytes(TunnelWish wish)
        {
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream)) wish.Write(writer);
            return stream.ToArray();
        }

        // ---- the rules -----------------------------------------------------------------

        [Test]
        public void EveryNumberIsTheRulesetsToChange()
        {
            TunnelRules mine = Rules.Clone();
            foreach (string key in TunnelOverheadRules.Keys) Assert.That(mine.Overhead.Get(key), Is.GreaterThanOrEqualTo(0.0), key);
            Assert.That(mine.Overhead.Set("rail_speed_limit", 200), Is.True);
            Assert.That(TunnelOverheads.Pick(MainLine(220f), mine), Is.EqualTo(TunnelOverhead.Catenary));
            Assert.That(TunnelOverheads.Pick(MainLine(220f), Rules), Is.EqualTo(TunnelOverhead.ConductorRail), "the game's own rules are not touched");
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.ConductorRail, 220f, mine), Is.EqualTo(200f));
            Assert.That(mine.Overhead.Set("rail_speed_limit", 0), Is.True);
            Assert.That(TunnelOverheads.Pick(MainLine(350f), mine), Is.EqualTo(TunnelOverhead.ConductorRail), "0: no limit");
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.ConductorRail, 350f, mine), Is.Zero);

            Assert.That(mine.Overhead.Set("catenary_height", 1.4), Is.True);
            Assert.That(TunnelOverheads.Room(TunnelOverhead.Catenary, 25_000, mine), Is.EqualTo(1.85f).Within(1e-5f));
            Assert.That(mine.Overhead.Set("volts_1", 1_000), Is.True);
            Assert.That(mine.Overhead.Group(1_500), Is.EqualTo(1));
            Assert.That(mine.Overhead.Set("wire_max_volts", 3_000), Is.True);
            Assert.That(TunnelOverheads.Allowed(TunnelOverhead.SingleWire, MainLine(100f, 3_000), mine), Is.True);
            Assert.That(TunnelOverheads.Allowed(TunnelOverhead.SingleWire, MainLine(100f, 3_000), Rules), Is.False);
            Assert.That(mine.Overhead.Set("rail_spacing", 12), Is.True);
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.ConductorRail, 100f, mine), Is.EqualTo(12f));

            Assert.That(mine.Overhead.Set("nonsense", 1), Is.False);
            Assert.That(mine.Overhead.Set("wire_room", -1), Is.False);
            Assert.That(mine.Overhead.Set("wire_room", double.NaN), Is.False);

            // The reduction is the ruleset's too: with none the wire stays at its open height and the bore follows.
            mine = Rules.Clone();
            mine.OverheadReductionInTunnel = 0f;
            Assert.That(TunnelOverheads.WireHeight(MainLine(), mine), Is.EqualTo(5.5f).Within(1e-5f));
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, MainLine(), mine), Is.EqualTo(6.0f).Within(1e-4f));
        }

        [Test]
        public void FittingAStandingTunnelIsPricedByItsTrackAndTakesDaysByItsLength()
        {
            Assert.That(TunnelOverheads.RefitCents(TunnelOverhead.ConductorRail, 2_000.0, Rules), Is.EqualTo(100_000_000L), "EUR 500 a metre of track");
            Assert.That(TunnelOverheads.RefitCents(TunnelOverhead.Catenary, 2_000.0, Rules), Is.EqualTo(80_000_000L));
            Assert.That(TunnelOverheads.RefitCents(TunnelOverhead.SingleWire, 1_000.0, Rules), Is.EqualTo(20_000_000L));
            Assert.That(TunnelOverheads.RefitCents(TunnelOverhead.Unchosen, 1_000.0, Rules), Is.Zero);
            Assert.That(TunnelOverheads.RefitDays(1_000.0, Rules), Is.EqualTo(7), "150 m a day");
            Assert.That(TunnelOverheads.RefitDays(100.0, Rules), Is.EqualTo(1), "a day at least");
            Assert.That(TunnelOverheads.RefitDays(0.0, Rules), Is.Zero);
            TunnelRules atOnce = Rules.Clone();
            atOnce.Overhead.Set("metres_per_day", 0);
            Assert.That(TunnelOverheads.RefitDays(1_000.0, atOnce), Is.Zero);
        }

        // ---- where the supports stand --------------------------------------------------

        [Test]
        public void SupportsInATunnelStandAtItsOwnSpacingAndTheOpenLinesKeepClearOfItsMouths()
        {
            var open = new List<float>();
            for (float s = 0f; s <= 550f; s += 55f) open.Add(s);
            List<float> stations = TunnelOverheads.Stations(open, new[] { (203f, 303f, 10f) }, 550f, false, 30f);

            Assert.That(stations, Is.Ordered);
            Assert.That(stations, Has.Member(203f).And.Member(303f), "one at each mouth");
            Assert.That(stations, Has.Member(173f).And.Member(333f), "the open line's last before a mouth, where its wires start down");
            for (float s = 203f; s <= 303f; s += 10f) Assert.That(stations.Exists(x => System.Math.Abs(x - s) < 1e-3f), Is.True, s + " m");
            Assert.That(stations.Exists(x => x > 173f && x < 203f || x > 303f && x < 333f), Is.False, "none between");
            Assert.That(stations, Has.No.Member(220f).And.Not.Member(275f), "the open line's masts do not stand in the tunnel");
            Assert.That(stations, Has.Member(0f).And.Member(550f).And.Member(55f).And.Member(110f).And.Member(165f).And.Member(385f), "the rest of the line as it was");
            Assert.That(stations, Has.No.Member(330f), "too near the one put up after the mouth");
            for (int i = 1; i < stations.Count; i++) Assert.That(stations[i] - stations[i - 1], Is.GreaterThanOrEqualTo(0.5f).And.LessThanOrEqualTo(61f));
        }

        [Test]
        public void ALineThatStartsOrEndsInATunnelKeepsItsEnds()
        {
            List<float> open = new List<float> { 0f, 55f, 110f, 165f, 220f };
            List<float> stations = TunnelOverheads.Stations(open, new[] { (0f, 96f, 40f), (210f, 220f, 40f) }, 220f, false, 30f);
            Assert.That(stations[0], Is.Zero);
            Assert.That(stations[stations.Count - 1], Is.EqualTo(220f));
            Assert.That(stations, Has.Member(48f).And.Member(96f), "two spans of 48 m for 40 m asked");
            Assert.That(stations, Has.Member(126f).And.Member(180f).And.Member(210f));
            Assert.That(stations, Is.Unique);

            // Nothing to do without tunnels, and a loop does not get its start twice.
            Assert.That(TunnelOverheads.Stations(open, null, 220f, false, 30f), Is.EqualTo(open));
            List<float> loop = TunnelOverheads.Stations(new List<float> { 0f, 50f, 100f, 150f }, new[] { (150f, 200f, 10f) }, 200f, true, 30f);
            Assert.That(loop[0], Is.Zero);
            Assert.That(loop[loop.Count - 1], Is.LessThan(199.5f), "its last support is followed by its first");
            Assert.That(loop, Has.Member(190f));
        }

        // ---- a section's line ------------------------------------------------------------

        [Test]
        public void ASectionSaysWhatItsWiresAre()
        {
            CrossSection highSpeed = RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 2, Electrification.Overhead, RailRules.Current));
            OverheadLine line = TunnelOverheads.Line(highSpeed);
            Assert.That(line.Wired && !line.Street && !line.Light, Is.True);
            Assert.That(line.Volts, Is.EqualTo(RailSections.RailOf(highSpeed).Power.Volts));
            Assert.That(line.Kmh, Is.EqualTo(highSpeed.SpeedLimit * 3.6f).Within(1e-3f), "what the line is signed at");
            Assert.That(TunnelOverheads.Pick(line, Rules), Is.EqualTo(line.Kmh > 250.5f ? TunnelOverhead.Catenary : TunnelOverhead.ConductorRail));
            Assert.That(TunnelOverheads.Pick(TunnelOverheads.Line(highSpeed.WithSpeedLimit(200f / 3.6f)), Rules), Is.EqualTo(TunnelOverhead.ConductorRail), "signed slower");

            CrossSection diesel = RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.None, RailRules.Current));
            Assert.That(TunnelOverheads.Line(diesel).Wired, Is.False);
            Assert.That(TunnelOverheads.Line(RoadPresets.Get(RoadPresets.LocalStreet)).Wired, Is.False);
            Assert.That(TunnelOverheads.Line((CrossSection)null).Wired, Is.False);

            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet).Clone();
            street.Overhead |= OverheadWires.Trolleybus;
            OverheadLine wires = TunnelOverheads.Line(street);
            Assert.That(wires.Wired && wires.Street, Is.True);
            Assert.That(TunnelOverheads.Pick(wires, Rules), Is.EqualTo(TunnelOverhead.SingleWire));
        }

        [Test]
        public void EveryDesignHasAName()
        {
            var names = new HashSet<string>();
            foreach (TunnelOverhead design in System.Enum.GetValues(typeof(TunnelOverhead)))
            {
                Assert.That(names.Add(TunnelOverheads.Name(design)), Is.True, design.ToString());
            }

            Assert.That(TunnelOverheads.All, Has.Length.EqualTo(names.Count - 1), "every design but the game's pick");
        }

        // ---- findings of the review of PR #1752 ---------------------------------------

        static OverheadPart Part(OverheadLine line, TunnelOverhead fitted, TunnelOverhead bore, double metres = 1_000.0, int tracks = 2, bool onePiece = false) =>
            new OverheadPart { Line = line, Fitted = fitted, Bore = bore, Metres = metres, Tracks = tracks, OnePiece = onePiece };

        [Test]
        public void ATunnelOfTwoLinesJoinedBelowGroundIsFittedSegmentBySegment()
        {
            // A 300 km/h line dug for catenary, and a 160 km/h branch dug for a conductor rail, joined underground: one tunnel.
            OverheadLine fast = Line(RailKind.HighSpeed, 25_000, 300f), slow = MainLine();
            var to = new List<TunnelOverhead>();
            var parts = new List<OverheadPart>
            {
                Part(fast, TunnelOverhead.Catenary, TunnelOverhead.Catenary, 2_000.0), Part(slow, TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, 600.0),
            };

            // Down to the conductor rail: the branch has it, the fast line is billed.
            Assert.That(TunnelOverheads.Refit(parts, TunnelOverhead.ConductorRail, to, out long cents, out double metres, Rules), Is.Null);
            Assert.That(to, Is.EqualTo(new[] { TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail }));
            Assert.That(cents, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.ConductorRail, 4_000.0, Rules)), "the fast line's two tracks only");
            Assert.That(metres, Is.EqualTo(2_000.0));

            // And back to catenary: the fast line's bore is tall enough; the branch's is not, and it keeps its conductor rail.
            parts[0] = Part(fast, TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, 2_000.0);
            Assert.That(TunnelOverheads.Refit(parts, TunnelOverhead.Catenary, to, out cents, out metres, Rules), Is.Null, "the low branch does not hold the fast line back");
            Assert.That(to, Is.EqualTo(new[] { TunnelOverhead.Catenary, TunnelOverhead.ConductorRail }));
            Assert.That(cents, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.Catenary, 4_000.0, Rules)));
            Assert.That(metres, Is.EqualTo(2_000.0), "the days are for what is fitted");

            // Once it has it, nothing is left to do; the game's pick is each line's own.
            parts[0] = Part(fast, TunnelOverhead.Catenary, TunnelOverhead.Catenary, 2_000.0);
            Assert.That(TunnelOverheads.Refit(parts, TunnelOverhead.Catenary, to, out cents, out metres, Rules), Is.EqualTo(TunnelOverheads.Already));
            Assert.That((cents, metres), Is.EqualTo((0L, 0.0)));
            Assert.That(to, Is.EqualTo(new[] { TunnelOverhead.Catenary, TunnelOverhead.ConductorRail }));
            Assert.That(TunnelOverheads.Refit(parts, TunnelOverhead.Unchosen, to, out _, out _, Rules), Is.EqualTo(TunnelOverheads.Already));
            parts[0] = Part(fast, TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, 2_000.0);
            Assert.That(TunnelOverheads.Refit(parts, TunnelOverhead.Unchosen, to, out cents, out _, Rules), Is.Null);
            Assert.That(to, Is.EqualTo(new[] { TunnelOverhead.Catenary, TunnelOverhead.ConductorRail }));
            Assert.That(cents, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.Catenary, 4_000.0, Rules)));
        }

        [Test]
        public void WhereNoSegmentCanTakeADesignTheReasonIsSaid()
        {
            var to = new List<TunnelOverhead>();
            var low = new List<OverheadPart> { Part(MainLine(), TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail), Part(MainLine(), TunnelOverhead.ConductorRail, TunnelOverhead.Unchosen) };
            Assert.That(TunnelOverheads.Refit(low, TunnelOverhead.Catenary, to, out long cents, out double metres, Rules), Is.EqualTo(TunnelOverheads.TooLow));
            Assert.That((cents, metres), Is.EqualTo((0L, 0.0)));
            Assert.That(to, Is.EqualTo(new[] { TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail }), "nothing changes");
            Assert.That(TunnelOverheads.Refit(low, TunnelOverhead.SingleWire, to, out _, out _, Rules), Does.Contain("low voltages"));
            Assert.That(TunnelOverheads.Refit(low, TunnelOverhead.ConductorRail, to, out _, out _, Rules), Is.EqualTo(TunnelOverheads.Already));

            // An older save's tunnel in one piece with its approaches stays as it is; one split from them takes what it is drawn with for nothing.
            var old = new List<OverheadPart> { Part(MainLine(), TunnelOverhead.Unchosen, TunnelOverhead.Unchosen, onePiece: true) };
            Assert.That(TunnelOverheads.Refit(old, TunnelOverhead.ConductorRail, to, out _, out _, Rules), Is.EqualTo(TunnelOverheads.OnePiece));
            old[0] = Part(MainLine(), TunnelOverhead.Unchosen, TunnelOverhead.Unchosen);
            Assert.That(TunnelOverheads.Refit(old, TunnelOverhead.ConductorRail, to, out cents, out metres, Rules), Is.Null);
            Assert.That((cents, metres), Is.EqualTo((0L, 0.0)), "it is there already: no bill, no works");
            Assert.That(to, Is.EqualTo(new[] { TunnelOverhead.ConductorRail }));

            Assert.That(TunnelOverheads.Refit(new List<OverheadPart>(), TunnelOverhead.ConductorRail, to, out _, out _, Rules), Is.EqualTo(TunnelOverheads.NoWires));
            Assert.That(TunnelOverheads.Refit(null, TunnelOverhead.ConductorRail, null, out _, out _, Rules), Is.EqualTo(TunnelOverheads.NoWires));
        }

        [Test]
        public void ARoadWithTrolleybusWiresAloneHasNoTrainsToHoldBack()
        {
            // A fast road with trolleybus wires and no track: its single wire slows nothing, and the tool says nothing of trains.
            CrossSection road = RoadPresets.Get(RoadPresets.LocalStreet).WithSpeedLimit(110f / 3.6f);
            road.Overhead |= OverheadWires.Trolleybus;
            OverheadLine wires = TunnelOverheads.Line(road);
            Assert.That(wires.Wired && wires.Street, Is.True);
            Assert.That(wires.Kmh, Is.Zero, "nothing runs on track there");
            Assert.That(TunnelOverheads.Pick(wires, Rules), Is.EqualTo(TunnelOverhead.SingleWire));
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.SingleWire, wires.Kmh, Rules), Is.Zero);
            Assert.That(TunnelOverheads.Spacing(TunnelOverhead.SingleWire, wires.Kmh, Rules), Is.EqualTo(12f), "its hangers stand as far apart as ever");

            // A street's tram tracks are what its wire can hold back: the fastest of them.
            CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue);
            float fastest = 0f;
            for (int i = 0; i < avenue.Lanes.Count; i++)
            {
                if (avenue.Lanes[i].Type == LaneType.LightRail) fastest = System.Math.Max(fastest, avenue.LaneSpeedLimit(i) * 3.6f);
            }

            Assert.That(fastest, Is.GreaterThan(0f), "an avenue with tram tracks");
            OverheadLine tram = TunnelOverheads.Line(avenue);
            Assert.That(tram.Wired && tram.Street, Is.True);
            Assert.That(tram.Kmh, Is.EqualTo(fastest).Within(1e-3f));
            Assert.That(TunnelOverheads.Slows(TunnelOverhead.SingleWire, 120f, Rules), Is.EqualTo(100f), "a tram signed faster than a single wire allows is held to it");
        }

        [Test]
        public void WhatHangsInAWireFixedToTheRoofHangsAtTheWireThere()
        {
            // A metro's contact wire through a switch in its tunnel, 3.9 m above rails at y = 20 and lower under a low roof further on.
            var wire = new List<System.Numerics.Vector3>
            {
                new System.Numerics.Vector3(0f, 23.9f, 0f), new System.Numerics.Vector3(10f, 23.9f, 0f), new System.Numerics.Vector3(20f, 23.7f, 0f), new System.Numerics.Vector3(20f, 23.7f, 10f),
            };
            float At(float x, float z) => TunnelOverheads.HeightOnWire(wire, new System.Numerics.Vector3(x, 20f, z));
            Assert.That(At(5f, 0f), Is.EqualTo(23.9f).Within(1e-4f));
            Assert.That(At(5f, 0f) - 20f, Is.LessThan(4.2f), "under a metro bore's roof, not 5.5 m up");
            Assert.That(At(15f, 0.4f), Is.EqualTo(23.8f).Within(1e-4f), "between two supports, on the straight wire between them");
            Assert.That(At(21f, 6f), Is.EqualTo(23.7f).Within(1e-4f), "round the bend");
            Assert.That(At(-8f, 3f), Is.EqualTo(23.9f).Within(1e-4f), "before its first support: as there");
            Assert.That(At(20f, 30f), Is.EqualTo(23.7f).Within(1e-4f), "past its last");
            Assert.That(TunnelOverheads.HeightOnWire(new[] { new System.Numerics.Vector3(3f, 7f, 3f) }, default), Is.EqualTo(7f));
            Assert.That(TunnelOverheads.HeightOnWire(new System.Numerics.Vector3[0], default), Is.NaN);
            Assert.That(TunnelOverheads.HeightOnWire(null, default), Is.NaN);
        }
    }
}
