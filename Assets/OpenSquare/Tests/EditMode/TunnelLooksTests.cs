using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a look at the tunnels in a player found (#1757): the conductor rail shows over both tracks, the camera
    /// stays in a short tunnel it has just walked out of, a card's pictures wrap, a price of 0 says who pays, and the
    /// card shown over the map names a railway as its own card does. Unity-free.
    /// </summary>
    public class TunnelLooksTests
    {
        sealed class Bores : ITunnelBores
        {
            public readonly List<TunnelBore> List = new List<TunnelBore>();
            public uint BoresVersion { get; set; } = 1;
            public void AddBores(List<TunnelBore> into) => into.AddRange(List);
        }

        [TearDown]
        public void Forget() => TunnelBoreRegistry.Clear();

        // ---- The conductor rail over both tracks ------------------------------------------------

        static List<OverheadSpans.Face> Bar(Vector3 a, Vector3 b, bool ends = true)
        {
            var faces = new List<OverheadSpans.Face>();
            OverheadSpans.Bar(a, b, 0.045f, 0.06f, faces, ends);
            return faces;
        }

        [Test]
        public void AConductorRailShowsOverBothTracksFromBelowAndFromBothSides()
        {
            // Two tracks 4 m apart, the bar 5 m over each, drawn the way each track runs: one away, one back.
            List<OverheadSpans.Face> left = Bar(new Vector3(-2f, 5f, 0f), new Vector3(-2f, 5f, 50f));
            List<OverheadSpans.Face> right = Bar(new Vector3(2f, 5f, 50f), new Vector3(2f, 5f, 0f));
            var eyes = new (string where, Vector3 at)[]
            {
                ("between the tracks, at a person's height", new Vector3(0f, 1.6f, 10f)),
                ("between the tracks, level with the bars", new Vector3(0f, 5f, 10f)),
                ("under the roof, between the tracks", new Vector3(0f, 5.6f, 10f)),
                ("by the left wall", new Vector3(-4f, 1.6f, 10f)),
                ("by the right wall", new Vector3(4f, 1.6f, 10f)),
                ("under the left bar", new Vector3(-2f, 1.6f, 10f)),
                ("under the right bar", new Vector3(2f, 1.6f, 10f)),
            };
            foreach ((string where, Vector3 at) in eyes)
            {
                Assert.That(left.Exists(f => f.SeenFrom(at)), Is.True, "the left track's bar, seen from " + where);
                Assert.That(right.Exists(f => f.SeenFrom(at)), Is.True, "the right track's bar, seen from " + where);
            }

            // From between the tracks each bar shows its side towards the middle, and from below its underside.
            Assert.That(left.Exists(f => f.Normal.X > 0.9f) && left.Exists(f => f.Normal.X < -0.9f), Is.True, "a face to each side");
            Assert.That(right.Exists(f => f.Normal.X > 0.9f) && right.Exists(f => f.Normal.X < -0.9f), Is.True, "whichever way it is drawn");
            Assert.That(left.Exists(f => f.Normal.Y < -0.9f) && right.Exists(f => f.Normal.Y < -0.9f), Is.True, "and an underside");
        }

        [Test]
        public void EveryFaceOfABarFacesOutOfIt()
        {
            var ways = new (Vector3 a, Vector3 b)[]
            {
                (new Vector3(0f, 5f, 0f), new Vector3(0f, 5f, 40f)), (new Vector3(0f, 5f, 40f), new Vector3(0f, 5f, 0f)),
                (new Vector3(3f, 5f, 2f), new Vector3(30f, 6.2f, -14f)), (new Vector3(30f, 6.2f, -14f), new Vector3(3f, 5f, 2f)),
                (new Vector3(1f, 4f, 1f), new Vector3(1f, 6f, 1f)),   // upright: a hanger
            };
            foreach ((Vector3 a, Vector3 b) in ways)
            {
                List<OverheadSpans.Face> faces = Bar(a, b);
                Assert.That(faces.Count, Is.EqualTo(6), "four sides and two ends");
                Vector3 middle = (a + b) * 0.5f;
                foreach (OverheadSpans.Face f in faces)
                {
                    Assert.That(f.Normal.Length(), Is.EqualTo(1f).Within(1e-3f));
                    Assert.That(Vector3.Dot(f.Normal, f.Middle - middle), Is.GreaterThan(0f), "away from the bar's middle");
                    // Flat, with its corners in order round it: square to its own edges.
                    Assert.That(MathF.Abs(Vector3.Dot(f.Normal, f.B - f.A)) + MathF.Abs(Vector3.Dot(f.Normal, f.D - f.A)), Is.LessThan(1e-3f));
                    Assert.That(Vector3.Cross(f.B - f.A, f.D - f.A).Length(), Is.GreaterThan(1e-4f), "a face, not a line");
                }

                // Closed: the faces' directions cancel out.
                Vector3 sum = Vector3.Zero;
                foreach (OverheadSpans.Face f in faces) sum += f.Normal * Vector3.Cross(f.B - f.A, f.D - f.A).Length();
                Assert.That(sum.Length(), Is.LessThan(1e-3f));
                Assert.That(Bar(a, b, ends: false).Count, Is.EqualTo(4), "a wire that runs on has no ends");
            }

            Assert.That(Bar(new Vector3(1f, 2f, 3f), new Vector3(1f, 2f, 3f)), Is.Empty, "nothing for no length");
        }

        // ---- The camera just out of a short tunnel ------------------------------------------------

        /// <summary>A railway along z at height 0: a short tunnel from 0 to 49, an open cutting, the long tunnel from 72 on. Nine metres of hill over both.</summary>
        static float Ground(float x, float z) => (z > 0.5f && z < 48.5f) || (z > 72.5f && z < 504.5f) ? 9f : 0f;

        static TunnelBore Bore(float from, float to) => new TunnelBore
        {
            Path = new[] { new Vector3(0f, 0f, from), new Vector3(0f, 0f, to) },
            Outline = BoreOutline.Box(10f, 6.8f, -0.5f),
            Start = TunnelMouth.Opens(TunnelPortalKind.Headwall),
            End = TunnelMouth.Opens(TunnelPortalKind.Headwall),
        };

        [Test]
        public void StoppedJustOutOfAShortTunnelTheCameraStaysInItAndGoesOnIntoTheNext()
        {
            TunnelBore near = Bore(0f, 49f), far = Bore(72f, 505f);
            var source = new Bores();
            source.List.Add(near);
            source.List.Add(far);
            TunnelBoreRegistry.Register(source);
            TunnelBoreRegistry.Refresh();

            // Walked in at the first mouth and on through the short tunnel: out by its far mouth, 2.5 m into the cutting.
            Assert.IsTrue(TunnelCamera.Enters(new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f), new Vector3(0f, 4f, -25f), 30f, out TunnelBore bore, out Vector3 at));
            Assert.AreSame(near, bore);
            var focus = new Vector3(0f, 0f, 51.5f);
            TunnelCamera.Move(ref bore, at, focus);
            Assert.IsNull(bore, "what it looks at is in the open cutting");

            // The camera wants to stand 30 m behind and 24 degrees up, which is in the hill over the tunnel it left:
            // it comes back in by the mouth and stops under the roof.
            double pitch = 24.4 * Math.PI / 180.0;
            Vector3 wanted = focus + new Vector3(0f, (float)(30.0 * Math.Sin(pitch)), -(float)(30.0 * Math.Cos(pitch)));
            Assert.That(wanted.Y, Is.GreaterThan(Ground(wanted.X, wanted.Z)), "its own place is over the hill");
            float reach = TunnelCamera.Reach(focus, wanted, Ground, out bool inBore);
            Vector3 eye = Vector3.Lerp(focus, wanted, reach);
            Assert.That(reach, Is.InRange(0.3f, 0.6f), "it cannot get there");
            Assert.IsTrue(inBore, "it is in the tunnel still");
            Assert.That(eye.Z, Is.LessThan(49f));
            Assert.That(eye.Y, Is.LessThan(6.3f));

            // So it stays in the tunnel's view, however long it stands there; it used to jump onto the hill after four seconds.
            Assert.IsTrue(TunnelCamera.Stays(focusInside: false, cameraInside: inBore, within: true, near: true, secondsOut: 600f));
            Assert.IsTrue(TunnelCamera.Stays(false, false, true, true, TunnelCamera.GivesUpAfter - 0.5f), "with both outside, a few seconds more");
            Assert.IsFalse(TunnelCamera.Stays(false, false, true, true, TunnelCamera.GivesUpAfter + 0.5f), "then the view from above takes over");
            Assert.IsFalse(TunnelCamera.Stays(false, true, within: false, near: true, secondsOut: 0f), "never a way in from above");
            Assert.IsFalse(TunnelCamera.Stays(false, true, true, near: false, secondsOut: 0f), "nor from far away");
            Assert.IsTrue(TunnelCamera.Stays(true, false, false, false, 600f), "what it looks at is in a bore");

            // From there the walk goes on into the long tunnel 20 m ahead. From the hill, lifted to see over the
            // portal, it did not: the camera was too high to go in.
            var ahead = new Vector3(0f, 0f, 73f);
            Assert.IsTrue(TunnelCamera.Enters(focus, ahead, eye, 30f, out TunnelBore next));
            Assert.AreSame(far, next);
            Assert.IsFalse(TunnelCamera.Enters(focus, ahead, new Vector3(0f, 33f, 24f), 30f, out _), "not from high on the hill");
        }

        // ---- The card ------------------------------------------------------------------------------

        static string Source(params string[] below)
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare", Path.Combine(below));
                    if (File.Exists(candidate)) return Regex.Replace(File.ReadAllText(candidate), @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
                }
            }

            Assert.Fail(Path.Combine(below) + " not found");
            return null;
        }

        [Test]
        public void TheFeaturesPicturesOfACardGoOnInASecondLine()
        {
            // A railway's Features page has a dozen pictures in one row: wider than the card, which then scrolled sideways.
            Assert.That(Source("UI", "Inspect", "PieceFeaturesPage.cs"), Does.Contain("\"os-piece-features\""), "the row of pictures has its class");
            Match rule = Regex.Match(Source("UI", "Resources", "OpenSquareUI", "Panels.uss"), @"(^|[\s,}])\.os-piece-features\s*\{([^}]*)\}");
            Assert.That(rule.Success, Is.True, "the class has a rule");
            Assert.That(rule.Groups[2].Value, Does.Match(@"flex-wrap\s*:\s*wrap"));
        }

        [Test]
        public void TheCardOverTheMapNamesAPieceAsItsOwnCardDoes()
        {
            // A railway with no street name was "Unnamed road" over the map and "Suburban railway" on its card.
            string hover = Source("UI", "Markers", "HoverCard.cs");
            Assert.That(hover, Does.Contain("RoadInspector.Unnamed(section)"), "the card's own name for a piece without one");
            Assert.That(hover, Does.Contain("RoadInspector.IconOf(section)"), "and its picture");
            Assert.That(hover, Does.Not.Contain("\"Unnamed road\""), "no name of its own");
        }

        // ---- A price of 0 ---------------------------------------------------------------------------

        [Test]
        public void TheStatesCableThroughATunnelIsSaidToBePaidByTheState()
        {
            (UtilityKind kind, ushort rating) = BoreLines.Module(BoreLine.Transmission);
            LineType cable = UtilityCatalog.ForModule(kind, rating);
            Assert.That(cable, Is.Not.Null);
            UtilityRules states = UtilityRules.Default(), towns = UtilityRules.Default();
            states.Set(new UtilityLayerRule { Layer = cable.Layer, Owner = UtilityOwner.State, MunicipalMayBuild = false });
            towns.Set(new UtilityLayerRule { Layer = cable.Layer, Owner = UtilityOwner.Municipal });

            Assert.IsTrue(BoreLines.StatePays(BoreLine.Transmission, asState: true, editor: false, states), "asked of the state: its own work");
            Assert.IsFalse(BoreLines.StatePays(BoreLine.Transmission, asState: false, editor: false, states), "not asked of the state");
            Assert.IsFalse(BoreLines.StatePays(BoreLine.Transmission, asState: true, editor: true, states), "the scenario editor bills nobody");
            Assert.IsFalse(BoreLines.StatePays(BoreLine.Transmission, asState: true, editor: false, towns), "where the grid is the town's, the town pays");
            Assert.IsFalse(BoreLines.StatePays(BoreLine.Water, asState: true, editor: false, states), "a water main is the tunnel owner's to pay");
            Assert.That(BoreLines.StatePaysNote, Is.EqualTo("The state pays for it."));
        }

        // ---- The contact wire and the tallest train ------------------------------------------------------

        static readonly TunnelRules Tunnels = new TunnelRules();
        static readonly RailRules Rails = RailRules.Default();

        /// <summary>A main line's wires at a voltage, in a tunnel whose bores are for a train so tall (0: none counted).</summary>
        static OverheadLine MainLine(int volts, float tallest = 0f)
        {
            RailKindRules k = Rails.Kind(RailKind.Heavy);
            return new OverheadLine
            {
                Wired = true, Volts = volts, Kmh = 160f, Tallest = tallest,
                Clearance = k.Clearance, OverheadClearance = k.OverheadClearance, ContactWire = k.ContactWireHeight,
            };
        }

        [Test]
        public void TheContactWireHangsClearOfTheTallestTrainTheBoreIsFor()
        {
            // It hung at 5.1 m on every main line: a 5.3 m broad-gauge train and a 5.6 m car shuttle would touch it.
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000), Tunnels), Is.EqualTo(5.1f).Within(1e-4f), "no train counted: the kind's wire, as before");
            Assert.That(TunnelOverheads.TallestTrain(RailKind.Heavy, RailRules.RussianGaugeMm, 0f, Rails), Is.EqualTo(5.3f).Within(1e-4f), "the loading gauge of 1520 mm");
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000, 5.3f), Tunnels), Is.EqualTo(5.57f).Within(1e-4f));
            Assert.That(TunnelOverheads.WireHeight(MainLine(3_000, 5.3f), Tunnels), Is.EqualTo(5.55f).Within(1e-4f), "Russia's least under 3 kV in a structure");

            // The Channel Tunnel: shuttles 5.6 m high, the wire 5.87 m above the rails.
            Assert.That(TunnelOverheads.TallestTrain(RailKind.Heavy, RailRules.StandardGaugeMm, 5.6f, Rails), Is.EqualTo(5.6f).Within(1e-4f));
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000, 5.6f), Tunnels), Is.EqualTo(5.87f).Within(1e-4f));

            // Iberian gauge's 5.2 m counts a raised pantograph: its trains are 4.7 m tall, and the usual wire is over them.
            float iberian = TunnelOverheads.TallestTrain(RailKind.Heavy, RailRules.IberianGaugeMm, 0f, Rails);
            Assert.That(iberian, Is.EqualTo(4.7f).Within(1e-4f));
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000, iberian), Tunnels), Is.EqualTo(5.1f).Within(1e-4f));
            TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, MainLine(25_000), iberian, out bool low, Tunnels);
            Assert.IsFalse(low, "no warning in an Iberian tunnel dug before");

            // Dual gauge: the taller of the two, whichever is the wider track.
            Assert.That(TunnelOverheads.TallestTrain(RailKind.Heavy, RailRules.IndianGaugeMm, 0f, Rails, RailRules.RussianGaugeMm), Is.EqualTo(5.3f).Within(1e-4f));
            Assert.That(TunnelOverheads.TallestTrain(RailKind.Heavy, RailRules.StandardGaugeMm, 0f, Rails, RailRules.IberianGaugeMm), Is.EqualTo(4.7f).Within(1e-4f));

            // Stacked containers, where the rules give standard gauge that loading gauge.
            RailRules stacked = RailRules.Default();
            stacked.SetLoadingGauges(new[] { new LoadingGauge { GaugeMm = RailRules.StandardGaugeMm, Width = 3.4, Height = 6.1 } });
            float tall = TunnelOverheads.TallestTrain(RailKind.Heavy, 0, 0f, stacked);
            Assert.That(tall, Is.EqualTo(6.1f).Within(1e-4f), "the kind's own gauge when none is given");
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000, tall), Tunnels), Is.EqualTo(6.37f).Within(1e-4f));

            // A low loading gauge does not bring the wire down, and lines with trains of their own count none.
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000, 4.7f), Tunnels), Is.EqualTo(5.1f).Within(1e-4f));
            Assert.That(TunnelOverheads.TallestTrain(RailKind.Heavy, RailRules.StandardGaugeMm, 0f, Rails), Is.EqualTo(0f), "standard gauge has no loading gauge of its own outside a region");
            foreach (RailKind own in new[] { RailKind.LightRail, RailKind.Metro, RailKind.Maglev, RailKind.VacuumTube })
            {
                Assert.That(TunnelOverheads.TallestTrain(own, RailRules.RussianGaugeMm, 5.6f, Rails), Is.EqualTo(0f), own.ToString());
            }

            Assert.That(TunnelOverheads.TallestTrain(RailKind.Rack, RailRules.RussianGaugeMm, 5.6f, Rails), Is.EqualTo(5.3f).Within(1e-4f), "a rack railway has no car shuttles");

            // The bore is tall enough for the wire, the design's room above it and so its supports, whatever the design.
            foreach (int volts in new[] { 1_500, 3_000, 15_000, 25_000 })
            {
                foreach (float tallest in new[] { 5.3f, 5.6f, 6.1f })
                {
                    OverheadLine line = MainLine(volts, tallest);
                    float wire = TunnelOverheads.WireHeight(line, Tunnels);
                    Assert.That(wire, Is.GreaterThanOrEqualTo(tallest + 0.25f - 1e-4f), "clear of the train");
                    foreach (TunnelOverhead design in new[] { TunnelOverhead.ConductorRail, TunnelOverhead.Catenary })
                    {
                        float clear = TunnelOverheads.ClearHeight(design, line, Tunnels);
                        Assert.That(clear, Is.GreaterThanOrEqualTo(wire + TunnelOverheads.Room(design, volts, Tunnels) - 1e-4f), design + " at " + volts + " V over " + tallest);
                        Assert.That(clear, Is.GreaterThan(TunnelOverheads.ClearHeight(design, MainLine(volts), Tunnels)), "taller than for the kind's usual trains");
                        Assert.IsTrue(TunnelOverheads.Fits(design, design, line, Tunnels));
                    }
                }
            }

            // The clearance is the ruleset's.
            var wider = new TunnelRules();
            Assert.That(wider.Overhead.Get("body_clearance_4"), Is.EqualTo(0.27).Within(1e-9));
            Assert.That(wider.Overhead.Get("body_clearance_2"), Is.EqualTo(0.25).Within(1e-9));
            Assert.IsTrue(wider.Overhead.Set("body_clearance_4", 0.4));
            Assert.That(TunnelOverheads.WireHeight(MainLine(25_000, 5.3f), wider), Is.EqualTo(5.7f).Within(1e-4f));
            Assert.That(wider.Overhead.Clone().Get("body_clearance_4"), Is.EqualTo(0.4).Within(1e-9), "kept by a copy of the rules");
        }

        [Test]
        public void AStandingTunnelKeepsItsBoreAndSaysWhenItsWireStaysTooLow()
        {
            OverheadLine dug = MainLine(25_000);   // dug before the wire followed the trains
            float bore = TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, dug, Tunnels);
            Assert.That(bore, Is.EqualTo(5.6f).Within(1e-4f));

            // Dug for a conductor rail: 0.5 m over a wire at 5.1 m. A wire at 5.57 m has no room there.
            float hung = TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, dug, 5.3f, out bool tooLow, Tunnels);
            Assert.That(hung, Is.EqualTo(5.1f).Within(1e-4f), "the wire stays");
            Assert.IsTrue(tooLow, "and the card says so");
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, dug, Tunnels), Is.EqualTo(bore), "the bore is as it was dug");

            // Dug for tunnel catenary (6.3 m) and fitted with a conductor rail: the taller wire fits, so it hangs there.
            hung = TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, dug, 5.3f, out tooLow, Tunnels);
            Assert.That(hung, Is.EqualTo(5.57f).Within(1e-4f));
            Assert.IsFalse(tooLow);
            // With its catenary the same bore has no room over the taller wire.
            hung = TunnelOverheads.Hung(TunnelOverhead.Catenary, TunnelOverhead.Catenary, dug, 5.3f, out tooLow, Tunnels);
            Assert.That(hung, Is.EqualTo(5.1f).Within(1e-4f));
            Assert.IsTrue(tooLow);

            // An older save's tunnel, with no choice kept: drawn with a conductor rail in the bore of then.
            hung = TunnelOverheads.Hung(TunnelOverhead.Unchosen, TunnelOverhead.Unchosen, dug, 5.6f, out tooLow, Tunnels);
            Assert.That(hung, Is.EqualTo(5.1f).Within(1e-4f));
            Assert.IsTrue(tooLow);

            // Nothing to say where no train is taller than the wire allows.
            Assert.That(TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, dug, 0f, out tooLow, Tunnels), Is.EqualTo(5.1f).Within(1e-4f));
            Assert.IsFalse(tooLow, "no loading gauge counted");
            Assert.That(TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, dug, 4.7f, out tooLow, Tunnels), Is.EqualTo(5.1f).Within(1e-4f));
            Assert.IsFalse(tooLow, "a low loading gauge");

            // A tunnel dug for its line's tallest train has the room, with every design its bore takes.
            OverheadLine tall = MainLine(25_000, 5.3f);
            Assert.That(TunnelOverheads.ClearHeight(TunnelOverhead.ConductorRail, tall, Tunnels), Is.EqualTo(6.07f).Within(1e-4f));
            Assert.That(TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, tall, 5.3f, out tooLow, Tunnels), Is.EqualTo(5.57f).Within(1e-4f));
            Assert.IsFalse(tooLow);
            Assert.IsFalse(TunnelOverheads.Fits(TunnelOverhead.Catenary, TunnelOverhead.ConductorRail, tall, Tunnels), "tunnel catenary over the taller wire needs a taller bore still");
            // Dug for a loading gauge's trains and asked for car shuttles later: the wire stays, and the card says so.
            Assert.That(TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, tall, 5.6f, out tooLow, Tunnels), Is.EqualTo(5.57f).Within(1e-4f));
            Assert.IsTrue(tooLow);

            // From an older save it keeps its wire even where the bore has room for a taller one.
            Assert.That(TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, dug, 5.3f, out tooLow, Tunnels, stays: true), Is.EqualTo(5.1f).Within(1e-4f));
            Assert.IsTrue(tooLow);
            TunnelOverheads.Hung(TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, dug, 4.7f, out tooLow, Tunnels, stays: true);
            Assert.IsFalse(tooLow, "nothing to say of trains that fit");

            // A street's wires and a line without wires have no such height.
            TunnelOverheads.Hung(TunnelOverhead.SingleWire, TunnelOverhead.Unchosen, new OverheadLine { Wired = true, Street = true }, 5.3f, out tooLow, Tunnels);
            Assert.IsFalse(tooLow);
            TunnelOverheads.Hung(TunnelOverhead.Unchosen, TunnelOverhead.Unchosen, default, 5.3f, out tooLow, Tunnels);
            Assert.IsFalse(tooLow);

            Assert.That(TunnelOverheads.WireTooLow, Does.Contain("{0}").And.Contain("{1}"));
        }
    }
}
