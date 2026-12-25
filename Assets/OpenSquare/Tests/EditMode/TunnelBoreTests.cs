using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Bores as they are drawn and entered (#1679): outlines, joints, entrances, insides and the camera's way through them.</summary>
    public class TunnelBoreTests
    {
        sealed class Bores : ITunnelBores
        {
            public readonly List<TunnelBore> List = new List<TunnelBore>();
            public uint BoresVersion { get; set; } = 1;
            public void AddBores(List<TunnelBore> into) => into.AddRange(List);
        }

        const float Hill = 20f;

        /// <summary>The road lies at 0; a hill stands over z from 0 to 400, the ground before and after it on the road's level.</summary>
        static float Ground(float x, float z) => z > 1f && z < 399f ? Hill : 0f;

        static TunnelBore Bore(float from, float to, bool start = true, bool end = true, float x = 0f) => new TunnelBore
        {
            Path = new[] { new Vector3(x, 0f, from), new Vector3(x, 0f, to) },
            Outline = BoreOutline.Round(5f, 2f),
            Start = start ? TunnelMouth.Opens(TunnelPortalKind.Headwall) : default,
            End = end ? TunnelMouth.Opens(TunnelPortalKind.Headwall) : default,
        };

        static Bores Use(params TunnelBore[] bores)
        {
            TunnelBoreRegistry.Clear();
            var source = new Bores();
            source.List.AddRange(bores);
            TunnelBoreRegistry.Register(source);
            TunnelBoreRegistry.Refresh();
            return source;
        }

        [TearDown]
        public void Forget() => TunnelBoreRegistry.Clear();

        static readonly BoreOutline[] s_Outlines =
        {
            BoreOutline.Round(5f, 2f), BoreOutline.Box(10f, 6f, -0.5f), BoreOutline.Arched(9f, 7f, -0.4f, 4.5f), BoreOutline.Arched(18f, 8f, -0.4f, 4f),
        };

        [TestCaseSource(nameof(s_Outlines))]
        public void TheRingLiesOnTheOutline(BoreOutline o)
        {
            List<Vector2> ring = o.Ring(16);
            double area = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                Vector2 p = ring[i], q = ring[(i + 1) % ring.Count];
                Assert.That((q - p).Length(), Is.GreaterThan(1e-3f), "no point twice");
                area += (p.X * q.Y - q.X * p.Y) * 0.5;
                Assert.IsTrue(o.Grown(0.01f).Contains(p.X, p.Y));
                Assert.IsFalse(o.Grown(-0.01f).Contains(p.X, p.Y));
            }

            Assert.That(area, Is.GreaterThan(0), "counter-clockwise");
            Assert.That(area, Is.LessThanOrEqualTo(2f * o.HalfWidth * (o.Roof - o.Floor) + 0.01f));
        }

        [Test]
        public void EverySectionShapeHasItsOutline()
        {
            foreach (TunnelShape shape in Enum.GetValues(typeof(TunnelShape)))
            {
                var s = new TunnelSection { Shape = shape, Bores = 1, InnerWidth = 9f, InnerHeight = shape == TunnelShape.Circular ? 9f : 7f, CentreAbove = 2.5f };
                BoreOutline o = BoreOutline.Of(s);
                Assert.That(o.HalfWidth, Is.EqualTo(4.5f).Within(1e-4f));
                Assert.That(o.Roof, Is.EqualTo(2.5f + s.InnerHeight * 0.5f).Within(1e-4f));
                Assert.That(o.Floor, Is.EqualTo(2.5f - s.InnerHeight * 0.5f).Within(1e-4f));
            }
        }

        [Test]
        public void DaylightComesThroughJoinedBores()
        {
            TunnelBore a = Bore(0, 100, end: false), b = Bore(100, 300, start: false, end: false), c = Bore(301, 400, start: false);
            Use(a, b, c);
            Assert.That(TunnelBoreRegistry.ToDaylight(b, 0f), Is.EqualTo(100f).Within(0.1f));
            Assert.That(TunnelBoreRegistry.ToDaylight(b, 200f), Is.EqualTo(99f).Within(0.1f));
            Assert.IsTrue(TunnelBoreRegistry.TryNext(b, true, out TunnelBore next, out bool atEnd));
            Assert.AreSame(c, next);
            Assert.IsFalse(atEnd);
            Assert.IsFalse(TunnelBoreRegistry.TryNext(a, false, out _, out _), "an open mouth leads nowhere underground");
        }

        [Test]
        public void ABlindBoreHasNoDaylight()
        {
            TunnelBore a = Bore(0, 100, start: false, end: false);
            Use(a);
            Assert.IsTrue(float.IsInfinity(TunnelBoreRegistry.ToDaylight(a, 50f)));
        }

        [Test]
        public void ChangedBoresAreReadAgainOnlyWithANewVersion()
        {
            Bores source = Use(Bore(0, 400));
            uint version = TunnelBoreRegistry.Version;
            source.List.Add(Bore(0, 400, x: 20f));
            TunnelBoreRegistry.Refresh();
            Assert.AreEqual(1, TunnelBoreRegistry.All.Count);
            Assert.AreEqual(version, TunnelBoreRegistry.Version);
            source.BoresVersion++;
            TunnelBoreRegistry.Refresh();
            Assert.AreEqual(2, TunnelBoreRegistry.All.Count);
            Assert.AreNotEqual(version, TunnelBoreRegistry.Version);
        }

        [Test]
        public void APointIsFoundInItsBore()
        {
            Use(Bore(0, 400), Bore(0, 400, x: 20f));
            Assert.IsTrue(TunnelBoreRegistry.TryLocate(new Vector3(21f, 1.5f, 50f), 0f, out BoreSpot s));
            Assert.That(s.Across, Is.EqualTo(1f).Within(1e-3f));
            Assert.That(s.Along, Is.EqualTo(50f).Within(1e-3f));
            Assert.IsFalse(TunnelBoreRegistry.TryLocate(new Vector3(10f, 1.5f, 50f), 0f, out _), "between the bores");
            Assert.IsFalse(TunnelBoreRegistry.TryLocate(new Vector3(0f, 1.5f, -3f), 0f, out _), "before the mouth");
            Assert.IsTrue(TunnelBoreRegistry.NearMouth(0f, 10f));
            Assert.IsFalse(TunnelBoreRegistry.NearMouth(0f, 200f));
        }

        [Test]
        public void ItGetsDarkerInwardsAndLampsKeepTheirLevel()
        {
            float last = float.PositiveInfinity;
            for (float d = 0f; d < 200f; d += 5f)
            {
                float level = TunnelLight.Level(d, 1f, false);
                Assert.That(level, Is.LessThanOrEqualTo(last));
                last = level;
            }

            Assert.That(TunnelLight.Level(0f, 1f, true), Is.EqualTo(1f));
            Assert.That(TunnelLight.Level(500f, 1f, true), Is.EqualTo(TunnelLight.LampLevel));
            Assert.That(TunnelLight.Level(500f, 0.05f, true), Is.EqualTo(TunnelLight.LampLevel), "at night it is lighter inside than out");
        }

        // ---- Entrances ------------------------------------------------------------------

        static EntranceSite Site(TunnelPortalKind kind, BoreOutline outline, bool twin)
        {
            var site = new EntranceSite { Kind = kind, Hood = 40f, ClearHalf = 4f, Ground = (x, z) => z > 1f ? 12f : Math.Max(0f, (Math.Abs(x) - 14f) / 1.5f) };
            float gap = twin ? outline.HalfWidth + 2f : 0f;
            site.Openings.Add(new EntranceOpening { X = -gap, Outline = outline, Lining = 0.5f });
            if (twin) site.Openings.Add(new EntranceOpening { X = gap, Outline = outline, Lining = 0.5f });
            return site;
        }

        [Test]
        public void EveryKindOfEntranceLeavesEveryShapeOfBoreOpen()
        {
            var mesh = new TunnelMesh();
            foreach (TunnelPortalKind kind in Enum.GetValues(typeof(TunnelPortalKind)))
            {
                foreach (BoreOutline outline in s_Outlines)
                {
                    foreach (bool twin in new[] { false, true })
                    {
                        EntranceSite site = Site(kind, outline, twin);
                        mesh.Clear();
                        TunnelEntrances.Build(site, mesh);
                        string what = $"{kind}, {outline.HalfWidth} m, twin {twin}";
                        Assert.That(mesh.Vertices.Count, Is.GreaterThan(30), what);
                        Assert.AreEqual(mesh.Vertices.Count, mesh.Normals.Count);
                        for (int part = 0; part < TunnelMesh.Parts; part++)
                        {
                            List<int> t = mesh.Triangles[part];
                            for (int i = 0; i < t.Count; i += 3)
                            {
                                Vector3 a = mesh.Vertices[t[i]], b = mesh.Vertices[t[i + 1]], c = mesh.Vertices[t[i + 2]];
                                Assert.That(Vector3.Dot(Vector3.Cross(b - a, c - a), mesh.Normals[t[i]]), Is.GreaterThan(0f), what + ": seen from its front");
                                // Earth is drawn as the ground is, and cut open with it.
                                if (part == (int)TunnelPart.Earth) continue;
                                foreach (EntranceOpening o in site.Openings)
                                {
                                    // The way in, by the road's width and a lorry's height, is free of everything.
                                    Assert.IsFalse(MeetsWayIn(a, b, c, o), $"{what}: {(TunnelPart)part} {a} {b} {c}");
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Whether a triangle comes into the box a vehicle drives through: tried at points over it.</summary>
        static bool MeetsWayIn(Vector3 a, Vector3 b, Vector3 c, in EntranceOpening o)
        {
            for (int i = 0; i <= 12; i++)
            {
                for (int j = 0; j <= 12 - i; j++)
                {
                    Vector3 p = a + (b - a) * (i / 12f) + (c - a) * (j / 12f);
                    if (Math.Abs(p.X - o.X) < o.Outline.HalfWidth * 0.7f && p.Y > 0.1f && p.Y < o.Outline.Roof * 0.6f && p.Z > -80f && p.Z < 20f) return true;
                }
            }

            return false;
        }

        [Test]
        public void TheGroundIsCutOnlyInTheBore()
        {
            foreach (TunnelPortalKind kind in Enum.GetValues(typeof(TunnelPortalKind)))
            {
                EntranceSite site = Site(kind, s_Outlines[0], true);
                List<EntranceCut> cuts = TunnelEntrances.Cuts(site);
                Assert.AreEqual(2, cuts.Count);
                foreach (EntranceCut cut in cuts)
                {
                    Assert.That(cut.From, Is.LessThan(0f));
                    Assert.That(cut.To, Is.InRange(4f, 20f), "ends where the hill covers the crown");
                    Assert.That(cut.Opening.Outline.HalfWidth, Is.LessThan(5.5f), "never beyond the lining");
                }
            }
        }

        [Test]
        public void EarthCoversABareCrown()
        {
            // An old city: the ground behind the mouth climbs at 20 % from the road's level.
            EntranceSite site = Site(TunnelPortalKind.Headwall, s_Outlines[0], false);
            site.Ground = (x, z) => z <= 0f ? 0f : Math.Min(12f, z * 0.2f);
            var mesh = new TunnelMesh();
            TunnelEntrances.Build(site, mesh);
            float crown = TunnelEntrances.Crown(site);
            Assert.IsTrue(CoveredAt(mesh, 0f, 10.3f, crown), "above the crown where the ground is at 2 m");
            Assert.That(TunnelEntrances.Cuts(site)[0].To, Is.GreaterThan(crown / 0.2f), "the cut reaches as far as the ground is low");
        }

        static bool CoveredAt(TunnelMesh mesh, float x, float z, float above)
        {
            List<int> t = mesh.Triangles[(int)TunnelPart.Earth];
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = mesh.Vertices[t[i]], b = mesh.Vertices[t[i + 1]], c = mesh.Vertices[t[i + 2]];
                float Side(Vector3 p, Vector3 q) => (q.X - p.X) * (z - p.Z) - (q.Z - p.Z) * (x - p.X);
                float s0 = Side(a, b), s1 = Side(b, c), s2 = Side(c, a);
                bool within = (s0 >= 0f && s1 >= 0f && s2 >= 0f) || (s0 <= 0f && s1 <= 0f && s2 <= 0f);
                if (within && (a.Y + b.Y + c.Y) / 3f >= above) return true;
            }

            return false;
        }

        [Test]
        public void HoodsOfTwinBoresNeverMeet()
        {
            EntranceSite site = Site(TunnelPortalKind.VentedHood, BoreOutline.Round(4.5f, 2f), true);
            BoreOutline left = TunnelEntrances.HoodOutline(site, 0), right = TunnelEntrances.HoodOutline(site, 1);
            Assert.That(site.Openings[0].X + left.HalfWidth + 0.5f, Is.LessThanOrEqualTo(site.Openings[1].X - right.HalfWidth - 0.5f + 1e-3f));
        }

        // ---- Insides ----------------------------------------------------------------------

        [Test]
        public void TheInsideIsSeenFromInside()
        {
            TunnelBore bore = Bore(0, 400);
            bore.WalkwayLeft = bore.WalkwayRight = true;
            Use(bore);
            var vertices = new List<InsideVertex>();
            for (int i = 0; i < TunnelInsides.Sections(bore); i++)
            {
                (float from, float to) = TunnelInsides.Range(bore, i);
                TunnelInsides.Build(bore, from, to, vertices);
            }

            Assert.That(vertices.Count, Is.GreaterThan(1000));
            float nearest = float.MaxValue, furthest = 0f;
            for (int i = 0; i < vertices.Count; i += 3)
            {
                InsideVertex a = vertices[i], b = vertices[i + 1], c = vertices[i + 2];
                Assert.That(Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal), Is.GreaterThanOrEqualTo(0f));
                nearest = Math.Min(nearest, a.Light.X);
                furthest = Math.Max(furthest, a.Light.X);
            }

            Assert.That(nearest, Is.EqualTo(0f).Within(0.01f));
            Assert.That(furthest, Is.InRange(190f, 200.1f), "darkest in the middle");
        }

        [Test]
        public void AGapHasNoLiningAndNoDarkness()
        {
            TunnelBore bore = Bore(0, 100);
            bore.Gaps = new[] { (40f, 60f) };
            Use(bore);
            var vertices = new List<InsideVertex>();
            var cells = new List<DarkCell>();
            TunnelInsides.Build(bore, 0f, 100f, vertices);
            TunnelInsides.Dark(bore, 0f, 100f, cells);
            Assert.IsFalse(vertices.Exists(v => v.Position.Z > 41f && v.Position.Z < 59f));
            Assert.IsFalse(cells.Exists(c => c.A.Z >= 40f && c.B.Z <= 60f));
            Assert.IsTrue(cells.Exists(c => c.B.Z <= 40f) && cells.Exists(c => c.A.Z >= 60f));
        }

        // ---- The camera ---------------------------------------------------------------------

        [Test]
        public void AChaseCameraComesThroughTheMouthAndKeepsInTheBore()
        {
            Use(Bore(0, 400));
            // Behind a train 10 m in: the camera still before the mouth, on the straight line through it.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 1.8f, 10f), new Vector3(0, 3f, -8f), Ground, out bool inside), Is.EqualTo(1f));
            Assert.IsFalse(inside);
            // Deep in: as far as it likes along the bore.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 1.8f, 100f), new Vector3(0, 3f, 80f), Ground, out inside), Is.EqualTo(1f));
            Assert.IsTrue(inside);
            // Too high: it comes nearer and stays under the roof.
            Vector3 focus = new Vector3(0, 1.8f, 100f), wanted = new Vector3(0, 14f, 80f);
            float reach = TunnelCamera.Reach(focus, wanted, Ground, out inside);
            Vector3 at = Vector3.Lerp(focus, wanted, reach);
            Assert.That(reach, Is.InRange(0.2f, 0.45f));
            Assert.That(at.Y, Is.LessThanOrEqualTo(7f - TunnelCamera.Clearance + 1e-3f));
            Assert.IsTrue(inside);
            // To the side: not through the wall.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 1.8f, 100f), new Vector3(20f, 3f, 100f), Ground, out inside), Is.LessThan(0.25f));
        }

        [Test]
        public void ACameraOutsideDoesNotGoThroughTheRoof()
        {
            Use(Bore(0, 400));
            // Straight down from the hill: the ground stops it.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 30f, 100f), new Vector3(0, 2f, 100f), Ground, out bool inside), Is.LessThan(0.4f));
            Assert.IsFalse(inside);
            // Even where there is no ground over the roof.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 30f, 100f), new Vector3(0, 2f, 100f), (x, z) => 0f, out inside), Is.LessThan(0.9f));
            Assert.IsFalse(inside);
        }

        [Test]
        public void TheFreeCameraGoesInOnlyFromTheRoad()
        {
            TunnelBore bore = Bore(0, 400);
            Use(bore);
            var before = new Vector3(0.5f, 0f, -1f);
            var after = new Vector3(0.5f, 0f, 1f);
            Assert.IsTrue(TunnelCamera.Enters(before, after, new Vector3(0, 2f, -10f), 10f, out TunnelBore into));
            Assert.AreSame(bore, into);
            Assert.IsFalse(TunnelCamera.Enters(before, after, new Vector3(0, 30f, -10f), 35f, out _), "the camera is over the mouth");
            Assert.IsFalse(TunnelCamera.Enters(before, after, new Vector3(0, 2f, -10f), 200f, out _), "far out");
            Assert.IsFalse(TunnelCamera.Enters(new Vector3(0, Hill, -1f), new Vector3(0, Hill, 1f), new Vector3(0, Hill + 2f, -10f), 10f, out _), "over the hill");
            Assert.IsFalse(TunnelCamera.Enters(after, before, new Vector3(0, 2f, 10f), 10f, out _), "coming out");
            Assert.IsFalse(TunnelCamera.Enters(before + new Vector3(8f, 0, 0), after + new Vector3(8f, 0, 0), new Vector3(8f, 2f, -10f), 10f, out _), "beside the mouth");
        }

        [Test]
        public void TheFreeCameraGoesThroughAndOutAtTheOtherEnd()
        {
            TunnelBore a = Bore(0, 200, end: false), b = Bore(200, 400, start: false);
            Use(a, b);
            TunnelBore bore = a;
            Vector3 focus = new Vector3(0, 0, 1f);
            for (int i = 0; i < 500 && bore != null; i++)
            {
                // Always pushing against the right-hand wall as well.
                focus = TunnelCamera.Move(ref bore, focus + new Vector3(0.5f, 0f, 1f));
                if (bore == null) break;
                Assert.That(Math.Abs(focus.X), Is.LessThanOrEqualTo(4f + 1e-3f));
                Assert.That(focus.Y, Is.EqualTo(TunnelCamera.FocusHeight).Within(0.5f));
            }

            Assert.IsNull(bore, "out in the open again");
            Assert.That(focus.Z, Is.GreaterThan(400f));
        }

        [Test]
        public void TheFreeCameraCanTurnBack()
        {
            TunnelBore bore = Bore(0, 400);
            Use(bore);
            TunnelBore now = bore;
            Vector3 focus = TunnelCamera.Move(ref now, new Vector3(0, 0, 30f));
            Assert.AreSame(bore, now);
            focus = TunnelCamera.Move(ref now, focus + new Vector3(0, 0, -40f));
            Assert.IsNull(now);
            Assert.That(focus.Z, Is.LessThan(0f));
        }

        [Test]
        public void ABlindEndStopsTheCamera()
        {
            TunnelBore bore = Bore(0, 100, end: false);
            Use(bore);
            TunnelBore now = bore;
            Vector3 focus = TunnelCamera.Move(ref now, new Vector3(0, 0, 150f));
            Assert.AreSame(bore, now);
            Assert.That(focus.Z, Is.LessThanOrEqualTo(100f + 1e-3f));
        }

        [Test]
        public void EyesStayWithinTheWalls()
        {
            Use(Bore(0, 400));
            Vector3 p = TunnelCamera.Keep(new Vector3(5.5f, 1.2f, 100f), 0.3f);
            Assert.That(p.X, Is.LessThan(4.8f));
            Vector3 outside = new Vector3(40f, 1.2f, 100f);
            Assert.AreEqual(outside, TunnelCamera.Keep(outside, 0.3f));
        }

        // ---- Bores as they are drawn --------------------------------------------------------

        static List<RunningWay> Lanes(int eachWay, float width, float median)
        {
            var ways = new List<RunningWay>();
            for (int i = 0; i < eachWay; i++)
            {
                float x = median * 0.5f + (i + 0.5f) * width;
                ways.Add(new RunningWay { Offset = x, Width = width, Way = 1 });
                ways.Add(new RunningWay { Offset = -x, Width = width, Way = -1 });
            }

            return ways;
        }

        [Test]
        public void EveryLaneLiesInADrawnBoreAndTheBoresDoNotMeet()
        {
            foreach (int eachWay in new[] { 1, 2, 3 })
            {
                foreach (float median in new[] { 0f, 1f, 4f, 30f })
                {
                    foreach (int bores in new[] { 1, 2 })
                    {
                        foreach (bool service in new[] { false, true })
                        {
                            var s = new TunnelSection
                            {
                                Shape = TunnelShape.Circular, Bores = bores, InnerWidth = 10f, InnerHeight = 10f, OuterWidth = 11f, OuterHeight = 11f, Lining = 0.5f, CentreAbove = 2.5f,
                                BoreSpacing = bores > 1 ? 22f : 0f, HasService = service, ServiceInner = 4.8f, ServiceOuter = 5.6f, ServiceCentreAbove = 1.7f, ServiceOffset = bores > 1 ? 0f : 14f,
                            };
                            List<RunningWay> ways = Lanes(eachWay, 3.5f, median);
                            List<DrawnBore> drawn = TunnelLayouts.Of(s, ways);
                            string what = $"{eachWay} each way, median {median}, {bores} bores, service {service}";
                            Assert.AreEqual(bores + (service ? 1 : 0), drawn.Count, what);
                            // Without a median the wall between two bores takes 15 cm of each lane's edge; a 2.55 m lorry in a 3.5 m lane keeps clear.
                            float over = median == 0f && bores > 1 ? 0.151f : 0.001f;
                            foreach (RunningWay w in ways)
                            {
                                float half = w.Width * 0.5f - over;
                                Assert.IsTrue(drawn.Exists(d => !d.Service && w.Offset - half >= d.Offset - d.Outline.HalfWidth && w.Offset + half <= d.Offset + d.Outline.HalfWidth), what);
                            }

                            foreach (DrawnBore d in drawn)
                            {
                                if (!d.Service && bores > 1) Assert.That(d.Outline.HalfWidth, Is.LessThan(Math.Max(5f, eachWay * 1.75f + 2f) + 0.01f), what + ": no wider than its own lanes ask");
                            }

                            for (int i = 0; i < drawn.Count; i++)
                            {
                                for (int k = i + 1; k < drawn.Count; k++)
                                {
                                    Assert.That(Math.Abs(drawn[i].Offset - drawn[k].Offset), Is.GreaterThan(drawn[i].Outline.HalfWidth + drawn[k].Outline.HalfWidth), what);
                                }
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void TwoDecksHaveRoomForACarOnBothBesideEachOtherAndOneOverTheOther()
        {
            foreach (TunnelShape shape in new[] { TunnelShape.Circular, TunnelShape.Box, TunnelShape.Horseshoe })
            {
                TunnelSection s = TunnelProfiles.DoubleDeck(new RoadTunnelNeeds { Lanes = 4, LaneWidth = 3.5f }, shape);
                List<RunningWay> ways = Lanes(2, 3.5f, 1f);
                DrawnBore d = TunnelLayouts.Of(s, ways)[0];
                foreach (RunningWay w in ways)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float x = w.Offset + side * w.Width * 0.5f - d.Offset;
                        Assert.That(d.Outline.BottomAt(x), Is.LessThanOrEqualTo(0f), $"{shape}: the road lies in it at {x}");
                        Assert.That(d.Outline.TopAt(x), Is.GreaterThanOrEqualTo(s.DeckRise + s.HeightLimit), $"{shape}: the upper road, climbed, at {x}");
                    }
                }
            }
        }

        [Test]
        public void ADeckIsDrawnOnlyWhereItReachesAcross()
        {
            TunnelBore bore = Bore(0f, 400f);
            bore.Outline = BoreOutline.Box(16f, 8f, -1f);
            bore.DeckUnder = 3.1f;
            bore.DeckTop = 3.5f;
            bore.DeckFrom = 150f;
            bore.DeckTo = 260f;
            Use(bore);
            var inside = new List<InsideVertex>();
            TunnelInsides.Build(bore, 0f, 400f, inside);
            List<InsideVertex> slab = inside.FindAll(v => v.Position.Y > 3.12f && v.Position.Y < 3.48f && Math.Abs(v.Position.X) > 7.9f && Math.Abs(v.Normal.X) < 0.5f);
            Assert.IsNotEmpty(slab);
            foreach (InsideVertex v in slab) Assert.That(v.Position.Z, Is.InRange(149.9f, 260.1f));
            foreach (SharedEntrance e in SharedEntrance.Of(new List<TunnelBore> { bore })) Assert.AreEqual(0f, e.Site.Openings[0].DeckTop, "no slab in the mouths");

            // The camera keeps to its deck, and does not go through the slab.
            Assert.That(TunnelCamera.Keep(new Vector3(0f, 3.6f, 200f), 0.4f).Y, Is.EqualTo(3.9f).Within(0.01f));
            Assert.That(TunnelCamera.Keep(new Vector3(0f, 3f, 200f), 0.4f).Y, Is.EqualTo(2.7f).Within(0.01f));
            Assert.That(TunnelCamera.Keep(new Vector3(0f, 3f, 100f), 0.4f).Y, Is.EqualTo(3f).Within(0.01f));
            float reach = TunnelCamera.Reach(new Vector3(0f, 1.5f, 200f), new Vector3(0f, 6f, 200f), (x, z) => 50f, out bool within);
            Assert.IsTrue(within);
            Assert.That(1.5f + 4.5f * reach, Is.LessThan(3.1f));
        }

        [Test]
        public void TwinBoresShareAnEntranceAndOthersFarAwayDoNot()
        {
            TunnelBore a = Bore(0f, 400f, x: -6f), b = Bore(0f, 400f, x: 6f), c = Bore(2f, 400f, x: 300f);
            a.Tunnel = b.Tunnel = 7;
            List<SharedEntrance> found = SharedEntrance.Of(new List<TunnelBore> { a, b, c });
            Assert.AreEqual(4, found.Count);
            SharedEntrance twin = found.Find(e => e.Mouths.Count == 2 && e.Inward.Y > 0f);
            Assert.IsNotNull(twin);
            Assert.That(twin.Site.Openings[0].X, Is.EqualTo(-6f).Within(0.01f));
            Assert.That(twin.Site.Openings[1].X, Is.EqualTo(6f).Within(0.01f));
            Assert.AreEqual(2, found.FindAll(e => e.Mouths.Count == 2).Count, "the other end's too, seen the other way round");
            Vector3 p = twin.World(1f, 2f, 3f);
            Assert.That(Vector3.Distance(p, new Vector3(1f, 2f, 3f)), Is.LessThan(0.01f));
        }

        [Test]
        public void HolesFollowABendAndLeaveTheGroundOutsideTheBore()
        {
            var bore = new TunnelBore
            {
                Path = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, -0.5f, 20f), new Vector3(8f, -1f, 40f), new Vector3(30f, -2f, 70f) },
                Outline = BoreOutline.Round(5f, 2f), Start = TunnelMouth.Opens(TunnelPortalKind.Headwall),
            };
            SharedEntrance e = SharedEntrance.Of(new List<TunnelBore> { bore })[0];
            e.Site.Ground = (x, z) => z <= 0f ? 0f : Math.Min(20f, z * 0.2f);
            List<HolePiece> holes = e.Holes();
            Assert.That(holes.Count, Is.InRange(3, 8));
            for (float d = 0.5f; d < 34f; d += 1f)
            {
                Vector3 p = bore.At(d, out Vector2 way);
                Assert.IsTrue(holes.Exists(h => h.Cuts(p + new Vector3(0f, 1.5f, 0f))), $"{d} m in");
                Assert.IsFalse(holes.Exists(h => h.Cuts(p + new Vector3(0f, 0.01f, 0f))), "never the ground the road lies on");
                Assert.IsFalse(holes.Exists(h => h.Cuts(p + new Vector3(way.Y * 6.5f, 1.5f, -way.X * 6.5f))), "nor beside the bore");
                Assert.IsFalse(holes.Exists(h => h.Cuts(p + new Vector3(0f, 8f, 0f))), "nor over it");
            }
        }

        [Test]
        public void WhatCanBeSeenFromAPlaceGoesOnThroughTheJoints()
        {
            TunnelBore a = Bore(0f, 100f, end: false), b = Bore(100f, 200f, start: false, end: false), c = Bore(200f, 400f, start: false);
            var source = new Bores();
            source.List.AddRange(new[] { a, b, c });
            TunnelBoreRegistry.Clear();
            TunnelBoreRegistry.Register(source);
            TunnelBoreRegistry.Refresh();
            var seen = new List<(TunnelBore bore, float from, float to)>();
            TunnelBoreRegistry.Reachable(a, 80f, 150f, seen);
            Assert.AreEqual(3, seen.Count);
            Assert.That(seen.Find(s => s.bore == a).from, Is.EqualTo(0f));
            Assert.That(seen.Find(s => s.bore == b).to, Is.EqualTo(100f).Within(0.01f));
            Assert.That(seen.Find(s => s.bore == c).to, Is.EqualTo(30f).Within(0.01f));
            seen.Clear();
            TunnelBoreRegistry.Reachable(a, 20f, 50f, seen);
            Assert.AreEqual(1, seen.Count);
            TunnelBoreRegistry.Clear();
        }

        [Test]
        public void ARoomsWallsAreOpenedWhereBoresRunIntoIt()
        {
            var room = new TunnelBore { Path = new[] { new Vector3(0f, 0f, 90f), new Vector3(0f, 0f, 110f) }, Outline = BoreOutline.Box(30f, 9f, -0.5f), Room = true };
            TunnelBore through = Bore(0f, 200f);
            through.Gaps = new[] { (92f, 108f) };
            List<HolePiece> doors = HolePiece.Into(room, new[] { room, through });
            Assert.AreEqual(2, doors.Count);
            Assert.IsTrue(doors.Exists(h => h.Cuts(new Vector3(0f, 2f, 90f))));
            Assert.IsTrue(doors.Exists(h => h.Cuts(new Vector3(0f, 2f, 110f))));
            Assert.IsFalse(doors.Exists(h => h.Cuts(new Vector3(10f, 2f, 90f))));
        }
    }
}
