using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Where a ready-made terminal goes for the pointer (#2128): its gate to a road on whichever side that is, clear of everything, or its tracks on from a free end.</summary>
    public class TerminalPresetPlacingTests
    {
        const string Sidings = "rail.freight.sidings", Shed = "rail.goods.shed";
        const float Local = 5f, Wide = 17f, RailRoom = 1.5f;
        static readonly string[] s_Types = { Sidings, Shed };
        static readonly float2 North = new float2(0f, 1f);

        [SetUp, TearDown]
        public void Reset() => FreightFixtures.ResetRules();

        static IReadOnlyList<DeclaredPart> Parts(string type) => TerminalLayouts.Preset(TransportCatalog.Type(type));

        static SiteLine Line(Bezier3 curve, float half)
        {
            int n = math.max(1, (int)math.ceil(curve.Length() / 3f));
            var points = new float3[n + 1];
            for (int i = 0; i <= n; i++) points[i] = curve.Position(i / (float)n);
            return new SiteLine { Points = points, HalfWidth = half };
        }

        static SiteLine Straight(float2 a, float2 b, float half) => Line(Bezier3.Line(new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y)), half);

        static PresetSurroundings Beside(params SiteLine[] roads)
        {
            var around = new PresetSurroundings();
            around.Roads.AddRange(roads);
            return around;
        }

        static float Depth(string type) => type == Sidings ? 83f : 46.5f;

        // Measured on its own, as the check of the game does it: no piece over a road or a track, and a road before the gate and the docks.
        static string Wrong(string type, PresetSurroundings around, TerminalPose pose)
        {
            float2 right = new float2(pose.Forward.y, -pose.Forward.x);
            float2 Ground(float x, float z) => pose.At + right * x + pose.Forward * z;
            foreach (DeclaredPart p in Parts(type))
            {
                if (!p.IsTrack && !p.IsGate && p.Place == LoadingPlaceKind.None && p.Store == FreightStorageKind.None) continue;
                float2 half = p.IsTrack ? new float2(p.Length / 2f, 1.7f) : p.IsGate ? new float2(2f, 3f) : new float2(p.Length, p.Width) / 2f;
                var r = new Rect2(Ground(p.X, p.Z), -pose.Forward, half);
                foreach (List<SiteLine> lines in new[] { around.Roads, around.Barriers, around.Tracks })
                {
                    foreach (SiteLine line in lines)
                    {
                        foreach (float3 q in line.Points)
                        {
                            if (HazardZones.Distance(r, q.xz) < line.HalfWidth) return $"{p.Kind} at {p.X}, {p.Z} is on {(lines == around.Tracks ? "a track" : "a road")} at {q.xz}";
                        }
                    }
                }

                foreach (Rect2 block in around.Blocks)
                {
                    if (Rect2.Overlap(r, block)) return $"{p.Kind} is on another part";
                }

                if (!p.IsGate && (p.Place == LoadingPlaceKind.None || p.Track > 0)) continue;
                float2 front = r.Centre - pose.Forward * half.y;
                float nearest = float.PositiveInfinity;
                foreach (SiteLine road in around.Roads)
                {
                    foreach (float3 q in road.Points) nearest = math.min(nearest, math.distance(q.xz, front));
                }

                if (nearest > 40f) return $"{p.Kind} has no road: {nearest} m";
            }

            return null;
        }

        static TerminalPose Put(string type, PresetSurroundings around, float2 pointer) => TerminalPresetPlacing.At(PresetOutline.Of(Parts(type)), around, pointer, North);

        static void GoodFor(string type, PresetSurroundings around, float2 pointer, string where)
        {
            TerminalPose pose = Put(type, around, pointer);
            Assert.That(Wrong(type, around, pose), Is.Null, $"{type} {where}, pointed at {pointer}, put at {pose.At} looking {pose.Forward}");
            Assert.That(pose.Fits, Is.True, where);
        }

        // Points up to 60 m off the right place, which is straight off a road at the origin that runs along.
        static IEnumerable<float2> Clicks(float2 along, float2 away, float right)
        {
            yield return away * right;
            for (int a = 0; a < 360; a += 30)
            {
                float2 d = along * math.cos(math.radians(a)) + away * math.sin(math.radians(a));
                yield return away * right + d * 30f;
                yield return away * right + d * 59f;
            }
        }

        // North, east, south and west of the street, and askew.
        [Test]
        public void ItTurnsItsGateToAStreetOnEitherSideAndAnyWay([ValueSource(nameof(s_Types))] string type, [Values(0, 90, 180, 270, 37)] int bearing, [Values(Local, Wide)] float half)
        {
            float2 away = new float2(math.sin(math.radians(bearing)), math.cos(math.radians(bearing))), along = new float2(away.y, -away.x);
            PresetSurroundings around = Beside(Straight(along * -400f, along * 400f, half));
            float right = Depth(type) + half + 0.5f;
            foreach (float2 click in Clicks(along, away, right))
            {
                GoodFor(type, around, click, $"{bearing} degrees off a street");
                TerminalPose pose = Put(type, around, click);
                if (math.dot(click, away) > 1f) Assert.That(math.dot(pose.Forward, away), Is.GreaterThan(0.999f), "on the pointer's side, its gate to the street");
                Assert.That(math.abs(math.dot(pose.At, pose.Forward)), Is.EqualTo(right).Within(0.1f), "just off it");
            }
        }

        [Test]
        public void ItStandsOffABend([ValueSource(nameof(s_Types))] string type, [Values(-120f, -60f, 60f, 120f)] float bow, [Values(Local, Wide)] float half)
        {
            // Towards the terminal or away from it.
            SiteLine road = Line(new Bezier3(new float3(-300f, 0f, -bow), new float3(-100f, 0f, bow / 3f), new float3(100f, 0f, bow / 3f), new float3(300f, 0f, -bow)), half);
            foreach (float2 click in Clicks(new float2(1f, 0f), North, Depth(type) + half)) GoodFor(type, Beside(road), click, $"at a bend of {bow} m");
        }

        [Test]
        public void ItGoesToAStreetsEnd([ValueSource(nameof(s_Types))] string type)
        {
            PresetSurroundings around = Beside(Straight(new float2(-300f, 0f), float2.zero, Local));
            foreach (float2 click in Clicks(new float2(1f, 0f), North, Depth(type) + Local)) GoodFor(type, around, click, "at a street's end");
        }

        [Test]
        public void ARailwayNearDoesNotTurnItFromTheStreet([ValueSource(nameof(s_Types))] string type, [Values(0, 45, 90, 135)] int bearing)
        {
            PresetSurroundings around = Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local));
            float2 way = new float2(math.cos(math.radians(bearing)), math.sin(math.radians(bearing))), at = new float2(0f, Depth(type) + Local);
            float2 off = new float2(way.y, -way.x) * (type == Sidings ? 260f : 140f);
            around.Tracks.Add(Straight(at + off - way * 900f, at + off + way * 900f, RailRoom));
            GoodFor(type, around, at, $"with a railway at {bearing} degrees");
            GoodFor(type, around, at + new float2(40f, 30f), $"with a railway at {bearing} degrees");
        }

        [Test]
        public void ItGivesWayToARailwayAlongTheStreet([ValueSource(nameof(s_Types))] string type)
        {
            // 60 m behind the street on the pointer's side: there is no room between them.
            PresetSurroundings around = Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local));
            around.Tracks.Add(Straight(new float2(-900f, 60f), new float2(900f, 60f), RailRoom));
            TerminalPose pose = Put(type, around, new float2(0f, type == Sidings ? -20f : 4f));
            Assert.That(Wrong(type, around, pose), Is.Null);
            Assert.That(pose.Forward.y, Is.LessThan(-0.999f), "on the other side, which is near");
        }

        [Test]
        public void ASideStreetMovesItAlong([ValueSource(nameof(s_Types))] string type)
        {
            float clear = type == Sidings ? 165f : 80f;
            PresetSurroundings around = Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local), Straight(new float2(-clear, 0f), new float2(-clear, 600f), Local));
            GoodFor(type, around, new float2(-20f, Depth(type) + Local), "by a side street");
        }

        [Test]
        public void AFreeTrackEndCountsFirstWhereBothFit([ValueSource(nameof(s_Types))] string type)
        {
            // A track that ends where the terminal's first begins, 10 m further off the street than it would stand by itself.
            DeclaredPart first = default;
            foreach (DeclaredPart p in Parts(type))
            {
                if (!p.IsTrack) continue;
                first = p;
                break;
            }

            var right = new float2(0f, Depth(type) + Local + 10f);
            float2 end = right + new float2(-first.Length / 2f, first.Z);
            PresetSurroundings around = Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local));
            around.Tracks.Add(Straight(end - new float2(600f, 0f), end, RailRoom));
            around.Ends.Add((end, new float2(1f, 0f)));
            foreach (float2 click in Clicks(new float2(1f, 0f), North, right.y))
            {
                TerminalPose pose = Put(type, around, click);
                Assert.That((pose.Fits, pose.RunsOn), Is.EqualTo((true, true)), click.ToString());
                Assert.That(Wrong(type, Beside(around.Roads[0]), pose), Is.Null);
            }

            // Run on from one that points at the street, and the gate would have no road.
            around = Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local));
            around.Ends.Add((new float2(-first.Length / 2f, 30f), new float2(0f, 1f)));
            GoodFor(type, around, new float2(0f, Depth(type) + Local), "with a track end that is no use");
        }

        [Test]
        public void ItStandsBesideAnotherTerminal([ValueSource(nameof(s_Types))] string type)
        {
            PresetSurroundings around = Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local));
            float wide = type == Sidings ? 165f : 80f;
            around.Blocks.Add(new Rect2(new float2(-2f * wide, 90f), North, new float2(wide, 70f)));
            GoodFor(type, around, new float2(-40f, Depth(type) + Local), "next to another terminal");
        }

        [Test]
        public void WithNoRoomItIsShownByTheStreet([ValueSource(nameof(s_Types))] string type)
        {
            var around = new PresetSurroundings();
            for (int i = -5; i <= 5; i++)
            {
                around.Roads.Add(Straight(new float2(-400f, i * 60f), new float2(400f, i * 60f), Local));
                around.Roads.Add(Straight(new float2(i * 60f, -400f), new float2(i * 60f, 400f), Local));
            }

            PresetOutline outline = PresetOutline.Of(Parts(type));
            TerminalPresetPlacing.At(outline, around, new float2(7f, 11f), North);
            var watch = Stopwatch.StartNew();
            TerminalPose pose = default;
            for (int i = 0; i < 20; i++) pose = TerminalPresetPlacing.At(outline, around, new float2(7f + i, 11f), North);
            TestContext.WriteLine($"{type}: {watch.Elapsed.TotalMilliseconds / 20:0.00} ms a look in a dense grid of streets");
            Assert.That(pose.Fits, Is.False);
            Assert.That(watch.Elapsed.TotalMilliseconds / 20, Is.LessThan(50.0), "while the pointer moves");
        }

        [Test]
        public void FarFromEverythingItLiesAtThePointer([ValueSource(nameof(s_Types))] string type)
        {
            TerminalPose pose = Put(type, Beside(Straight(new float2(-900f, 0f), new float2(900f, 0f), Local)), new float2(0f, 400f));
            Assert.That((pose.At.y, pose.Forward.y, pose.Fits), Is.EqualTo((400f, 1f, false)));
            Assert.That(Put(type, new PresetSurroundings(), new float2(5f, 6f)).At.x, Is.EqualTo(5f));
        }

        [Test]
        public void AMotorwayIsNoRoadForItsGate([ValueSource(nameof(s_Types))] string type)
        {
            var around = new PresetSurroundings();
            around.Barriers.Add(Straight(new float2(-900f, 0f), new float2(900f, 0f), Wide));
            Assert.That(Put(type, around, new float2(0f, Depth(type) + Wide)).Fits, Is.False);
            around.Roads.Add(Straight(new float2(-900f, 40f), new float2(900f, 40f), Local));
            GoodFor(type, around, new float2(0f, Depth(type) + 50f), "by a street along a motorway");
        }
    }
}
