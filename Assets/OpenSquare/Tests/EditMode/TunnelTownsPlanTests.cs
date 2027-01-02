using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The Channel Tunnel scenario's starting city as data (#1414). The map is not in
    /// the repository, so what the tests need of it is written here: the ground along
    /// the tunnel, and the land round each town that is dry and its municipality's.
    /// </summary>
    public class TunnelTownsPlanTests
    {
        static TunnelTownsPlan Plan => TunnelTownsPlan.ChannelTunnel;

        /// <summary>The ground, the bed at sea, along the tunnel: four heights a piece, evenly spaced, and its end; metres, from the map.</summary>
        static readonly float[] s_TunnelGround =
        {
            58f, 65f, 75f, 89f, 96f, 83f, 71f, 56f, 57f, 56f, 51f, 65f, 88f, 117f, 94f, 75f, 78f, 83f, 77f, 73f, 71f, 71f, 73f, 74f,
            77f, 80f, 85f, 87f, 100f, 98f, 85f, 103f, 102f, 86f, 69f, 49f, 48f, 49f, 55f, 42f, 52f, 39f, 44f, 43f, 48f, 38f, 37f, 38f,
            40f, 36f, 32f, 32f, 30f, 28f, 26f, 27f, 23f, 20f, 14f, 15f, 20f, 19f, 42f, 51f, 57f, 58f, 59f, 62f, 69f, 56f, 69f, 58f,
            3f, 3f, 2f, 1f, 1f, -4f, 10f, 7f, 12f, 15f, 3f, -5f, -9f, -13f, -15f, -17f, -20f, -23f, -25f, -27f, -28f, -29f, -29f, -29f,
            -29f, -29f, -29f, -29f, -28f, -29f, -31f, -30f, -29f, -28f, -25f, -23f, -23f, -24f, -24f, -27f, -28f, -30f, -27f, -24f, -24f, -24f, -24f, -24f,
            -26f, -28f, -29f, -30f, -30f, -31f, -31f, -31f, -31f, -31f, -31f, -32f, -32f, -32f, -34f, -34f, -34f, -34f, -34f, -34f, -35f, -34f, -32f, -31f,
            -29f, -29f, -30f, -30f, -29f, -29f, -30f, -29f, -29f, -30f, -30f, -29f, -29f, -29f, -29f, -30f, -30f, -30f, -30f, -30f, -31f, -32f, -32f, -32f,
            -33f, -34f, -34f, -34f, -33f, -33f, -33f, -34f, -35f, -34f, -34f, -33f, -34f, -35f, -35f, -34f, -34f, -35f, -36f, -36f, -36f, -35f, -36f, -37f,
            -36f, -35f, -34f, -33f, -33f, -34f, -35f, -33f, -32f, -31f, -32f, -32f, -32f, -32f, -33f, -33f, -33f, -34f, -34f, -34f, -35f, -37f, -39f, -41f,
            -42f, -45f, -45f, -45f, -46f, -47f, -49f, -51f, -52f, -53f, -52f, -53f, -53f, -52f, -49f, -49f, -49f, -49f, -49f, -50f, -51f, -51f, -52f, -52f,
            -52f, -54f, -56f, -56f, -56f, -56f, -55f, -55f, -55f, -54f, -54f, -55f, -55f, -56f, -56f, -56f, -55f, -54f, -54f, -54f, -55f, -55f, -55f, -56f,
            -56f, -56f, -56f, -57f, -56f, -57f, -56f, -58f, -58f, -56f, -56f, -55f, -55f, -60f, -62f, -62f, -65f, -65f, -64f, -64f, -60f, -58f, -57f, -56f,
            -57f, -60f, -59f, -57f, -58f, -58f, -58f, -59f, -58f, -56f, -54f, -53f, -50f, -48f, -46f, -47f, -45f, -42f, -43f, -43f, -43f, -43f, -44f, -43f,
            -41f, -44f, -50f, -51f, -48f, -48f, -46f, -52f, -55f, -53f, -53f, -52f, -51f, -48f, -52f, -50f, -48f, -46f, -48f, -48f, -48f, -49f, -49f, -50f,
            -49f, -48f, -47f, -47f, -48f, -47f, -46f, -47f, -46f, -46f, -45f, -43f, -43f, -48f, -43f, -41f, -43f, -41f, -39f, -39f, -38f, -38f, -43f, -44f,
            -47f, -48f, -50f, -51f, -51f, -52f, -50f, -50f, -50f, -48f, -47f, -44f, -41f, -41f, -38f, -42f, -41f, -35f, -39f, -37f, -40f, -38f, -40f, -36f,
            -34f, -33f, -33f, -34f, -34f, -36f, -36f, -35f, -35f, -34f, -34f, -33f, -33f, -33f, -33f, -31f, -30f, -33f, -31f, -29f, -33f, -30f, -29f, -31f,
            -28f, -28f, -29f, -29f, -27f, -26f, -28f, -26f, -27f, -28f, -26f, -25f, -25f, -22f, -21f, -20f, -19f, -19f, -19f, -19f, -17f, -18f, -15f, -16f,
            -16f, -15f, -14f, -15f, -14f, -12f, -12f, -11f, -9f, -8f, -8f, -9f, -11f, -15f, -16f, -10f, -10f, -12f, -7f, -5f, -4f, -4f, -4f, -4f,
            -4f, 23f, 27f, 28f, 30f, 31f, 35f, 37f, 40f, 41f, 46f, 50f, 50f, 50f, 49f, 48f, 45f, 45f, 49f, 65f, 85f, 82f, 73f, 76f,
            82f, 86f, 82f, 79f, 66f, 57f, 52f, 48f, 42f, 38f, 37f, 36f, 35f, 34f, 34f, 31f, 4f,
        };

        /// <summary>Rectangles all of whose ground is dry and in the town's municipality, checked on the map every 20 m: x from, x to, z from, z to.</summary>
        static readonly (byte municipality, float west, float east, float south, float north)[] s_TownLand =
        {
            (1, -23925f, -22575f, 7580f, 8820f),
            (16, 21910f, 22930f, -9065f, -8375f),
        };

        /// <summary>The ground <paramref name="u"/> (0 to 1) along piece <paramref name="i"/> of the tunnel.</summary>
        static float TunnelGround(int i, float u)
        {
            float at = math.clamp((i + u) * 4f, 0f, s_TunnelGround.Length - 1.001f);
            int k = (int)at;
            return math.lerp(s_TunnelGround[k], s_TunnelGround[k + 1], at - k);
        }

        static IEnumerable<TunnelRoute> Of(params TunnelRouteKind[] kinds) => Plan.Routes.Where(r => kinds.Contains(r.Kind));

        [Test]
        public void ItIsFoundByItsIdAndIsNoneOfTheGeneratedTowns()
        {
            Assert.That(TunnelTownsPlan.Find("channel-tunnel"), Is.SameAs(Plan));
            Assert.That(TunnelTownsPlan.Find("mill-town"), Is.Null);
            Assert.That(ScenarioTowns.Find("channel-tunnel"), Is.Null, "the other towns are generated maps; this one is not");
            Assert.That(ScenarioTowns.All.Select(t => t.Id), Has.None.EqualTo("channel-tunnel"));
            Assert.That(Plan.Main.CityPath, Is.EqualTo("cities/channel-tunnel.ossave"));
            Assert.That(Plan.Routes.Select(r => r.Id), Is.Unique);
        }

        [Test]
        public void EveryPointIsOnTheMap()
        {
            foreach (TunnelRoute r in Plan.Routes)
            {
                for (int i = 0; i < r.Pieces; i++)
                {
                    Bezier3 c = r.Curve(i);
                    foreach (float3 p in new[] { c.A, c.B, c.C, c.D })
                    {
                        Assert.That(math.abs(p.x), Is.LessThanOrEqualTo(Plan.Width / 2), $"{r.Id} {i}");
                        Assert.That(math.abs(p.z), Is.LessThanOrEqualTo(Plan.Length / 2), $"{r.Id} {i}");
                    }
                }
            }

            foreach (TunnelFacility f in Plan.Facilities)
            {
                Assert.That(math.abs(f.Beside.x), Is.LessThan(Plan.Width / 2));
                Assert.That(math.abs(f.Beside.y), Is.LessThan(Plan.Length / 2));
            }
        }

        [Test]
        public void ARailwayAndAMotorwayLeaveTheMapOnEachShore()
        {
            // Roads and railways end within 40 m of the edge to lead outside.
            float ToEdge(TunnelRoutePoint p) => math.min(Plan.Width / 2 - math.abs(p.X), Plan.Length / 2 - math.abs(p.Z));
            IReadOnlyList<TunnelRoutePoint> french = Plan.Route("fr-railway").Points;
            Assert.That(ToEdge(Plan.Route("uk-railway").Points[0]), Is.LessThan(40f));
            Assert.That(ToEdge(french[french.Count - 1]), Is.LessThan(40f));
            Assert.That(ToEdge(Plan.Route("uk-motorway").Points[0]), Is.LessThan(40f));
            Assert.That(ToEdge(Plan.Route("fr-motorway").Points[0]), Is.LessThan(40f));
            Assert.That(Plan.RailEdges.british.x, Is.LessThan(0f));
            Assert.That(Plan.RailEdges.french.x, Is.GreaterThan(0f));
        }

        [Test]
        public void TheRailwayIsOneFromEdgeToEdgeWithABranchToEachTerminal()
        {
            TunnelRoute uk = Plan.Route("uk-railway"), tunnel = Plan.Route("tunnel"), fr = Plan.Route("fr-railway");
            void Joined(TunnelRoutePoint a, TunnelRoutePoint b, string what, float degrees)
            {
                Assert.That(math.distance(new float3(a.X, a.Height, a.Z), new float3(b.X, b.Height, b.Z)), Is.LessThan(0.2f), what);
                float turn = math.abs(a.Heading - b.Heading) % 360f;
                Assert.That(math.min(turn, 360f - turn), Is.LessThan(degrees), what);
            }

            Joined(uk.Points[uk.Pieces], tunnel.Points[0], "the British portal", 2f);
            Joined(tunnel.Points[tunnel.Pieces], fr.Points[0], "the French portal", 2f);

            // A branch leaves at a small angle, for a switch: towards the tunnel, so that a shuttle goes straight through.
            TunnelRoutePoint leaves = Plan.Route("uk-terminal").Points[0];
            TunnelRoutePoint from = uk.Points.Single(p => math.distance(new float2(p.X, p.Z), new float2(leaves.X, leaves.Z)) < 0.2f);
            leaves = new TunnelRoutePoint(leaves.X, leaves.Z, leaves.Height, leaves.Ground, leaves.Heading + 180f); // it heads west, the line east
            Joined(from, leaves, "the British junction", 15f);
            leaves = Plan.Route("fr-terminal").Points[0];
            from = fr.Points.Single(p => math.distance(new float2(p.X, p.Z), new float2(leaves.X, leaves.Z)) < 0.2f);
            Joined(from, leaves, "the French junction", 15f);
        }

        [Test]
        public void EachTerminalsBranchIsATrackTheToolLays([Values("uk-terminal", "fr-terminal")] string branch)
        {
            // As the track tool asks it (#1414): the line's two pieces at the junction, and the branch drawn from there.
            // Read against the piece it leaves alongside, each branch is a hairpin of over 170°, which was once refused.
            CrossSection section = RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current)); // the builder's
            float half = section.HalfWidth, radius = TrackJunctionRoom.RadiusOf(section);
            Assert.That(radius, Is.GreaterThan(0f));
            IntersectionGeometry.Arm Arm(Bezier3 curve, bool fromEnd) => new IntersectionGeometry.Arm
            {
                Centre = IntersectionGeometry.Sample(curve, fromEnd), LeftHalfWidth = half, RightHalfWidth = half, TrackRadius = radius,
            };

            TunnelRoute terminal = Plan.Route(branch);
            float2 at = terminal.Curve(0).A.xz;
            var arms = new List<IntersectionGeometry.Arm>();
            foreach (TunnelRoute r in Of(TunnelRouteKind.Railway, TunnelRouteKind.Tunnel).Where(r => r != terminal))
            {
                for (int i = 0; i < r.Pieces; i++)
                {
                    Bezier3 c = r.Curve(i);
                    if (math.distance(c.A.xz, at) < 0.2f) arms.Add(Arm(c, false));
                    if (math.distance(c.D.xz, at) < 0.2f) arms.Add(Arm(c, true));
                }
            }

            Assert.That(arms.Count, Is.EqualTo(2), "the line runs through the junction");
            arms.Add(Arm(terminal.Curve(0), false));
            Assert.That(arms.Take(2).Max(a => TrackJunctionRoom.TurnDegrees(a.Direction, arms[2].Direction)), Is.GreaterThan(170f));
            Assert.That(TrackJunctionRoom.NoRoom(arms, 2, out float turn, out float need, out float have), Is.False, $"a turn of {turn}° needs {need} m and has {have}");

            // And its switch, of the size for the line's speed, fits before the next piece.
            Assert.That(TrackJunctionRoom.Branches(arms, 2, out _, out float room), Is.True);
            RailCrossSection rail = RailSections.RailOf(section);
            byte wanted = RailSwitches.ForLine(rail.Kind, section.SpeedLimit);
            Assert.That(RailSwitches.Fitting(wanted, room, rail.Kind, out _), Is.EqualTo(wanted), $"{room} m");
        }

        [Test]
        public void GradesAndCurvesKeepToTheRules()
        {
            RailRules rail = RailRules.Default();
            float railGrade = rail.Kind(RailKind.Heavy).MaxGrade * 100f, railRadius = rail.Kind(RailKind.Heavy).AbsoluteMinRadius;
            foreach (TunnelRoute r in Of(TunnelRouteKind.Railway, TunnelRouteKind.Tunnel, TunnelRouteKind.Motorway))
            {
                bool road = r.Kind == TunnelRouteKind.Motorway;
                for (int i = 0; i < r.Pieces; i++)
                {
                    Assert.That(r.GradePercent(i), Is.LessThanOrEqualTo(road ? 3.5f : railGrade), $"{r.Id} piece {i}");
                    Assert.That(TightestRadius(r.Curve(i)), Is.GreaterThan(road ? math.max(750f, RoadCurves.MinRadius(RoadClass.Motorway)) : math.max(500f, railRadius)), $"{r.Id} piece {i}");
                }
            }
        }

        static float TightestRadius(Bezier3 c)
        {
            float least = float.MaxValue;
            const int Steps = 40;
            float2 ab = c.B.xz - c.A.xz, bc = c.C.xz - c.B.xz, cd = c.D.xz - c.C.xz;
            for (int k = 0; k <= Steps; k++)
            {
                float t = (float)k / Steps, s = 1f - t;
                float2 first = 3f * (s * s * ab + 2f * s * t * bc + t * t * cd), second = 6f * (s * (bc - ab) + t * (cd - bc));
                float cross = math.abs(first.x * second.y - first.y * second.x), speed = math.length(first);
                if (cross > 1e-3f) least = math.min(least, speed * speed * speed / cross);
            }

            return least;
        }

        [Test]
        public void TheTunnelIsCutIntoPiecesOfAboutFourHundredMetres()
        {
            // One track piece is one signal block: a tunnel laid whole would hold one train each way.
            TunnelRoute t = Plan.Route("tunnel");
            Assert.That(t.Pieces, Is.GreaterThan(100));
            float total = 0f;
            for (int i = 0; i < t.Pieces; i++)
            {
                float length = t.Curve(i).Length();
                Assert.That(length, Is.InRange(380f, 420f), $"piece {i}");
                total += length;
            }

            Assert.That(total, Is.InRange(47_000f, 52_000f), "the real one is 50.5 km");
            Assert.That(s_TunnelGround.Length, Is.EqualTo(t.Pieces * 4 + 1));
        }

        [Test]
        public void TheTunnelStaysUnderGroundAndUnderTheBed()
        {
            TunnelRoute t = Plan.Route("tunnel");
            float underSea = 0f;
            for (int i = 0; i <= t.Pieces; i++)
            {
                Assert.That(t.Points[i].Ground, Is.EqualTo(TunnelGround(math.min(i, t.Pieces - 1), i == t.Pieces ? 1f : 0f)).Within(1f), $"point {i}");

                // A new end goes down 120 m below the ground at most (RoadShape.MaxDepth), with room for earthworks.
                Assert.That(t.Points[i].Depth, Is.LessThan(110f), $"point {i}");
            }

            for (int i = 0; i < t.Pieces; i++)
            {
                for (int k = 0; k < 20; k++)
                {
                    float ground = TunnelGround(i, k / 20f);
                    float rails = t.Curve(i).Position(k / 20f).y;
                    if (ground < 0f)
                    {
                        underSea += 20f;
                        Assert.That(ground - rails, Is.GreaterThan(17f), $"piece {i}: under the sea");
                    }
                    else if (i > 0 && i < t.Pieces - 1)
                    {
                        Assert.That(ground - rails, Is.GreaterThan(11f), $"piece {i}: on land");
                    }
                }
            }

            Assert.That(underSea, Is.InRange(34_000f, 40_000f), "the real one runs 37.9 km under the sea");
        }

        [Test]
        public void EveryPieceOfTheTunnelCanBeDug([Values(DigClass.Soil, DigClass.SoftRock, DigClass.HardRock)] DigClass ground)
        {
            // As the road tool judges it, piece by piece, in two bores. The rail's box needs about 8.6 m: nearer the
            // surface, by the portals, the game leaves the piece in the open.
            const float TunnelFrom = 9f;
            TunnelRoute t = Plan.Route("tunnel");
            for (int i = 0; i < t.Pieces; i++)
            {
                Bezier3 c = t.Curve(i);
                var route = new List<System.Numerics.Vector3>();
                for (int k = 0; k <= 40; k++)
                {
                    float3 p = c.Position(k / 40f);
                    if (TunnelGround(i, k / 40f) - p.y >= TunnelFrom) route.Add(new System.Numerics.Vector3(p.x, p.y, p.z));
                }

                if (route.Count < 2) continue;
                int piece = i;
                float Ground(float x, float z) => TunnelGround(piece, c.ClosestT(new float3(x, 0f, z)));
                TunnelDesign d = TunnelDesigner.Design(route,
                    (shape, cls) => TunnelProfiles.Rail(RailKind.Heavy, 2, Electrification.Overhead, 1435, shape, TunnelLayout.TwinBore, 400f, cls, RailRules.Default(), new TunnelRules()),
                    null, true, false, false, new OneGround(ground), Ground, (x, z) => Ground(x, z) < 0f ? 0f : float.NaN, null, new TunnelRules());
                Assert.That(d.Problem, Is.Null, $"piece {i}: {string.Join("; ", d.Dig.Estimates.Select(e => e.Reason))}");
            }
        }

        sealed class OneGround : IGroundModel
        {
            readonly DigClass m_Class;
            public OneGround(DigClass cls) => m_Class = cls;
            public DigClass DigClassAt(float x, float z, float depth) => m_Class;
            public float WaterTableDepth(float x, float z) => 2f;
        }

        [Test]
        public void OnLandTheLineStaysNearTheGround()
        {
            // Deeper than about 8 m at a point the game would dig a tunnel there.
            foreach (TunnelRoute r in Of(TunnelRouteKind.Railway, TunnelRouteKind.Motorway))
            {
                foreach (TunnelRoutePoint p in r.Points)
                {
                    if (r.Id == "uk-railway" && p.X > -23300f) continue; // the last of it runs into the portal
                    Assert.That(p.Depth, Is.InRange(-12f, 8f), $"{r.Id} at ({p.X}, {p.Z})");
                    Assert.That(p.Ground, Is.GreaterThan(0.5f), $"{r.Id} at ({p.X}, {p.Z}) is on dry land");
                }
            }

            foreach (TunnelRoute r in Of(TunnelRouteKind.Street))
            {
                Assert.That(r.Points.All(p => p.Ground > 0f), Is.True, r.Id);
                for (int i = 0; i < r.Pieces; i++) Assert.That(r.GradePercent(i), Is.LessThan(6f), $"{r.Id} piece {i}");
            }
        }

        [Test]
        public void EachTerminalStandsOnALongStraightLevelPiece()
        {
            // An 800 m platform, and a train of 775 m that must stop on one piece of track.
            foreach ((string branch, int terminal) in new[] { ("uk-terminal", 0), ("fr-terminal", 1) })
            {
                TunnelRoute r = Plan.Route(branch);
                float2 at = Plan.Facilities[terminal].Beside;
                (int first, int last) = Straight(r);
                TunnelRoutePoint a = r.Points[first], b = r.Points[last];
                float2 from = new float2(a.X, a.Z), to = new float2(b.X, b.Z), along = math.normalize(to - from);
                float t = math.dot(at - from, along);
                Assert.That(t, Is.GreaterThan(430f), branch + ": the platform's middle is half a train from the piece's start");
                Assert.That(math.distance(from, to) - t, Is.GreaterThan(430f), branch + ": and from its end");
                Assert.That(math.abs(math.dot(at - from, new float2(-along.y, along.x))), Is.InRange(20f, 40f), branch);
                Assert.That(math.abs(a.Height - b.Height), Is.LessThan(1f), branch);
            }
        }

        /// <summary>The one piece the terminal stands on: the longest.</summary>
        static (int first, int last) Straight(TunnelRoute r)
        {
            int best = 0;
            for (int i = 1; i < r.Pieces; i++)
            {
                if (r.Curve(i).Length() > r.Curve(best).Length()) best = i;
            }

            Assert.That(math.abs(r.Points[best].Heading - r.Points[best + 1].Heading), Is.LessThan(0.5f), r.Id);
            return (best, best + 1);
        }

        [Test]
        public void TheTownsStandDryInTheirMunicipalities()
        {
            Assert.That(Plan.Towns.Select(t => t.Municipality), Is.EqualTo(new byte[] { 1, 16 }), "the governed one first");
            foreach (TunnelTown town in Plan.Towns)
            {
                (byte _, float west, float east, float south, float north) = s_TownLand.Single(l => l.municipality == town.Municipality);
                StreetGrid g = town.Grid;
                Assert.That(town.X - g.Width / 2, Is.GreaterThanOrEqualTo(west), town.Town.MapName);
                Assert.That(town.X + g.Width / 2, Is.LessThanOrEqualTo(east), town.Town.MapName);
                Assert.That(town.Z - g.Depth / 2, Is.GreaterThanOrEqualTo(south), town.Town.MapName);
                Assert.That(town.Z + g.Depth / 2, Is.LessThanOrEqualTo(north), town.Town.MapName);
            }
        }

        [Test]
        public void TheBritishTownDrivesOnTheLeftAndTheFrenchOneOnTheRight()
        {
            // By the municipality each stands in (#1729): Britain's three on the map, and no French one.
            Assert.That(Plan.LeftHandAreas, Does.Contain(Plan.Towns[0].Municipality));
            Assert.That(Plan.LeftHandAreas, Has.None.EqualTo(Plan.Towns[1].Municipality));
            Assert.That(Plan.LeftHandAreas, Is.EquivalentTo(new byte[] { 1, 32, 33 }));
        }

        [Test]
        public void EachTownHasRoomForItsResidentsAndItsConnections()
        {
            Assert.That(Plan.Towns.Select(t => t.Town.Residents), Is.EqualTo(new[] { 8000, 3000 }));
            foreach (TunnelTown town in Plan.Towns)
            {
                double room = ScenarioTowns.Capacity(town.Town);
                Assert.That(room, Is.GreaterThanOrEqualTo(town.Town.Residents * 1.1), $"{town.Town.MapName}: {room:0}");
                Assert.That(ScenarioTowns.Count(town.Town, TownBlock.Service), Is.EqualTo(town.Town.ServiceCount));

                // The connections stand outside the grid, by a corner, where the cables and mains under its streets are.
                StreetGrid g = town.Grid;
                float Corner(float2 p) => new[] { -1, 1 }.SelectMany(sx => new[] { -1, 1 }.Select(sz =>
                    math.distance(p, new float2(town.X + sx * g.Width / 2, town.Z + sz * g.Depth / 2)))).Min();
                Assert.That(Corner(town.TransformerAt), Is.InRange(10f, 20f));
                Assert.That(Corner(town.WaterAt), Is.InRange(10f, 20f));
                Assert.That(math.distance(town.PowerAt, town.TransformerAt), Is.InRange(15f, 60f));
            }
        }

        [Test]
        public void RoadsLeadFromTheMotorwayPastTheTerminalToTheTown()
        {
            foreach ((string motorway, string approach, string town, int index) in new[] { ("uk-motorway", "uk-approach", "uk-approach", 0), ("fr-motorway", "fr-approach", "fr-town", 1) })
            {
                TunnelRoute m = Plan.Route(motorway), a = Plan.Route(approach), into = Plan.Route(town);
                TunnelRoutePoint end = m.Points[m.Pieces], start = a.Points[0];
                Assert.That(math.distance(new float2(end.X, end.Z), new float2(start.X, start.Z)), Is.LessThan(0.2f), motorway);

                // The terminal is 70 m deep and must have a road within 40 m of its far side.
                float2 terminal = Plan.Facilities[index].Beside;
                float gate = Enumerable.Range(0, a.Pieces).Min(i => a.Curve(i).DistanceXZ(new float3(terminal.x, 0f, terminal.y)));
                Assert.That(gate, Is.InRange(60f, 100f), approach);

                // One of the road's ends is on the grid's edge.
                TunnelTown t = Plan.Towns[index];
                bool OnEdge(TunnelRoutePoint p) =>
                    math.abs(math.max(math.abs(p.X - t.X) - t.Grid.Width / 2, math.abs(p.Z - t.Z) - t.Grid.Depth / 2)) < 1f;
                Assert.That(OnEdge(into.Points[0]) || OnEdge(into.Points[into.Pieces]), Is.True, town);
            }
        }

        [Test]
        public void EveryStreetStartsOnARoadOrAStreetOfItsTown()
        {
            foreach ((string street, bool atEnd, string road) in new[] { ("fr-station", false, "fr-approach"), ("fr-town", true, "fr-approach") })
            {
                TunnelRoute s = Plan.Route(street), r = Plan.Route(road);
                TunnelRoutePoint p = s.Points[atEnd ? s.Pieces : 0];
                float off = Enumerable.Range(0, r.Pieces).Min(i => r.Curve(i).DistanceXZ(new float3(p.X, 0f, p.Z)));
                Assert.That(off, Is.LessThan(3f), street + ": near enough to join it");
            }

            foreach ((string street, int town) in new[] { ("uk-station", 0), ("fr-town", 1) })
            {
                // From a crossing on the grid's edge.
                TunnelTown t = Plan.Towns[town];
                TunnelRoutePoint p = Plan.Route(street).Points[0];
                float column = (p.X - (t.X - t.Grid.Width / 2)) / t.Town.BlockSize;
                Assert.That(math.abs(column - math.round(column)), Is.LessThan(0.01f), street);
                Assert.That(math.abs(math.abs(p.Z - t.Z) - t.Grid.Depth / 2), Is.LessThan(0.5f), street);
            }
        }

        [Test]
        public void NothingCrossesButTheFrenchMotorwayHighOverTheTunnel()
        {
            var crossings = new List<string>();
            List<float3> Line(TunnelRoute r) => Enumerable.Range(0, r.Pieces * 4 + 1).Select(k => k == r.Pieces * 4 ? r.Curve(r.Pieces - 1).D : r.Curve(k / 4).Position(k % 4 / 4f)).ToList();
            for (int i = 0; i < Plan.Routes.Count; i++)
            {
                for (int j = i + 1; j < Plan.Routes.Count; j++)
                {
                    List<float3> a = Line(Plan.Routes[i]), b = Line(Plan.Routes[j]);
                    for (int m = 0; m + 1 < a.Count; m++)
                    {
                        for (int n = 0; n + 1 < b.Count; n++)
                        {
                            float2 p = a[m].xz, u = a[m + 1].xz - p, q = b[n].xz, v = b[n + 1].xz - q, w = q - p;
                            float det = u.x * v.y - u.y * v.x;
                            if (math.abs(det) < 1e-4f) continue;
                            float s = (w.x * v.y - w.y * v.x) / det, t = (w.x * u.y - w.y * u.x) / det;
                            if (s <= 0f || s >= 1f || t <= 0f || t >= 1f) continue;
                            float2 at = p + u * s;
                            bool joined = new[] { a[0], a[a.Count - 1] }.Concat(new[] { b[0], b[b.Count - 1] }).Any(e => math.distance(e.xz, at) < 25f);
                            if (joined) continue;
                            crossings.Add(Plan.Routes[i].Id + " x " + Plan.Routes[j].Id);
                            Assert.That(math.abs(a[m].y - b[n].y), Is.GreaterThan(30f), $"{crossings.Last()} at {at}");
                        }
                    }
                }
            }

            Assert.That(crossings, Is.EqualTo(new[] { "tunnel x fr-motorway" }));
        }

        [Test]
        public void TheCityIsBuiltInDecember1997ForAStartInJanuary1998()
        {
            foreach (TunnelTown town in Plan.Towns)
            {
                Assert.That((town.Town.BuildYear, town.Town.BuildMonth, town.Town.SaveYear, town.Town.SaveMonth), Is.EqualTo((1997, 12, 1998, 1)), town.Name);
            }
        }

        [Test]
        public void EverythingThePlanNamesExistsOnTheDayItIsBuilt()
        {
            // By the dates in the packages: the trains and each of their cars, and the terminals, depot and stations and their models.
            var assets = new Dictionary<string, AssetDefinition>();
            foreach (string pack in new[] { "core.vehicles-channel-tunnel", "core.europe-railways", "core.europe-transit" })
            {
                using ModPackage package = ModPackage.Open(Path.Combine(PackagesFolder(), pack));
                var errors = new List<string>();
                foreach (AssetDefinition a in AssetDefinition.ReadAll(package, errors)) assets[AssetDefinition.FullId(pack, a.Id)] = a;
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
            }

            ScenarioTownPlan main = Plan.Main;
            var built = new CalendarDate(main.BuildYear, main.BuildMonth, 1);
            void Exists(string id, string whose)
            {
                Assert.That(assets.TryGetValue(id, out AssetDefinition a), Is.True, $"{whose}: no {id}");
                Assert.That(AssetAvailability.ByDates(a, built), Is.True, $"{whose}: {id} is of {a.Available} to {a.Discontinued}");
            }

            foreach (TunnelShuttle shuttle in Plan.Shuttles)
            {
                string pack = "core.vehicles-channel-tunnel/";
                Exists(pack + shuttle.Train, shuttle.Train);
                string[] cars = assets[pack + shuttle.Train].Spec.Formation;
                Assert.That(cars, Is.Not.Empty, shuttle.Train);
                foreach (string car in cars.Distinct()) Exists(pack + car, shuttle.Train);
            }

            var facilities = new List<string>();
            TransportContent content = TransportContent.LoadBase(facilities);
            Assert.That(facilities, Is.Empty, string.Join("\n", facilities));
            foreach (string id in Plan.Facilities.Select(f => f.Type).Distinct())
            {
                TransportFacilityType type = content.Facilities.Find(id);
                Assert.That(type, Is.Not.Null, id);
                Assert.That(TransportEra.Open(type.FirstYear, main.BuildYear), Is.True, $"{id} is of {type.FirstYear}");
                Exists(type.AssetId, id);
            }
        }

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("the packages folder was not found");
            return null;
        }

        [Test]
        public void TheCompanyOwnsBothTerminalsAndItsLinesFitTheDepot()
        {
            Assert.That(Plan.Facilities.Where(f => f.Company).Select(f => f.Type), Is.EqualTo(new[] { "rail.shuttle.terminal", "rail.shuttle.terminal" }));
            Assert.That(Plan.Facilities[0].Beside.x, Is.LessThan(0f), "the British one first");
            Assert.That(Plan.Facilities[1].Beside.x, Is.GreaterThan(0f));
            Assert.That(Plan.Facilities.Count(f => f.Type == "rail.shuttle.depot"), Is.EqualTo(1));
            Assert.That(Plan.Shuttles.Sum(s => s.Trains), Is.LessThanOrEqualTo(6), "the depot holds six trains");
            Assert.That(TunnelTownsPlan.CompanyId, Does.Match("^[a-z0-9_-]{1,29}$"));
            Assert.That(Plan.Shuttles.All(s => s.Train.Length <= 29), Is.True, "a line keeps its train's id in 29 bytes");

            // Trains of a line an hour are as many as its round trip needs at least: 50 km each way at 140 km/h, and the time at the platforms.
            float hours = 2f * Enumerable.Range(0, Plan.Route("tunnel").Pieces).Sum(i => Plan.Route("tunnel").Curve(i).Length()) / 1000f / 140f;
            foreach (TunnelShuttle s in Plan.Shuttles) Assert.That(s.Trains * s.Minutes / 60f, Is.GreaterThan(hours + 0.5f), s.Train);
        }
    }
}
