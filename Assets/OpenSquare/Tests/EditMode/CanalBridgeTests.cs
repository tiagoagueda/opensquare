using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Canal bridges (#1765): a trough deep enough for its boats, planned as any bridge between two waters at one height, on the boats' network.</summary>
    public class CanalBridgeTests
    {
        static readonly List<Vector2> Line = new List<Vector2> { new Vector2(0f, 0f), new Vector2(300f, 0f) };

        /// <summary>A canal at 20 m on both sides of ground at 21 m with a valley between 100 and 200 m, <paramref name="floor"/> high.</summary>
        static List<BridgeStation> Stations(float floor, float river = float.NaN)
        {
            var stations = new List<BridgeStation>();
            for (float x = 0f; x <= 300f; x += CanalBridges.Step)
            {
                bool canal = x < 60f || x > 240f, valley = x > 100f && x < 200f;
                stations.Add(new BridgeStation(x, 20f, canal ? 15f : valley ? floor : 21f, canal ? 20f : valley ? river : float.NaN, x));
            }

            return stations;
        }

        static List<BridgeStation> Dry(List<BridgeStation> all)
        {
            Assert.That(CanalBridges.Dry(all, 20f, out int first, out int last), Is.True);
            return all.GetRange(first, last - first + 1);
        }

        static BridgeDesign Plan(List<BridgeStation> all, int boat, BridgeForm form, out BridgeForm used, List<BridgeObstacle> obstacles = null, int year = 0) =>
            CanalBridges.Design(Dry(all), _ => obstacles, boat, false, true, form, year, CanalBridges.Rules(boat), out used);

        [Test]
        public void TheTroughIsDeepEnoughForItsBoatsAtEverySpan()
        {
            for (int boat = CanalBridges.FirstClass; CanalBridges.IsClass(boat); boat++)
            {
                BridgeRules rules = CanalBridges.Rules(boat);
                foreach (BridgeForm form in new[] { BridgeForm.CanalBridgeConcrete, BridgeForm.CanalBridgeSteel })
                {
                    TroughSection section = CanalBridges.Section(boat, false, true, form);
                    Assert.That(section.Depth, Is.GreaterThan(TunnelLineProfiles.CanalBoats[boat].Draught));
                    Assert.That(section.HalfWater * 2f, Is.GreaterThan(TunnelLineProfiles.CanalBoats[boat].Beam));
                    foreach (float span in new[] { 12f, 36f, 60f, 106f })
                    {
                        Assert.That(rules.DepthAt(BridgeType.Girder, span, form) * CanalBridges.WaterShare, Is.GreaterThanOrEqualTo(section.Depth - 1e-3f), $"class {boat}, {form}, {span} m");
                        Assert.That(rules.DepthAt(BridgeType.Girder, span, form), Is.GreaterThanOrEqualTo(BridgeRules.Current.DepthAt(BridgeType.Girder, span, form)));
                    }
                }
            }
        }

        [Test]
        public void TheRoadsRulesStayAsTheyAre()
        {
            float before = BridgeRules.Current.DepthAt(BridgeType.Girder, 36f, BridgeForm.CanalBridgeConcrete), from = BridgeRules.Current.ViaductFrom;
            Assert.That(CanalBridges.Rules(5), Is.Not.SameAs(BridgeRules.Current));
            Assert.That(CanalBridges.Rules(5), Is.SameAs(CanalBridges.Rules(5)));
            Assert.That(BridgeRules.Current.DepthAt(BridgeType.Girder, 36f, BridgeForm.CanalBridgeConcrete), Is.EqualTo(before));
            Assert.That(BridgeRules.Current.ViaductFrom, Is.EqualTo(from));
        }

        [Test]
        public void ItCrossesAValleyLevelAndCostsMoreForLargerBoats()
        {
            List<BridgeStation> valley = Stations(2f);
            List<BridgeStation> dry = Dry(valley);
            Assert.That(dry[0].Along, Is.EqualTo(60f).Within(0.01f));
            Assert.That(dry[dry.Count - 1].Along, Is.EqualTo(240f).Within(0.01f));
            BridgeDesign small = Plan(valley, 1, BridgeForm.Standard, out BridgeForm form);
            Assert.That(small.Valid, Is.True);
            Assert.That(form, Is.EqualTo(BridgeForm.CanalBridgeConcrete), "the cheaper of the two where both can");
            Assert.That(small.Structures.Count, Is.EqualTo(1));
            Assert.That(small.Structures[0].From, Is.InRange(90f, 102f));
            Assert.That(small.Structures[0].To, Is.InRange(198f, 210f));
            foreach (BridgeSpan s in small.Structures[0].Spans) Assert.That(s.Form, Is.EqualTo(form));
            Assert.That(CanalBridges.Refusal(small, 60f, 240f, false), Is.Null);
            BridgeDesign large = Plan(valley, 5, BridgeForm.Standard, out BridgeForm _);
            Assert.That(large.Valid, Is.True);
            long cheap = CanalBridges.CostCents(small, CanalBridges.Section(1, false, true, form)), dear = CanalBridges.CostCents(large, CanalBridges.Section(5, false, true, form));
            Assert.That(dear, Is.GreaterThan(cheap));
            Assert.That(cheap, Is.GreaterThan((long)(small.Cost * 100.0)), "the stop gates are paid too");
        }

        [Test]
        public void ARoadBelowKeepsItsRoomOrTheBridgeIsRefused()
        {
            List<BridgeObstacle> Road(float top) => new List<BridgeObstacle> { new BridgeObstacle(ObstacleKind.Road, 140f, 160f, top, true) };
            BridgeDesign clear = Plan(Stations(2f), 3, BridgeForm.Standard, out BridgeForm _, Road(2f + 5.5f));
            Assert.That(clear.Valid, Is.True);
            foreach (BridgeSpan s in clear.Structures[0].Spans) Assert.That(s.To <= 140f || s.From >= 160f || (s.From <= 140f && s.To >= 160f), Is.True, "no pier in the road");
            BridgeDesign low = Plan(Stations(11f), 3, BridgeForm.Standard, out BridgeForm _, Road(11f + 5.5f));
            Assert.That(low.Valid, Is.False);
            Assert.That(low.Issues[0].Kind, Is.EqualTo(BridgeIssueKind.LowClearance));
        }

        [Test]
        public void ADesignNobodyBuildsYetIsRefused()
        {
            BridgeFormSpec steel = BridgeRules.Current.FormOf(BridgeType.Girder, BridgeForm.CanalBridgeSteel);
            Assert.That(CanalBridges.IsDesign(steel), Is.True);
            Assert.That(CanalBridges.IsDesign(BridgeRules.Current.FormOf(BridgeType.Girder, BridgeForm.PlateGirder)), Is.False);
            BridgeDesign early = Plan(Stations(2f), 1, BridgeForm.CanalBridgeConcrete, out BridgeForm _, year: 1900);
            Assert.That(early.Valid, Is.False);
            Assert.That(early.Issues.Exists(i => i.Kind == BridgeIssueKind.TooEarly), Is.True);
            Assert.That(Plan(Stations(2f), 1, BridgeForm.Standard, out BridgeForm used, year: 1900).Valid, Is.True);
            Assert.That(used, Is.EqualTo(BridgeForm.CanalBridgeSteel), "the game takes the one there is");
        }

        [Test]
        public void ItNeedsStillWaterAtOneHeightAndAStraightLine()
        {
            Assert.That(CanalBridges.Refusal(Line, 3, 20f, 20.1f), Is.Null);
            Assert.That(CanalBridges.Refusal(Line, 3, 20f, 24f), Is.Not.Null);
            Assert.That(CanalBridges.Refusal(Line, 3, 20f, float.NaN), Is.Not.Null);
            Assert.That(CanalBridges.Refusal(Line, 0, 20f, 20f), Is.Not.Null, "not a class of boats");
            Assert.That(CanalBridges.Refusal(new List<Vector2> { Line[0], new Vector2(150f, 50f), Line[1] }, 3, 20f, 20f), Is.Not.Null, "bent");
            Assert.That(CanalBridges.Refusal(new BridgeDesign(), 60f, 240f, false), Is.Not.Null, "nothing to cross");
            var wet = new List<BridgeStation> { new BridgeStation(0f, 20f, 15f, 20f), new BridgeStation(3f, 20f, 15f, 20f) };
            Assert.That(CanalBridges.Dry(wet, 20f, out int _, out int _), Is.False);
        }

        static WaterwayNetwork Canals(out int west, out int east)
        {
            var net = new WaterwayNetwork();
            west = net.AddNode(new Vector2(-2000f, 0f), 4f);
            int a = net.AddNode(new Vector2(-10f, 0f), 4f), b = net.AddNode(new Vector2(310f, 0f), 4f);
            east = net.AddNode(new Vector2(3000f, 0f), 4f);
            net.AddLane(west, a, WaterwayKind.Canal, 30f, 4f, 2f);
            net.AddLane(b, east, WaterwayKind.Canal, 30f, 4f, 2f);
            return net;
        }

        [Test]
        public void BoatsCrossItAndPassUnderIt()
        {
            WaterwayNetwork net = Canals(out int west, out int east);
            int north = net.AddNode(new Vector2(150f, 1500f), 4f), south = net.AddNode(new Vector2(150f, -1500f), 4f);
            net.AddLane(north, south, WaterwayKind.River, 60f, 4f, 3f);
            var barge = new BoatFit(2.5f, 9f, 6f, 4f);
            Assert.That(net.FindRoute(west, east, barge), Is.Null, "no way across before");
            Assert.That(CanalBridges.CanJoin(net, 1, Line, 5), Is.True);
            Assert.That(CanalBridges.CanJoin(new WaterwayNetwork(), 1, Line, 5), Is.False);
            Assert.That(CanalBridges.Link(net, 1, Line, 5, false), Is.GreaterThanOrEqualTo(0));
            Assert.That(CanalBridges.Joined(net, 1), Is.True);
            // Its own underside over the river is a crossing: for the boats below, not for its own.
            net.AddCrossing(new WaterwayCrossing(long.MinValue / 2, new Vector2(100f, 0f), new Vector2(200f, 0f), 5f));
            WaterwayRoute over = net.FindRoute(west, east, barge);
            Assert.That(over, Is.Not.Null);
            Assert.That(over.Limits, Has.Some.EqualTo(CanalTunnels.Speed), "slow on the bridge");
            Assert.That(net.FindRoute(north, south, barge), Is.Null, "too tall to pass below");
            Assert.That(net.FindRoute(north, south, new BoatFit(2.5f, 9f, 3f, 4f)), Is.Not.Null, "a lower boat passes");
            Assert.That(net.FindRoute(west, east, new BoatFit(3.9f, 9f, 6f, 4f)), Is.Null, "too deep for the trough");
            net.RemoveAdded(CanalBridges.ShippingKey(1));
            Assert.That(CanalBridges.Joined(net, 1), Is.False);
            Assert.That(net.FindRoute(west, east, barge), Is.Null, "drained");
        }

        sealed class Gate : IBoatGates
        {
            public float OpenClearance(long key) => float.PositiveInfinity;
        }

        [Test]
        public void ABridgeThatOpensUnderACanalBridgeOpensForTheBoatsBelowOnly()
        {
            WaterwayNetwork net = Canals(out int west, out int east);
            int north = net.AddNode(new Vector2(150f, 1500f), 4f), south = net.AddNode(new Vector2(150f, -1500f), 4f);
            net.AddLane(north, south, WaterwayKind.River, 60f, 4f, 3f);
            Assert.That(CanalBridges.Link(net, 1, Line, 5, false), Is.GreaterThanOrEqualTo(0));
            // A road along the river's bank goes over it on a bridge that opens, right under the canal, and is so low that every boat needs it open.
            net.AddCrossing(new WaterwayCrossing(77, new Vector2(100f, -30f), new Vector2(200f, 30f), 1f));
            var barge = new BoatFit(2.5f, 9f, 6f, 4f);
            var gates = new Gate();
            Assert.That(net.FindRoute(west, east, barge, gates).Gates, Is.Empty, "it lies under the trough");
            Assert.That(net.FindRoute(north, south, barge, gates).Gates.Count, Is.EqualTo(1));
        }

        [Test]
        public void AStretchOfABlueprintsCanalIsReadAndWritten()
        {
            var problems = new List<string>();
            var canal = (Dictionary<string, object>)JsonLite.Parse("{\"stretches\": [{\"from\": 40, \"to\": 160.5, \"kind\": \"aqueduct\"}, {\"from\": 5, \"to\": 2, \"kind\": \"aqueduct\"}, {\"from\": 200, \"to\": 250, \"kind\": \"tunnel\", \"asset\": \"me/bore\"}]}");
            List<CanalStretch> read = CanalStretch.Read(canal, problems);
            Assert.That(read.Count, Is.EqualTo(2));
            Assert.That(problems.Count, Is.EqualTo(1), "it runs backwards");
            Assert.That((read[0].From, read[0].To, read[0].InTunnel), Is.EqualTo((40f, 160.5f, false)));
            Assert.That(read[0].Write(), Is.EqualTo("{\"from\": 40, \"to\": 160.5, \"kind\": \"aqueduct\"}"));
            Assert.That(read[1].Write(), Is.EqualTo("{\"from\": 200, \"to\": 250, \"kind\": \"tunnel\", \"asset\": \"me/bore\"}"));
            var line = new List<Vector2> { new Vector2(0f, 0f), new Vector2(180f, 0f), new Vector2(180f, 300f) };
            Assert.That(read[0].Ends(line, out Vector2 a, out Vector2 b), Is.True);
            Assert.That((a.X, b.X), Is.EqualTo((40f, 160.5f)));
            Assert.That(new CanalStretch { From = 100f, To = 260f }.Ends(line, out _, out _), Is.False, "a bridge does not bend");
            Assert.That(new CanalStretch { From = 100f, To = 900f }.Ends(line, out _, out _), Is.False, "past the end");
            CanalBoatSize boat = TunnelLineProfiles.CanalBoats[3];
            Assert.That(CanalStretch.BoatsFor(TunnelLineProfiles.CanalWaterWidth(boat, true), TunnelLineProfiles.CanalDepth(boat), out bool twoWay), Is.GreaterThanOrEqualTo(CanalBridges.FirstClass));
            Assert.That(CanalStretch.BoatsFor(0.5f, 0.3f, out twoWay), Is.EqualTo(-1));
            Assert.That(twoWay, Is.False);
        }
    }
}
