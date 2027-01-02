using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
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

        /// <summary>The lining behind a mouth and the earth over it went on level: in a funicular's steep bore they hung across it (#1763).</summary>
        [TestCase(0.2f)]
        [TestCase(0.5f)]
        [TestCase(-0.2f)]
        [TestCase(-0.5f)]
        public void Behind_the_mouth_of_a_steep_bore_nothing_hangs_in_it(float rise)
        {
            foreach (TunnelPortalKind kind in Enum.GetValues(typeof(TunnelPortalKind)))
            {
                foreach (BoreOutline outline in s_Outlines)
                {
                    EntranceSite site = Site(kind, outline, false);
                    // The hill climbs behind the mouth, a little slower at first than the bore's crown is high.
                    site.Ground = (x, z) => z <= 0f ? 0f : Math.Min(40f, z * 0.7f);
                    EntranceOpening o = site.Openings[0];
                    o.Rise = rise;
                    site.Openings[0] = o;
                    var mesh = new TunnelMesh();
                    TunnelEntrances.Build(site, mesh);
                    BoreOutline free = outline.Grown(-0.15f);
                    for (int part = 0; part < TunnelMesh.Parts; part++)
                    {
                        List<int> t = mesh.Triangles[part];
                        for (int i = 0; i < t.Count; i += 3)
                        {
                            Vector3 a = mesh.Vertices[t[i]], b = mesh.Vertices[t[i + 1]], c = mesh.Vertices[t[i + 2]];
                            for (int k = 0; k <= 8; k++)
                            {
                                for (int j = 0; j <= 8 - k; j++)
                                {
                                    Vector3 q = a + (b - a) * (k / 8f) + (c - a) * (j / 8f);
                                    // The entrance's own wall, some decimetres thick, is upright.
                                    if (q.Z < 1.2f) continue;
                                    Assert.IsFalse(free.Contains(q.X - o.X, q.Y - o.Y - rise * q.Z), $"{kind} {outline.HalfWidth} {(TunnelPart)part} at {q}");
                                }
                            }
                        }
                    }
                }
            }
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

        /// <summary>A slope's earth came down with its edge 0.3 m over the road, half a metre before the ground was cut open: a strip of grass across it (#1763).</summary>
        [Test]
        public void TheEarthOverASlopedEntranceLiesNowhereAcrossTheWayIn()
        {
            foreach (BoreOutline outline in s_Outlines)
            {
                foreach (bool twin in new[] { false, true })
                {
                    {
                        EntranceSite site = Site(TunnelPortalKind.Sloped, outline, twin);
                        var mesh = new TunnelMesh();
                        TunnelEntrances.Build(site, mesh);
                        List<EntranceCut> cuts = TunnelEntrances.Cuts(site);
                        List<int> t = mesh.Triangles[(int)TunnelPart.Earth];
                        Assert.That(t.Count, Is.GreaterThan(0));
                        for (int i = 0; i < t.Count; i += 3)
                        {
                            Vector3 a = mesh.Vertices[t[i]], b = mesh.Vertices[t[i + 1]], c = mesh.Vertices[t[i + 2]];
                            for (int k = 0; k <= 12; k++)
                            {
                                for (int j = 0; j <= 12 - k; j++)
                                {
                                    Vector3 p = a + (b - a) * (k / 12f) + (c - a) * (j / 12f);
                                    foreach (EntranceCut cut in cuts)
                                    {
                                        EntranceOpening o = cut.Opening;
                                        if (p.Y <= TunnelEntrances.CutFloor || !o.Outline.Contains(p.X - o.X, p.Y - o.Y)) continue;
                                        Assert.That(p.Z, Is.InRange(cut.From, cut.To), $"{outline.HalfWidth} m, twin {twin}: earth in the way in at {p}");
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>A monorail's beams run metres over the ground: the earth over its sloped entrance stopped level with them, its edge in the air (#1763).</summary>
        [TestCase(-1.5f)]
        [TestCase(-4f)]
        public void TheEarthOverASlopedEntranceComesDownToTheGroundBesideIt(float ground)
        {
            var site = new EntranceSite { Kind = TunnelPortalKind.Sloped, ClearHalf = 3f, Ground = (x, z) => z > 1f ? 12f : ground };
            site.Openings.Add(new EntranceOpening { Outline = BoreOutline.Box(9f, 4f - ground, ground), Floor = ground, Lining = 0.4f });
            var mesh = new TunnelMesh();
            TunnelEntrances.Build(site, mesh);
            List<int> t = mesh.Triangles[(int)TunnelPart.Earth];
            float front = float.PositiveInfinity;
            foreach (int i in t) front = Math.Min(front, mesh.Vertices[i].Z);
            foreach (int i in t)
            {
                Vector3 p = mesh.Vertices[i];
                if (p.Z < front + 0.01f) Assert.That(p.Y, Is.LessThan(ground + 0.05f), $"the front edge at {p}");
            }

            // And it is open to the bore's floor wherever the earth lies across the way in.
            EntranceCut cut = TunnelEntrances.Cuts(site)[0];
            Assert.That(cut.From, Is.LessThan(front));
        }

        /// <summary>The outside of one bore's lining stood in the other where the wall between them is thinner than it: dark patches on the median wall (#1763).</summary>
        [TestCase(0.3f)]
        [TestCase(0.5f)]
        [TestCase(0.8f)]
        public void NoLiningStandsInTheBoreBesideIt(float wall)
        {
            foreach (TunnelPortalKind kind in Enum.GetValues(typeof(TunnelPortalKind)))
            {
                foreach (BoreOutline outline in new[] { BoreOutline.Box(10f, 6f, -0.3f), BoreOutline.Arched(10f, 6f, -0.3f, 2f) })
                {
                    var site = new EntranceSite { Kind = kind, Hood = 20f, ClearHalf = 4f, Sealed = true, Ground = (x, z) => z > 1f ? 12f : 0f };
                    float at = outline.HalfWidth + wall * 0.5f;
                    site.Openings.Add(new EntranceOpening { X = -at, Outline = outline, Lining = 0.5f });
                    site.Openings.Add(new EntranceOpening { X = at, Outline = outline, Lining = 0.5f });
                    var mesh = new TunnelMesh();
                    TunnelEntrances.Build(site, mesh);
                    foreach (TunnelPart part in new[] { TunnelPart.Concrete, TunnelPart.Stone, TunnelPart.Steel })
                    {
                        List<int> t = mesh.Triangles[(int)part];
                        for (int i = 0; i < t.Count; i += 3)
                        {
                            Vector3 a = mesh.Vertices[t[i]], b = mesh.Vertices[t[i + 1]], c = mesh.Vertices[t[i + 2]];
                            for (int k = 0; k <= 12; k++)
                            {
                                for (int j = 0; j <= 12 - k; j++)
                                {
                                    Vector3 p = a + (b - a) * (k / 12f) + (c - a) * (j / 12f);
                                    if (p.Z < 1.2f || p.Y < 0.1f || p.Y > 3.5f) continue;   // past the wall across the mouths
                                    foreach (EntranceOpening o in site.Openings)
                                    {
                                        // Nor on the bore's own wall: the two would flicker into each other.
                                        Assert.IsFalse(Math.Abs(p.X - o.X) < o.Outline.HalfWidth + 0.1f, $"{kind}, wall {wall} m: {part} at {p}");
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Ground drawn with a sample every 8, 16 or 32 m until the fine is built lies lower beside a cutting, in the bore far past where
        /// the ground itself covers it: it is cut there too (#1763). Those pieces give way to the ones the ground itself needs.
        /// </summary>
        [Test]
        public void CoarseGroundStandingInIsCutOutOfTheBoreToo()
        {
            TunnelBore bore = Bore(0f, 200f);
            SharedEntrance e = SharedEntrance.Of(new List<TunnelBore> { bore })[0];
            float Ground(float z) => z <= 0f ? 0f : Math.Min(8f, z * 0.4f);
            e.Site.Ground = (x, z) => Ground(z);
            List<HolePiece> holes = e.Holes();
            foreach (float spacing in new[] { 8f, 16f, 32f })
            {
                // Each sample at the lowest ground within one spacing of it (TerrainLevelFloor), straight between them.
                float Sample(int k) => Ground((k - 1) * spacing);
                for (float z = 0.5f; z < 150f; z += 0.5f)
                {
                    int k = (int)(z / spacing);
                    float y = Sample(k) + (Sample(k + 1) - Sample(k)) * (z / spacing - k);
                    if (y <= 0.05f || y > bore.Outline.Roof) continue;
                    Assert.IsTrue(holes.Exists(h => h.Cuts(new Vector3(0f, y, z))), $"ground every {spacing} m, {z} m in, {y} m up");
                }
            }

            int first = holes.FindIndex(h => h.Spare);
            Assert.That(first, Is.GreaterThan(0));
            Assert.IsTrue(holes.GetRange(first, holes.Count - first).TrueForAll(h => h.Spare), "the spare ones last");
            Assert.IsFalse(holes.Exists(h => h.Cuts(new Vector3(0f, bore.Outline.Roof + 1f, 60f))), "never the ground over the bore");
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
        public void TheFreeCameraGoesIntoTheNearerOfTwoBoresFromTheMiddleOfTheirRoad()
        {
            // A bore for each direction, 3 m of wall between them: along the road's middle the way in meets that wall.
            TunnelBore left = Bore(0f, 400f, x: -6.5f), right = Bore(0f, 400f, x: 6.5f);
            Use(left, right);
            Vector3 before = new Vector3(0.4f, 0f, -2f), after = new Vector3(0.4f, 0f, 2f), camera = new Vector3(0.4f, 2f, -10f);
            Assert.IsTrue(TunnelCamera.Enters(before, after, camera, 10f, out TunnelBore into, out Vector3 start));
            Assert.AreSame(right, into, "the nearer one");
            Assert.That(start.X, Is.InRange(1.5f, 11.5f), "inside it");
            Assert.That(start.Z, Is.InRange(0f, 0.2f));
            TunnelBore now = into;
            Vector3 on = TunnelCamera.Move(ref now, start, start + new Vector3(0f, 0f, 30f));
            Assert.AreSame(right, now);
            Assert.That(on.Z, Is.GreaterThan(25f));

            // Straight at a mouth it is that bore, however near the other is; well beside both, neither.
            Assert.IsTrue(TunnelCamera.Enters(before + new Vector3(-6f, 0f, 0f), after + new Vector3(-6f, 0f, 0f), camera + new Vector3(-6f, 0f, 0f), 10f, out into, out start));
            Assert.AreSame(left, into);
            Assert.That(start.X, Is.EqualTo(-5.6f).Within(0.01f));
            Assert.IsFalse(TunnelCamera.Enters(before + new Vector3(15f, 0f, 0f), after + new Vector3(15f, 0f, 0f), camera + new Vector3(15f, 0f, 0f), 10f, out _));
        }

        [Test]
        public void LampsAreFixedToTheLiningAndShineFromWhereTheyHang()
        {
            // A two-lane road: one row under the crown. A wide road: a row over each side. By a track: on the right-hand wall.
            TunnelBore narrow = Bore(0f, 200f), wide = Bore(0f, 200f, x: 100f), rail = Bore(0f, 200f, x: 200f);
            wide.Outline = BoreOutline.Arched(18f, 8f, -0.4f, 4f);
            rail.Use = TunnelUse.MainLine;
            rail.Outline = BoreOutline.Arched(9f, 7f, -0.4f, 4.5f);
            rail.LampSpacing = 20f;
            Use(narrow, wide, rail);
            foreach ((TunnelBore bore, float x) in new[] { (narrow, 0f), (wide, 100f), (rail, 200f) })
            {
                BoreOutline o = bore.Outline;
                List<InsideVertex> lamps = Inside(bore).FindAll(v => v.Colour.W > 0.5f);
                Assert.That(lamps.Count, Is.GreaterThan(50));
                float nearest = float.MaxValue;
                foreach (InsideVertex v in lamps)
                {
                    float across = v.Position.X - x, up = v.Position.Y;
                    float gap = Math.Min(o.TopAt(across) - up, o.HalfWidthAt(up) - Math.Abs(across));
                    Assert.That(gap, Is.InRange(-0.001f, 0.45f), "inside the bore, and none hangs in the air");
                    nearest = Math.Min(nearest, gap);
                    if (bore == narrow) Assert.That(Math.Abs(across), Is.LessThan(0.25f));
                    if (bore == wide) Assert.That(Math.Abs(across), Is.InRange(3f, 5f));
                    if (bore == rail) Assert.That(across, Is.GreaterThan(3f));
                }

                Assert.That(nearest, Is.LessThan(0.03f), "it touches the lining");
                if (bore == wide) Assert.IsTrue(lamps.Exists(v => v.Position.X < x) && lamps.Exists(v => v.Position.X > x), "a row on each side");

                // The light knows where they hang, and where each piece of lining is.
                Vector2 place = TunnelInsides.LampPlace(bore, 100f);
                Assert.That(place.Y, Is.InRange(o.Roof * 0.3f, o.Roof));
                if (bore == narrow) Assert.That(place.X, Is.EqualTo(0f));
                if (bore == wide) Assert.That(place.X, Is.LessThan(-3f), "two rows");
                if (bore == rail) Assert.That(place.X, Is.GreaterThan(3f));
                InsideVertex floor = Inside(bore).Find(v => v.Normal.Y > 0.99f && v.Position.Z > 90f && v.Colour.W <= 0.5f);
                Assert.That(floor.Place.X, Is.EqualTo(floor.Position.X - x).Within(0.01f));
                Assert.That(floor.Place.Y, Is.EqualTo(floor.Position.Y).Within(0.01f));
                Assert.That(new Vector2(floor.Place.Z, floor.Place.W), Is.EqualTo(place));

                var dark = new List<DarkCell>();
                TunnelInsides.Dark(bore, 0f, 200f, dark);
                DarkCell cell = dark.Find(c => c.Spacing > 0f);
                Assert.That(cell.Spacing, Is.EqualTo(bore.LampSpacing));
                Assert.That(cell.Lamp, Is.EqualTo(place));
                Assert.That(cell.AlongB, Is.GreaterThan(cell.AlongA));
            }

            // A room has its own rows of lamps: its light is even.
            TunnelBore room = Bore(0f, 60f);
            room.Room = true;
            Assert.That(TunnelInsides.LampPlace(room, 30f), Is.EqualTo(Vector2.Zero));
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

        [TestCase(0.06f)]
        [TestCase(0.5f)]
        public void In_a_climbing_tunnel_the_camera_stands_over_the_track_not_under_it(float grade)
        {
            // A funicular's: its bed fills the lowest 0.6 m, and the track lies on it.
            TunnelBore bore = Bore(0f, 200f);
            bore.Path = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 200f * grade, 200f) };
            bore.Outline = BoreOutline.Box(5f, 4.6f, -0.6f);
            bore.FloorLevel = -0.6f;
            Use(bore);
            float High(float x, float z) => 500f;
            foreach (float way in new[] { 1f, -1f })
            {
                Vector3 focus = new Vector3(0f, 100f * grade + TunnelCamera.FocusHeight, 100f);
                float Above(float pitch, out float reach)
                {
                    double a = pitch * Math.PI / 180.0;
                    Vector3 wanted = focus + new Vector3(0f, (float)Math.Sin(a), way * (float)Math.Cos(a)) * 25f;
                    reach = TunnelCamera.Reach(focus, wanted, High, out bool inside);
                    Assert.IsTrue(inside);
                    Vector3 at = Vector3.Lerp(focus, wanted, reach);
                    return at.Y - at.Z * grade;
                }

                // Level, whichever way it looks: it comes nearer before it is under the track or in the roof.
                Assert.That(Above(1f, out _), Is.GreaterThan(0.15f), $"looking {way}");
                // Along the grade it has all its room.
                float rise = TunnelCamera.Rise(focus, new Vector2(0f, way));
                Assert.That(rise, Is.EqualTo(way * Math.Atan(grade) * 180.0 / Math.PI).Within(0.1));
                Assert.That(Above(rise + 1f, out float full), Is.GreaterThan(1f));
                Assert.That(full, Is.EqualTo(1f));
            }

            Assert.That(TunnelCamera.Rise(new Vector3(0f, 100f * grade + 1f, 100f), new Vector2(1f, 0f)), Is.EqualTo(0f).Within(0.01f), "across it");
            Assert.That(TunnelCamera.Rise(new Vector3(50f, 1f, 100f), new Vector2(0f, 1f)), Is.EqualTo(0f), "outside");
        }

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
        public void ACameraLookingAtTheGroundJustOutOfAMouthStillComesBackThroughIt()
        {
            Use(Bore(0, 400));
            // The free camera has walked out: what it looks at lies on the ground before the mouth, the camera
            // wants to be behind it, in the bore. It was held in the ground at what it looks at.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 0f, -6f), new Vector3(0, 3f, 20f), Ground, out bool inside), Is.EqualTo(1f));
            Assert.IsTrue(inside);
            // And with nothing behind it but the open road, as far as it likes.
            Assert.That(TunnelCamera.Reach(new Vector3(0, 0f, -60f), new Vector3(0, 6f, -90f), (x, z) => 0f, out inside), Is.EqualTo(1f));
            Assert.IsFalse(inside);
            // A hill behind it stops it all the same.
            Assert.That(TunnelCamera.Reach(new Vector3(30f, 0f, -6f), new Vector3(30f, 3f, 20f), Ground, out inside), Is.LessThan(0.3f));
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

        [TestCase(0.3f, 10f, 3f)]
        [TestCase(12f, 14f, 5f)]
        [TestCase(30f, 38f, 18f)]
        public void TheFreeCameraGoesInHoweverLongTheStepAndFromItsOwnAngle(float step, float distance, float height)
        {
            TunnelBore bore = Bore(0, 400);
            Use(bore);
            var from = new Vector3(0.5f, 0f, -step * 0.6f);
            Vector3 to = from + new Vector3(0f, 0f, step);
            Assert.IsTrue(TunnelCamera.Enters(from, to, new Vector3(0f, height, -distance), distance, out TunnelBore into, out Vector3 start));
            Vector3 focus = TunnelCamera.Move(ref into, start, to);
            Assert.AreSame(bore, into, "still in it after the step");
            Assert.That(focus.Z, Is.EqualTo(to.Z).Within(0.01f));
            Assert.That(focus.Y, Is.InRange(0.5f, 3f), "over the road, not on the hill");
        }

        [Test]
        public void TheHillsFootIsCutOffTheRoadBeforeTheMouth()
        {
            TunnelBore bore = Bore(0f, 200f);
            SharedEntrance e = SharedEntrance.Of(new List<TunnelBore> { bore })[0];
            e.Site.Ground = (x, z) => z <= -2f ? 0f : Math.Min(20f, (z + 2f) * 3f);
            Assert.IsTrue(e.Holes().Exists(h => h.Cuts(new Vector3(0f, 0.5f, -1.8f))));
            Assert.IsFalse(e.Holes().Exists(h => h.Cuts(new Vector3(0f, 0.5f, -4f))));
            e.Site.Ground = (x, z) => z <= 0f ? 0f : 20f;
            Assert.IsFalse(e.Holes().Exists(h => h.Cuts(new Vector3(0f, 0.5f, -1.8f))), "nothing to cut on a level approach");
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

        /// <summary>A quarter turn to the right of 120 m radius, falling 5 in 100, in two bores end to end: from the origin northwards, out towards the east.</summary>
        static TunnelBore[] FallingBend()
        {
            const float radius = 120f;
            Vector3 At(int degrees)
            {
                double a = degrees * Math.PI / 180.0;
                return new Vector3(radius - radius * (float)Math.Cos(a), -0.05f * radius * (float)a, radius * (float)Math.Sin(a));
            }

            var first = new List<Vector3>();
            var second = new List<Vector3>();
            for (int d = 0; d <= 45; d += 3) first.Add(At(d));
            for (int d = 45; d <= 90; d += 3) second.Add(At(d));
            return new[]
            {
                new TunnelBore { Path = first.ToArray(), Outline = BoreOutline.Round(5f, 2f), Start = TunnelMouth.Opens(TunnelPortalKind.Headwall) },
                new TunnelBore { Path = second.ToArray(), Outline = BoreOutline.Round(5f, 2f), End = TunnelMouth.Opens(TunnelPortalKind.Headwall) },
            };
        }

        [Test]
        public void TheFreeCameraTurnsWithABendAndGoesDownItsSlope()
        {
            TunnelBore[] bend = FallingBend();
            Use(bend);
            // Forward, forward, forward: as the key does it, along the way the view looks.
            TunnelBore bore = bend[0];
            var focus = new Vector3(0f, 0f, 0.5f);
            float yaw = 0f, lowest = 0f;
            int steps = 0;
            for (; steps < 400 && bore != null; steps++)
            {
                double a = yaw * Math.PI / 180.0;
                TunnelBore before = bore;
                Vector3 to = TunnelCamera.Move(ref bore, focus, focus + new Vector3((float)Math.Sin(a), 0f, (float)Math.Cos(a)) * 2f);
                if (bore == null) break;
                yaw += TunnelCamera.Turn(before, focus, bore, to);
                Assert.That(Vector3.Distance(new Vector3(to.X, 0f, to.Z), new Vector3(focus.X, 0f, focus.Z)), Is.GreaterThan(1.5f), $"it goes on at step {steps}, not held at the wall");
                focus = to;
                lowest = Math.Min(lowest, focus.Y);
            }

            Assert.IsNull(bore, "out at the far mouth");
            Assert.That(steps, Is.LessThan(120), "about the bend's length of 188 m in steps of 2 m");
            Assert.That(yaw, Is.EqualTo(90f).Within(4f), "the view has turned with the tunnel");
            Assert.That(lowest, Is.EqualTo(-0.05f * 120f * (float)(Math.PI / 2) + TunnelCamera.FocusHeight).Within(0.6f), "and gone down with the road");

            // Without the turn the same keys end against the outer wall.
            bore = bend[0];
            focus = new Vector3(0f, 0f, 0.5f);
            for (int i = 0; i < 400 && bore != null; i++) focus = TunnelCamera.Move(ref bore, focus, focus + new Vector3(0f, 0f, 2f));
            Assert.IsNotNull(bore, "the reason for the turn");

            // Looking back the way it came, the view turns the other way round; in a cavern and outside, not at all.
            bore = bend[1];
            Vector3 far = bend[1].Path[bend[1].Path.Length - 2], near = bend[0].Path[1];
            Assert.That(TunnelCamera.Turn(bend[1], far, bend[0], near), Is.EqualTo(-84f).Within(4f));
            Assert.AreEqual(0f, TunnelCamera.Turn(bend[0], near, null, far));
            Assert.AreEqual(0f, TunnelCamera.Turn(null, near, bend[1], far));
        }

        /// <summary>
        /// A tunnel begun below ground at a dead end, level for two pieces, then up a ramp to its only mouth: walked in from
        /// that mouth it is one tunnel to its blind end, whichever way round each piece is drawn.
        /// </summary>
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void TheFreeCameraWalksInFromTheOnlyMouthToTheDeadEnd(bool middleTurned, bool rampTurned)
        {
            Vector3[] Way(bool turned, params Vector3[] path)
            {
                if (turned) Array.Reverse(path);
                return path;
            }

            TunnelMouth mouth = TunnelMouth.Opens(TunnelPortalKind.OpenBox);
            var first = new TunnelBore { Path = new[] { new Vector3(0f, -13f, 0f), new Vector3(0f, -13f, 260f) }, Outline = BoreOutline.Box(8f, 5f, 0f) };
            var middle = new TunnelBore { Path = Way(middleTurned, new Vector3(0f, -13f, 260f), new Vector3(0f, -13f, 500f)), Outline = BoreOutline.Box(8f, 5f, 0f) };
            var ramp = new TunnelBore { Path = Way(rampTurned, new Vector3(0f, -13f, 500f), new Vector3(0f, -9.1f, 578f)), Outline = BoreOutline.Box(8f, 5f, 0f) };
            if (rampTurned) ramp.Start = mouth;
            else ramp.End = mouth;
            Use(first, middle, ramp);

            TunnelBore bore = ramp;
            var focus = new Vector3(0f, -9.1f, 577.5f);
            float yaw = 180f;
            for (int i = 0; i < 400; i++)
            {
                double a = yaw * Math.PI / 180.0;
                TunnelBore before = bore;
                Vector3 to = TunnelCamera.Move(ref bore, focus, focus + new Vector3((float)Math.Sin(a), 0f, (float)Math.Cos(a)) * 2f);
                Assert.IsNotNull(bore, $"still below ground at step {i}");
                yaw += TunnelCamera.Turn(before, focus, bore, to);
                focus = to;
            }

            Assert.AreSame(first, bore, "through both joints");
            Assert.That(focus.Z, Is.LessThan(2f), "to the dead end");
            Assert.That(focus.Y, Is.EqualTo(-13f + TunnelCamera.FocusHeight).Within(0.5f), "down the ramp to the level piece");
            Assert.That(yaw, Is.EqualTo(180f).Within(0.5f), "straight on all the way");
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
        public void InATunnelGrassTrackAndPlantedStripsLieOnASlab()
        {
            var grass = RoadPresets.Get(RoadPresets.TramTrack);
            Assert.That(grass.Lanes.Exists(l => l.Surface == Surface.Grass), Is.True);
            var below = grass.InTunnel();
            Assert.That(below, Is.Not.SameAs(grass));
            Assert.That(below.Lanes.Count, Is.EqualTo(grass.Lanes.Count));
            for (int i = 0; i < grass.Lanes.Count; i++)
            {
                var above = grass.Lanes[i].Surface;
                Assert.That(below.Lanes[i].Surface, Is.EqualTo(above == Surface.Grass ? Surface.Concrete : above), $"strip {i}");
                Assert.That(below.Lanes[i].Type, Is.EqualTo(grass.Lanes[i].Type), $"strip {i}");
                Assert.That(below.Lanes[i].Width, Is.EqualTo(grass.Lanes[i].Width), $"strip {i}");
            }

            Assert.That(grass.Lanes.Exists(l => l.Surface == Surface.Grass), Is.True, "the section above ground keeps its grass");
            Assert.That(below.InTunnel(), Is.SameAs(below), "nothing to change without grass");
        }

        [Test]
        public void BoresWithAThinWallBetweenThemAndThickLiningsShareOneEntrance()
        {
            // #1679: a street with tram tracks in a box with wire room: two cells 6.6 m wide, a 0.3 m wall between them, linings of 1.2 m.
            // Counted apart, each entrance's wall stood across the other's mouth.
            TunnelBore a = Bore(0f, 400f, x: -3.45f), b = Bore(0f, 400f, x: 3.45f);
            a.Outline = b.Outline = BoreOutline.Box(6.6f, 6f, -0.2f);
            a.Lining = b.Lining = 1.2f;
            a.Tunnel = b.Tunnel = 9;
            List<SharedEntrance> found = SharedEntrance.Of(new List<TunnelBore> { a, b });
            Assert.AreEqual(2, found.Count, "one at each end");
            foreach (SharedEntrance e in found) Assert.AreEqual(2, e.Site.Openings.Count);

            // Another tunnel's bore right over one of them is still no neighbour.
            TunnelBore over = Bore(0f, 400f, x: -3.45f);
            over.Tunnel = 10;
            Assert.AreEqual(4, SharedEntrance.Of(new List<TunnelBore> { a, b, over }).Count);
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
            Assert.That(holes.FindAll(h => !h.Spare).Count, Is.InRange(3, 8));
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

        /// <summary>
        /// The ground is drawn in squares with a strip hanging below each edge; a bore that passes under an edge has that
        /// strip cut out of it, and only there.
        /// </summary>
        [Test]
        public void TheGroundsEdgeStripsAreCutOutOfABoreThatPassesUnderThem()
        {
            // A square of ground from z 0 to 256: the bore runs under its edge at z 256, 13 m down.
            var bore = new TunnelBore
            {
                Path = new[] { new Vector3(40f, -13f, 100f), new Vector3(40f, -13f, 200f), new Vector3(40f, -13f, 252f), new Vector3(40f, -13f, 300f), new Vector3(40f, -13f, 400f) },
                Outline = BoreOutline.Box(8f, 5f, -0.2f),
            };
            var pieces = new List<HolePiece>();
            HolePiece.UnderEdges(bore, 0f, 0f, 256f, 256f, pieces);
            Assert.AreEqual(1, pieces.Count, "the straight runs by the edge are one piece");
            Assert.IsTrue(pieces[0].Cuts(new Vector3(40f, -10f, 256f)), "the strip in the bore");
            Assert.IsTrue(pieces[0].Cuts(new Vector3(43.5f, -12.9f, 256f)), "down to the floor beside the road");
            Assert.IsFalse(pieces[0].Cuts(new Vector3(40f, -7f, 256f)), "not over its roof");
            Assert.IsFalse(pieces[0].Cuts(new Vector3(46f, -10f, 256f)), "not beside it");
            Assert.IsFalse(pieces[0].Cuts(new Vector3(40f, -10f, 150f)), "not where it is far from an edge");

            // The same from the square beyond the edge, whose own strip hangs there too.
            pieces.Clear();
            HolePiece.UnderEdges(bore, 0f, 256f, 256f, 512f, pieces);
            Assert.IsTrue(pieces.Exists(h => h.Cuts(new Vector3(40f, -10f, 256f))));

            // A bore well inside the square meets no strip.
            pieces.Clear();
            HolePiece.UnderEdges(Bore(50f, 200f, x: 100f), 0f, 0f, 256f, 256f, pieces);
            Assert.IsEmpty(pieces);

            // Along an edge it is cut all the way; a bend makes a piece for each straight run, each on its own slope.
            var bent = new TunnelBore
            {
                Path = new[] { new Vector3(250f, -12f, 20f), new Vector3(254f, -11f, 60f), new Vector3(262f, -10f, 100f), new Vector3(300f, -10f, 110f), new Vector3(400f, -10f, 110f) },
                Outline = BoreOutline.Box(8f, 5f, -0.2f),
            };
            pieces.Clear();
            HolePiece.UnderEdges(bent, 0f, 0f, 256f, 256f, pieces);
            Assert.AreEqual(2, pieces.Count);
            Assert.IsTrue(pieces.Exists(h => h.Cuts(new Vector3(256f, -9f, 70f))));
            Assert.IsTrue(pieces.Exists(h => h.Cuts(new Vector3(256f, -10.5f, 50f))));
            Assert.IsFalse(pieces.Exists(h => h.Cuts(new Vector3(256f, -5.5f, 70f))), "the ground over it stays");
            Assert.IsFalse(pieces.Exists(h => h.Cuts(new Vector3(350f, -9f, 110f))));
        }

        // ---- Caverns with their own shape, ramps, lines ---------------------------------

        /// <summary>A roundabout's ring round a pillar, its road at radius 20, and an arm from the south that ends on the ring.</summary>
        static TunnelBore RingRoom(bool columns, out TunnelBore arm)
        {
            var path = new Vector3[73];
            float middle = columns ? 13f : 20f;
            for (int i = 0; i < path.Length; i++)
            {
                double a = 2.0 * Math.PI * (i % 72) / 72;
                path[i] = new Vector3((float)Math.Cos(a) * middle, 0f, (float)Math.Sin(a) * middle);
            }

            arm = Bore(-120f, -20f, end: false);
            arm.Gaps = new[] { (94f, 100f) };
            return new TunnelBore
            {
                Path = path, Closed = true, Room = true, LampSpacing = 6f, FloorLevel = -0.3f, OpenLeft = columns,
                Outline = columns ? BoreOutline.Box(26f, 7f, -0.6f) : BoreOutline.Arched(12f, 8f, -0.6f, 1.8f),
                Columns = columns ? new[] { new Vector2(8f, 0f), new Vector2(-8f, 0f) } : null,
            };
        }

        static List<InsideVertex> Inside(TunnelBore bore)
        {
            var all = new List<InsideVertex>();
            int n = TunnelInsides.Sections(bore);
            for (int i = 0; i < n; i++)
            {
                (float from, float to) = TunnelInsides.Range(bore, i);
                TunnelInsides.Build(bore, from, to, all);
            }

            return all;
        }

        [Test]
        public void ARingHasItsPillarAndLampsUnderItsRoof()
        {
            TunnelBore ring = RingRoom(false, out TunnelBore arm);
            Use(ring, arm);
            List<InsideVertex> inside = Inside(ring);
            int lamps = 0;
            bool pillar = false, outer = false;
            foreach (InsideVertex v in inside)
            {
                float r = (float)Math.Sqrt(v.Position.X * v.Position.X + v.Position.Z * v.Position.Z);
                Assert.That(r, Is.InRange(13.9f, 26.1f), "nothing in the pillar, nothing out in the rock");
                Assert.IsTrue(ring.Outline.Grown(0.05f).Contains(r - 20f, v.Position.Y), $"{v.Position} hangs in the rock");
                float outwards = (v.Position.X * v.Normal.X + v.Position.Z * v.Normal.Z) / r;
                pillar |= r < 14.1f && outwards > 0.9f;
                outer |= r > 25.9f && outwards < -0.9f;
                if (v.Colour.W > 0.5f) lamps++;
            }

            Assert.IsTrue(pillar, "the pillar's wall, seen from the ring");
            Assert.IsTrue(outer);
            Assert.That(lamps, Is.GreaterThan(100));
            var dark = new List<DarkCell>();
            for (int i = 0; i < TunnelInsides.Sections(ring); i++)
            {
                (float from, float to) = TunnelInsides.Range(ring, i);
                TunnelInsides.Dark(ring, from, to, dark);
            }

            Assert.IsNotEmpty(dark);
            // Opened for the arm, on the outer side only.
            List<HolePiece> doors = HolePiece.Into(ring, TunnelBoreRegistry.All);
            Assert.IsTrue(doors.Exists(h => h.Cuts(new Vector3(0f, 2f, -26f))));
            Assert.IsFalse(doors.Exists(h => h.Cuts(new Vector3(0f, 2f, -14f))), "the pillar stays whole");
        }

        [Test]
        public void ARingDugOutHasColumnsAndNoWallInTheMiddle()
        {
            TunnelBore ring = RingRoom(true, out TunnelBore arm);
            Use(ring, arm);
            bool column = false;
            foreach (InsideVertex v in Inside(ring))
            {
                float r = (float)Math.Sqrt(v.Position.X * v.Position.X + v.Position.Z * v.Position.Z);
                if (Math.Abs(v.Normal.Y) < 0.1f && r < 4f) Assert.That(v.Colour.W, Is.GreaterThan(0.5f), "no wall in the middle");
                column |= Math.Abs(v.Normal.Y) < 0.1f && Math.Abs(v.Position.X - 8f) < 0.6f && Math.Abs(v.Position.Z) < 0.6f;
            }

            Assert.IsTrue(column);
            TunnelBore none = null;
            Assert.IsFalse(TunnelCamera.Holds(new Vector3(8f, 2f, 0f), 0.4f, ref none, out _), "the camera does not stand in a column");
            Assert.IsTrue(TunnelCamera.Holds(new Vector3(8f, 2f, 5f), 0.4f, ref none, out _));
        }

        [Test]
        public void TheFreeCameraGoesRoundARingAndTurnsIntoItsArm()
        {
            TunnelBore ring = RingRoom(false, out TunnelBore arm);
            Use(ring, arm);
            TunnelBore now = arm;
            var focus = new Vector3(0f, 1.6f, -40f);
            for (int i = 0; i < 40; i++) focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(0f, 0f, 1f));
            Assert.AreSame(ring, now, "in from the arm");
            Assert.That(focus.Z, Is.LessThan(-14f), "held by the pillar");

            // Once round, pushing along the ring's way.
            double turned = 0, angle = Math.Atan2(focus.Z, focus.X);
            for (int i = 0; i < 80; i++)
            {
                float r = (float)Math.Sqrt(focus.X * focus.X + focus.Z * focus.Z);
                focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(-focus.Z / r, 0f, focus.X / r) * 2f);
                Assert.AreSame(ring, now, "in the ring still");
                r = (float)Math.Sqrt(focus.X * focus.X + focus.Z * focus.Z);
                Assert.That(r, Is.InRange(14.5f, 25.5f));
                double next = Math.Atan2(focus.Z, focus.X), step = next - angle;
                turned += step < -Math.PI ? step + 2 * Math.PI : step;
                angle = next;
            }

            Assert.That(turned, Is.GreaterThan(2 * Math.PI));

            // To the arm's mouth, and out by it.
            for (int i = 0; i < 400 && Math.Abs(focus.X) + Math.Max(0f, focus.Z) > 0.8f; i++)
            {
                float r = (float)Math.Sqrt(focus.X * focus.X + focus.Z * focus.Z);
                focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(-focus.Z / r, 0f, focus.X / r) * 0.5f);
            }

            for (int i = 0; i < 30; i++) focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(0f, 0f, -1f));
            Assert.AreSame(arm, now, "out into the arm");
            Assert.That(focus.Z, Is.LessThan(-35f));

            // Against the outer wall where no arm is, it stays in.
            now = ring;
            focus = TunnelCamera.Move(ref now, new Vector3(20f, 1.6f, 0f), new Vector3(60f, 1.6f, 0f));
            Assert.AreSame(ring, now, "in the ring still");
            Assert.That(focus.X, Is.LessThan(26f));
        }

        [Test]
        public void ACavernThatWidensKeepsToItsWalls()
        {
            BoreOutline narrow = BoreOutline.Arched(10f, 7f, -0.5f, 1.5f), wide = BoreOutline.Arched(24f, 9f, -0.5f, 3.6f);
            var room = new TunnelBore
            {
                Path = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 30f), new Vector3(0f, 0f, 60f) }, Shapes = new[] { narrow, BoreOutline.Lerp(narrow, wide, 0.5f), wide },
                Outline = BoreOutline.Box(24f, 9f, -0.5f), Room = true, LampSpacing = 6f, FloorLevel = -0.3f,
            };
            Use(room);
            foreach (InsideVertex v in Inside(room))
            {
                float half = 5f + 7f * v.Position.Z / 60f;
                Assert.That(Math.Abs(v.Position.X), Is.LessThanOrEqualTo(half + 0.05f));
                Assert.IsTrue(room.OutlineAt(v.Position.Z).Grown(0.1f).Contains(v.Position.X, v.Position.Y), $"{v.Position}");
            }

            TunnelBore now = room;
            Assert.That(TunnelCamera.Move(ref now, new Vector3(0f, 1.6f, 5f), new Vector3(20f, 1.6f, 5f)).X, Is.LessThan(5.6f));
            Assert.That(TunnelCamera.Move(ref now, new Vector3(0f, 1.6f, 55f), new Vector3(20f, 1.6f, 55f)).X, Is.InRange(9f, 11.5f));
        }

        [Test]
        public void ACuttingHasWallsAllAlongAsDeepAsItIs()
        {
            foreach (TunnelPortalKind kind in new[] { TunnelPortalKind.OpenBox, TunnelPortalKind.StreetRamp })
            {
                // The road climbs from 8 m deep to the street over 120 m; the cutting's sides rise one in one.
                float Road(float z) => z >= 0f ? 0f : Math.Min(8f, -z / 15f);
                var site = new EntranceSite
                {
                    Kind = kind, ClearHalf = 5f, ApproachHalf = 5f,
                    Ground = (x, z) => z > 0f ? 8f : Math.Min(8f, Road(z) + Math.Max(0f, Math.Abs(x) - 5.5f)),
                };
                site.Openings.Add(new EntranceOpening { Outline = BoreOutline.Box(10f, 6f, -0.3f), Lining = 0.4f, Floor = -0.15f });
                for (float z = 0f; z >= -160f; z -= 10f) site.Approach.Add(new Vector3(0f, Road(z), z));
                var mesh = new TunnelMesh();
                TunnelEntrances.Build(site, mesh);
                for (float z = -4f; z > -100f; z -= 8f)
                {
                    foreach (int side in new[] { -1, 1 })
                    {
                        float top = Highest(mesh, TunnelPart.Concrete, side, z);
                        float depth = 8f - Road(z);
                        Assert.That(top, Is.GreaterThanOrEqualTo(Math.Min(Road(z) + 6.5f, 8f) - 0.1f), $"{kind}: a wall {depth} m deep at {z}, side {side}");
                        Assert.That(top, Is.LessThan(10f));
                    }
                }

                Assert.That(Highest(mesh, TunnelPart.Concrete, 1, -150f), Is.EqualTo(float.NegativeInfinity), "none where the road is on the street's level");
                // Earth behind them, where the slope was dug away.
                Assert.IsNotEmpty(mesh.Triangles[(int)TunnelPart.Earth].FindAll(i => mesh.Vertices[i].Z < -20f && Math.Abs(mesh.Vertices[i].X) > 6f));
            }
        }

        /// <summary>The highest point of the faces that cross a place along the approach, on one side of the road.</summary>
        static float Highest(TunnelMesh mesh, TunnelPart part, int side, float z)
        {
            float top = float.NegativeInfinity;
            List<int> t = mesh.Triangles[(int)part];
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3 a = mesh.Vertices[t[i]], b = mesh.Vertices[t[i + 1]], c = mesh.Vertices[t[i + 2]];
                if (Math.Min(a.X * side, Math.Min(b.X * side, c.X * side)) < 4f || Math.Min(a.Z, Math.Min(b.Z, c.Z)) > z || Math.Max(a.Z, Math.Max(b.Z, c.Z)) < z) continue;
                top = Math.Max(top, Math.Max(a.Y, Math.Max(b.Y, c.Y)));
            }

            return top;
        }

        [Test]
        public void AnEntranceBeingBuiltShowsItsWorks()
        {
            int Steel(TunnelPortalKind building)
            {
                var site = new EntranceSite { Kind = TunnelPortalKind.Headwall, ClearHalf = 4f, Building = building, BuildingHood = 20f, Ground = (x, z) => z > 0f ? 20f : 0f };
                site.Openings.Add(new EntranceOpening { Outline = BoreOutline.Round(5f, 2f), Lining = 0.4f });
                var mesh = new TunnelMesh();
                TunnelEntrances.Build(site, mesh);
                foreach (int i in mesh.Triangles[(int)TunnelPart.Steel])
                {
                    Vector3 v = mesh.Vertices[i];
                    if (v.Y > 0.1f && v.Y < 5f) Assert.IsFalse(BoreOutline.Round(4.9f, 2f).Contains(v.X, v.Y), "traffic goes on");
                }

                return mesh.Triangles[(int)TunnelPart.Steel].Count;
            }

            Assert.AreEqual(0, Steel(TunnelPortalKind.Auto));
            Assert.That(Steel(TunnelPortalKind.Arch), Is.GreaterThan(0));
            Assert.That(Steel(TunnelPortalKind.Hood), Is.GreaterThan(Steel(TunnelPortalKind.Arch)), "a hood's ribs");
        }

        /// <summary>Two decks: the upper road climbs on the left over 150 m, then lies over the lower one.</summary>
        static TunnelBore Decked()
        {
            TunnelBore bore = Bore(0f, 400f);
            bore.Outline = BoreOutline.Box(16f, 8f, -0.5f);
            (bore.DeckUnder, bore.DeckTop, bore.DeckFrom, bore.DeckTo) = (3.1f, 3.5f, 150f, 400f);
            bore.Ramps = new[] { new DeckRamp { From = 0f, To = 150f, Up = new[] { 0f, 1.75f, 3.5f }, Edge = -0.5f, Side = -1, Wall = 0.4f } };
            bore.End = default;
            return bore;
        }

        [Test]
        public void ARampHasAWallTowardsTheLowerRoad()
        {
            TunnelBore bore = Decked();
            Use(bore);
            List<InsideVertex> inside = Inside(bore);
            foreach (float z in new[] { 40f, 75f, 110f, 145f })
            {
                float up = bore.Ramps[0].UpAt(z), top = 0f, foot = 9f;
                for (int i = 0; i < inside.Count; i += 3)
                {
                    InsideVertex a = inside[i], b = inside[i + 1], c = inside[i + 2];
                    if (a.Normal.X < 0.9f || Math.Abs(a.Position.X + 0.1f) > 0.01f || Math.Min(a.Position.Z, Math.Min(b.Position.Z, c.Position.Z)) > z || Math.Max(a.Position.Z, Math.Max(b.Position.Z, c.Position.Z)) < z) continue;
                    foreach (InsideVertex v in new[] { a, b, c }) (top, foot) = (Math.Max(top, v.Position.Y), Math.Min(foot, v.Position.Y));
                }

                Assert.That(foot, Is.LessThan(0f), $"from the floor at {z}");
                Assert.That(top, Is.GreaterThan(up + 0.5f), $"over the upper road at {z}");
            }

            Assert.IsTrue(inside.Exists(v => v.Normal.Z > 0.9f && Math.Abs(v.Position.Z - 150f) < 0.05f && v.Position.X < -7f && v.Position.Y < 0f), "the hollow is shut where the deck begins");
        }

        [Test]
        public void TheFreeCameraStaysOnItsDeck()
        {
            TunnelBore bore = Decked();
            Use(bore);
            foreach ((float x, float y, float over) in new[] { (-4f, 5.1f, 3.5f), (0f, 1.6f, 0f) })
            {
                TunnelBore now = bore;
                Vector3 focus = TunnelCamera.Settle(bore, new Vector3(x, over + 0.2f, 300f));
                Assert.That(focus.Y, Is.EqualTo(y).Within(0.01f), "let go of a car there");
                focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(0f, 0f, 20f));
                Assert.That(focus.Y, Is.EqualTo(y).Within(0.01f));
                focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(0f, 0f, -245f));
                Assert.AreSame(bore, now);
                Assert.That(focus.Z, Is.EqualTo(75f).Within(0.5f));
                Assert.That(focus.Y, Is.EqualTo(over > 0f ? 1.75f + 1.6f : 1.6f).Within(0.05f), "down the ramp, or beside it");
                Assert.IsTrue(over > 0f ? focus.X < -0.5f : focus.X > -0.1f, $"on its own side of the wall: {focus.X}");
            }
        }

        // ---- The lines' bores ------------------------------------------------------------

        static TunnelBore Line(TunnelUse use, TunnelSection section, float slope = 0f)
        {
            var route = new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 100f * slope, 100f), new Vector3(0f, 200f * slope, 200f) };
            var into = new List<TunnelBore>();
            LineTunnelBores.Add(use, section, DigMethod.TunnelBoring, route, TunnelPortalKind.Headwall, TunnelPortalKind.Auto, 0, into);
            return into[0];
        }

        [Test]
        public void AFunicularsStairsAreSteps()
        {
            TunnelBore bore = Line(TunnelUse.Funicular, TunnelLineProfiles.Funicular(2.6f, 3.4f, TunnelShape.Circular), 0.4f);
            Use(bore);
            int treads = 0, risers = 0;
            foreach (InsideVertex v in Inside(bore))
            {
                if (v.Position.X < 1f) continue;
                if (v.Normal.Y > 0.999f) treads++;
                if (v.Normal.Z < -0.999f && v.Position.Z > 0.5f && v.Position.Z < 199f) risers++;
            }

            Assert.That(treads, Is.GreaterThan(1000), "level, though the track is steep");
            Assert.That(risers, Is.GreaterThan(1000));
        }

        [Test]
        public void AHangingTrainsFloorAndACanalsBedAreOpenAtTheMouth()
        {
            TunnelBore hanging = Line(TunnelUse.Monorail, TunnelLineProfiles.Monorail(true, 4f, TunnelShape.Box, TunnelLayout.SingleBore, DigClass.SoftRock));
            TunnelBore straddle = Line(TunnelUse.Monorail, TunnelLineProfiles.Monorail(false, 4f, TunnelShape.Box, TunnelLayout.SingleBore, DigClass.SoftRock));
            CanalBoatSize boat = TunnelLineProfiles.CanalBoats[0];
            TunnelBore canal = Line(TunnelUse.Canal, TunnelLineProfiles.Canal(boat, false, true, TunnelShape.Box));
            float depth = TunnelLineProfiles.CanalDepth(boat);
            Assert.That(hanging.FloorAt(10f), Is.LessThan(-4.5f));
            Assert.That(hanging.WalkwayHeight, Is.EqualTo(-4.5f).Within(0.01f), "at the train's floor");
            Assert.That(canal.FloorAt(10f), Is.LessThanOrEqualTo(-depth + 0.01f), "the bed under the water");
            foreach ((TunnelBore bore, float low) in new[] { (hanging, -3f), (straddle, -1f), (canal, -depth * 0.5f) })
            {
                Use(bore);
                SharedEntrance e = SharedEntrance.Of(new List<TunnelBore> { bore })[0];
                float ground = bore.FloorAt(0f) - 0.2f;
                e.Site.Ground = (x, z) => z > 1f ? 20f : ground;   // the cutting before it is as deep
                List<HolePiece> holes = e.Holes();
                Assert.IsTrue(holes.Exists(h => h.Cuts(new Vector3(0f, low, 3f))), $"{bore.Use}: open below the running surface");
                Assert.IsFalse(holes.Exists(h => h.Cuts(new Vector3(0f, bore.FloorAt(0f) + 0.1f, 3f))), "its floor stays");
                var mesh = new TunnelMesh();
                TunnelEntrances.Build(e.Site, mesh);
                float foot = 0f;
                foreach (int i in mesh.Triangles[(int)TunnelPart.Concrete]) foot = Math.Min(foot, mesh.Vertices[i].Y);
                Assert.That(foot, Is.LessThan(bore.FloorAt(0f)), "the wall goes down past the floor");
                TunnelBore now = bore;
                Vector3 focus = TunnelCamera.Move(ref now, new Vector3(0f, 1.6f, 20f), new Vector3(0f, 1.6f, 60f));
                if (bore == canal) Assert.That(focus.Y, Is.GreaterThan(0.2f), "over the water");
                Assert.IsTrue(TunnelCamera.Holds(focus, 0.3f, ref now, out _));
            }
        }

        [Test]
        public void AFootTunnelIsBrightAndLight()
        {
            TunnelBore road = Bore(0f, 200f), foot = Bore(0f, 200f);
            foot.Use = TunnelUse.FootCycle;
            foot.Outline = BoreOutline.Box(4f, 3f, -0.2f);
            foot.LampSpacing = 5f;
            Use(road, foot);
            InsideVertex Floor(TunnelBore b) => Inside(b).Find(v => v.Normal.Y > 0.99f && v.Position.Z > 90f);
            (InsideVertex r, InsideVertex f) = (Floor(road), Floor(foot));
            Assert.That(f.Light.Z, Is.GreaterThan(1.5f * r.Light.Z));
            Assert.That(f.Colour.X, Is.GreaterThan(r.Colour.X));
            Assert.That(TunnelLight.Level(80f, 0f, true, TunnelLight.Lamps(TunnelUse.FootCycle)), Is.GreaterThan(1.5f * TunnelLight.Level(80f, 0f, true)));
        }

        [Test]
        public void AWallClosesTheStepFromAWideBoreToANarrowOne()
        {
            TunnelBore wide = Bore(0f, 100f, end: false), narrow = Bore(100f, 200f, start: false);
            wide.Outline = BoreOutline.Round(8f, 3f);
            Use(wide, narrow);
            List<InsideVertex> collar = Inside(wide).FindAll(v => v.Normal.Z < -0.99f && Math.Abs(v.Position.Z - 100f) < 0.01f);
            Assert.IsNotEmpty(collar);
            foreach (InsideVertex v in collar) Assert.IsFalse(narrow.Outline.Grown(-0.15f).Contains(v.Position.X, v.Position.Y), "the way on stays open");
            Assert.IsEmpty(Inside(narrow).FindAll(v => v.Normal.Z > 0.99f && Math.Abs(v.Position.Z - 100f) < 0.01f));
        }

        [Test]
        public void TheFreeCameraGoesThroughAStationAndOnIntoTheTunnel()
        {
            TunnelBore bore = Bore(0f, 400f);
            var hall = new StationHall { Path = new[] { new Vector3(0f, 0f, 150f), new Vector3(0f, 0f, 250f) }, Left = -10f, Right = 10f, Floor = -0.3f, Roof = 8f, PlatformRight = 3f, PlatformHeight = 0.9f };
            List<TunnelBore> rooms = StationRooms.Cut(new[] { bore }, new[] { hall });
            Assert.AreEqual(1, rooms.Count);
            Use(bore, rooms[0]);
            List<HolePiece> doors = HolePiece.Into(rooms[0], TunnelBoreRegistry.All);
            Assert.IsTrue(doors.Exists(h => h.Cuts(new Vector3(0f, 2f, 150f))) && doors.Exists(h => h.Cuts(new Vector3(0f, 2f, 250f))), "both end walls are open");
            TunnelBore now = bore;
            var focus = new Vector3(0f, 1.6f, 100f);
            bool within = false;
            for (int i = 0; i < 50; i++)
            {
                float side = focus.Z > 190f && focus.Z < 210f ? 2f : focus.Z > 210f && focus.X > 0f ? -1f : 0f;
                focus = TunnelCamera.Move(ref now, focus, focus + new Vector3(side, 0f, 4f));
                Assert.IsNotNull(now);
                within |= now == rooms[0] && focus.X > 5.5f;
            }

            Assert.IsTrue(within, "about the hall, further than the bore is wide");
            Assert.AreSame(bore, now);
            Assert.That(focus.Z, Is.EqualTo(300f).Within(2f));
        }
    }
}
