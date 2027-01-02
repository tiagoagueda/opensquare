using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The paved ground of a goods terminal (#2068): its surfaces by kind, their heights, and the lorries' way from the gate. Plain .NET.</summary>
    public class TerminalGroundTests
    {
        [SetUp]
        public void SetUp()
        {
            FreightFixtures.ResetRules();
            RailRules.Current = null;
            PlatformRules.Current = null;
        }

        // ---- a terminal by hand: the gate at the bottom looking down at its road, tracks along X above ----------

        static CrossSection Section() => RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current, 1435));

        static PlatformTrack Track(float x0, float x1, float z, float y = 0f) =>
            PlatformTrack.Of(Bezier3.Line(new float3(x0, y, z), new float3(x1, y, z)), Section());

        static TerminalSite Site(float gateZ = -40f)
        {
            var site = new TerminalSite();
            site.Gates.Add(FreightPartChecks.GateGround(new float2(0f, gateZ), new float2(0f, -1f), 1));
            site.Roads.Add(new SiteLine { Points = new[] { new float3(-400f, 0f, gateZ - 12f), new float3(400f, 0f, gateZ - 12f) }, HalfWidth = 5f });
            return site;
        }

        /// <summary>A track's line, which lorries may cross but at its ends.</summary>
        static SiteLine Line(PlatformTrack t, bool crossable = true)
        {
            var points = new List<float3>();
            for (int i = 0; i <= 40; i++) points.Add(t.Curve.Position(i / 40f));
            return new SiteLine { Points = points.ToArray(), HalfWidth = t.Section.HalfWidth, Crossable = crossable, CrossFrom = 8f, CrossTo = t.Length - 8f };
        }

        static PavedPart Place(LoadingPlaceKind kind, PlatformTrack track, float from, float to, int side, float width) => new PavedPart
        {
            Surface = TerminalPaving.Under(kind), Open = TerminalPaving.IsOpen(kind), Served = TerminalPaving.IsServed(kind), Track = track, From = from, To = to, Side = side, Width = width,
            Ramp = kind == LoadingPlaceKind.RollingRoadRamp, Doors = TerminalPaving.HasDoors(kind),
        };

        static PavedPart Store(FreightStorageKind kind, float x, float z, float length, float width) => new PavedPart
        {
            Surface = TerminalPaving.Under(kind), Open = TerminalPaving.IsOpen(kind), Served = TerminalPaving.IsServed(kind), Doors = TerminalPaving.HasDoors(kind),
            Ground = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(length, width) * 0.5f),
        };

        // ---- what is true of every terminal -----------------------------------------------------------------

        static bool Near(float2 p, Rect2 r, float margin) => r.Contains(p, margin);

        /// <summary>No way on a block, a road, or a building; over tracks only at its crossings, square to them and where that is allowed.</summary>
        static void CheckWays(TerminalSite site, TerminalGround ground)
        {
            foreach (PavedPatch patch in ground.Patches.Where(p => p.Way))
            {
                for (int u = 0; u <= 4; u++)
                {
                    for (int v = 0; v <= 4; v++)
                    {
                        float2 p = math.lerp(math.lerp(patch.Ring[0], patch.Ring[1], u / 4f), math.lerp(patch.Ring[3], patch.Ring[2], u / 4f), v / 4f);
                        foreach (Rect2 b in site.Blocks) Assert.That(Near(p, b, -0.1f), Is.False, $"{p} is on the block at {b.Centre}");
                        foreach (SiteLine road in site.Roads) Assert.That(TerminalGround.DistanceTo(road, p), Is.GreaterThan(road.HalfWidth - 0.1f), $"{p} is on a road");
                        foreach (PavedPart part in site.Parts.Where(o => !o.Open))
                        {
                            foreach (Rect2 r in part.Rects) Assert.That(Near(p, r, -0.5f), Is.False, $"{p} is in the building at {r.Centre}");
                        }

                        foreach (SiteLine track in site.Tracks)
                        {
                            if (TerminalGround.DistanceTo(track, p) > 1.2f) continue;
                            Assert.That(ground.Crossings.Any(c => math.distance(c.At, p) < 5f), Is.True, $"{p} is on a track without a crossing");
                            Assert.That(patch.Top(p), Is.EqualTo(TerminalGround.CrossingTop).Within(0.011f + math.abs(HeightOn(track, p))), $"{p}: the top of the rails shows");
                        }
                    }
                }
            }

            foreach (WayCrossing c in ground.Crossings)
            {
                SiteLine track = site.Tracks.OrderBy(t => TerminalGround.DistanceTo(t, c.At)).First();
                Assert.That(track.Crossable, Is.True);
                float2 along = math.normalize(track.Points[track.Points.Length - 1].xz - track.Points[0].xz);
                Assert.That(math.abs(math.dot(along, c.Along)), Is.LessThan(0.35f), "nearly square to the track");
                float at = math.distance(track.Points[0].xz, c.At);
                Assert.That(at, Is.InRange(track.CrossFrom, track.CrossTo));
            }
        }

        static float HeightOn(SiteLine track, float2 p) => track.Points.OrderBy(q => math.distance(q.xz, p)).First().y;

        static bool Ends(TerminalGround ground, PavedPart at, float within = 1.5f) =>
            ground.Ways.Any(w => at.Rects.Any(r => Near(w[w.Count - 1], r, within) || Near(w[0], r, within)));

        static string Told(TerminalGround g) =>
            string.Join("\n", g.Ways.Select(w => string.Join(" ", w.Select(p => $"({p.x:0.#},{p.y:0.#})")))) + "\ncrossings " + string.Join(" ", g.Crossings.Select(c => $"({c.At.x:0.#},{c.At.y:0.#})")) +
            $"\nunreached {g.Unreached}";

        // ---- the surfaces ------------------------------------------------------------------------------------

        [Test]
        public void EveryKindThatIsDrawnHasASurfaceOfThePalette()
        {
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn)
            {
                string surface = TerminalPaving.Under(kind);
                if (kind == LoadingPlaceKind.ParcelPlatform) Assert.That(surface, Is.Null, "it stands on a platform");
                else Assert.That(SurfaceMaterials.Of(surface), Is.Not.Null, kind.ToString());
            }

            for (int i = 1; i < FreightStorageKinds.Count; i++) Assert.That(SurfaceMaterials.Of(TerminalPaving.Under((FreightStorageKind)i)), Is.Not.Null, ((FreightStorageKind)i).ToString());
            Assert.That(TerminalPaving.Under(LoadingPlaceKind.ContainerPad), Is.EqualTo(SurfaceMaterials.Concrete), "heavy: containers");
            Assert.That(TerminalPaving.Under(LoadingPlaceKind.TrailerTransfer), Is.EqualTo(SurfaceMaterials.Concrete), "heavy: trailers");
            Assert.That(TerminalPaving.Under(LoadingPlaceKind.TimberYard), Is.EqualTo(SurfaceMaterials.Gravel));
            Assert.That(TerminalPaving.Under(FreightStorageKind.CarPark), Is.EqualTo(SurfaceMaterials.Asphalt));
        }

        [Test]
        public void APlaceBesideATrackCoversItsGroundAtTheTracksHeight()
        {
            TerminalSite site = Site();
            PlatformTrack track = Track(-100f, 100f, 20f, 1f);
            PavedPart pad = Place(LoadingPlaceKind.ContainerPad, track, 50f, 150f, 1, 20f);   // its right is -Z
            site.Parts.Add(pad);
            TerminalGround g = TerminalGround.Build(site);
            List<PavedPatch> under = g.Patches.Where(p => p.Surface == SurfaceMaterials.Concrete).ToList();
            Assert.That(under.Sum(p => SurfaceGeometry.Area(p.Ring)), Is.EqualTo(100.0 * 20.0).Within(1.0));
            foreach (PavedPatch p in under)
            {
                foreach (float2 c in p.Ring) Assert.That(p.Top(c), Is.EqualTo(1f + TerminalGround.Lift).Within(1e-3), "where its machines stand, over ground a metre lower");
            }

            SurfaceMesh mesh = g.Lay(float2.zero).Surfaces[SurfaceMaterials.Concrete];
            Assert.That(mesh.Positions.Min(p => p.y), Is.EqualTo(-0.1f).Within(0.01), "its edges go down to the ground");
            Assert.That(mesh.Positions.Count, Is.EqualTo(mesh.Uvs.Count));
            CheckWays(site, g);
            Assert.That(Ends(g, pad), Is.True, Told(g));
            PavedPatch last = g.Patches.Last(p => p.Way);
            Assert.That(last.Top(g.Ways[0][g.Ways[0].Count - 1]), Is.EqualTo(1f + last.Lift).Within(0.02f), "the way has climbed to it");
        }

        [Test]
        public void TheGroundIsFollowedOnASlope()
        {
            TerminalSite site = Site();
            site.Height = p => p.x * 0.04f + math.sin(p.y * 0.1f) * 0.3f;
            site.Parts.Add(Store(FreightStorageKind.ContainerStack, 0f, 10f, 60f, 20f));
            TerminalGround g = TerminalGround.Build(site);
            Assert.That(g.Unreached, Is.Zero, Told(g));
            foreach (KeyValuePair<string, SurfaceMesh> m in g.Lay(float2.zero).Surfaces)
            {
                for (int i = 0; i < m.Value.Triangles.Count; i += 3)
                {
                    float3 middle = (m.Value.Positions[m.Value.Triangles[i]] + m.Value.Positions[m.Value.Triangles[i + 1]] + m.Value.Positions[m.Value.Triangles[i + 2]]) / 3f;
                    Assert.That(middle.y - site.Height(middle.xz), Is.InRange(0.02f, 0.2f), $"{m.Key} at {middle}: over the ground and under the paving of a road");
                }
            }
        }

        [Test]
        public void WhatLiesOnSomethingHasALevelOfItsOwn()
        {
            TerminalSite site = Site();
            site.Parts.Add(Store(FreightStorageKind.ContainerStack, 0f, 10f, 60f, 20f));
            site.Parts.Add(Store(FreightStorageKind.CarPark, 60f, -10f, 30f, 20f));
            TerminalGround g = TerminalGround.Build(site);
            for (int i = 0; i < g.Patches.Count; i++)
            {
                for (int k = 0; k < i; k++)
                {
                    PavedPatch a = g.Patches[i], b = g.Patches[k];
                    if (a.Of != b.Of && SurfaceGeometry.Overlap(a.Ring, b.Ring)) Assert.That(a.Level, Is.Not.EqualTo(b.Level), $"{a.Surface} on {b.Surface}");
                }
            }

            Assert.That(SurfaceMesher.GroundLift + TerminalGround.MaxLevel * SurfaceMesher.LevelLift, Is.LessThan(0.25f - 0.05f), "all of it under the roads' paving and the tracks' ballast");
        }

        [Test]
        public void TheGateIsPavedToItsRoad()
        {
            TerminalSite site = Site();
            TerminalGround g = TerminalGround.Build(site);
            Assert.That(g.Patches.Any(p => SurfaceGeometry.Contains(p.Ring, new float2(0f, -40f))), Is.True, "the gate");
            Assert.That(g.Patches.Any(p => SurfaceGeometry.Contains(p.Ring, new float2(0f, -45f))), Is.True, "in front of it");
            Assert.That(g.Patches.Any(p => SurfaceGeometry.Contains(p.Ring, new float2(0f, -47.2f))), Is.True, "and up to the road's edge at -47");
            Assert.That(g.Patches.Any(p => SurfaceGeometry.Contains(p.Ring, new float2(0f, -49f))), Is.False, "not over it");
            Assert.That(g.Ways, Is.Empty, "there is nowhere to go");
        }

        // ---- the way -----------------------------------------------------------------------------------------

        [Test]
        public void TheWayGoesRoundABuilding()
        {
            TerminalSite site = Site();
            PavedPart pad = Place(LoadingPlaceKind.ContainerPad, Track(-100f, 100f, 40f), 50f, 150f, 1, 20f);
            site.Parts.Add(pad);
            site.Blocks.Add(new Rect2(new float2(0f, -5f), new float2(0f, 1f), new float2(25f, 8f)));
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            Assert.That(Ends(g, pad) && g.Unreached == 0, Is.True, Told(g));
            Assert.That(g.Ways[0][0], Is.EqualTo(site.Gates[0].Centre), "from the gate");
        }

        [Test]
        public void TheWayCrossesTheTerminalsOwnTrackSquare()
        {
            TerminalSite site = Site();
            PlatformTrack near = Track(-150f, 150f, 10f), far = Track(-150f, 150f, 14.5f);
            site.Tracks.Add(Line(near));
            site.Tracks.Add(Line(far));
            PavedPart pad = Place(LoadingPlaceKind.ContainerPad, far, 100f, 200f, -1, 20f);
            site.Parts.Add(pad);
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            Assert.That(g.Crossings.Count, Is.EqualTo(2), Told(g));
            Assert.That(Ends(g, pad), Is.True, Told(g));
        }

        /// <summary>A terminal whose gate has a place lorries do not drive onto close to the ground behind it, and a container stack further on.</summary>
        static TerminalSite WithAPlaceByTheGate(float2 corner, float2 size)
        {
            TerminalSite site = Site();
            float rear = -40f + site.Gates[0].HalfSize.y;
            site.Parts.Add(new PavedPart { Surface = SurfaceMaterials.Concrete, Served = true, Ground = new Rect2(new float2(corner.x, rear + corner.y) + size * 0.5f, new float2(0f, 1f), size * 0.5f) });
            site.Parts.Add(Store(FreightStorageKind.ContainerStack, -40f, 20f, 40f, 20f));
            return site;
        }

        [TestCase(3.1f, 1f)]
        [TestCase(-15.1f, 1f)]
        [TestCase(3.1f, 3f)]
        public void APlaceCloseBesideTheGateDoesNotEndTheSearch(float x, float z)
        {
            TerminalSite site = WithAPlaceByTheGate(new float2(x, z), new float2(12f, 20f));
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            Assert.That(Ends(g, site.Parts[1]), Is.True, Told(g));
            Assert.That(g.Unreached, Is.Zero, Told(g));
        }

        [Test]
        public void APlaceByTheGateThatNoLorryGetsToDoesNotEndTheSearch()
        {
            TerminalSite site = WithAPlaceByTheGate(new float2(3.1f, 1f), new float2(0.8f, 20f));
            // A running line right behind it: no lorry may come so near.
            float rear = -40f + site.Gates[0].HalfSize.y;
            site.Tracks.Add(new SiteLine { Points = new[] { new float3(7f, 0f, rear + 1f), new float3(7f, 0f, rear + 21f) }, HalfWidth = 2.5f });
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            Assert.That(Ends(g, site.Parts[1]), Is.True, Told(g));
        }

        [Test]
        public void WhereAPlaceIsRightBehindTheGateTheWayTurnsAsSoonAsThereIsRoom()
        {
            var room = new List<string>();
            for (float ahead = 3.5f; ahead <= 9f; ahead += 0.25f)
            {
                TerminalSite site = WithAPlaceByTheGate(new float2(-6f, ahead), new float2(12f, 8f));
                TerminalGround g = TerminalGround.Build(site);
                CheckWays(site, g);
                room.Add($"{ahead:0.00}: {(Ends(g, site.Parts[0]) ? "it" : "-")} {(Ends(g, site.Parts[1]) ? "the other" : "-")}");
                if (ahead >= 6.5f) Assert.That(g.Unreached, Is.Zero, Told(g));
            }

            TestContext.WriteLine(string.Join("\n", room));
        }

        [Test]
        public void TheWayGoesRoundTheEndOfARunningLine()
        {
            TerminalSite site = Site();
            PlatformTrack track = Track(-150f, 60f, 10f);
            site.Tracks.Add(Line(track, crossable: false));
            PavedPart pad = Place(LoadingPlaceKind.TimberYard, track, 100f, 200f, -1, 20f);
            site.Parts.Add(pad);
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            Assert.That(g.Crossings, Is.Empty);
            Assert.That(Ends(g, pad), Is.True, Told(g));
            Assert.That(g.Ways[0].Max(p => p.x), Is.GreaterThan(60f));
        }

        [Test]
        public void WhereNoClearWayExistsThereIsNone()
        {
            TerminalSite site = Site();
            PlatformTrack track = Track(-300f, 300f, 10f);
            site.Tracks.Add(Line(track, crossable: false));
            site.Parts.Add(Place(LoadingPlaceKind.ContainerPad, track, 250f, 350f, -1, 20f));
            TerminalGround g = TerminalGround.Build(site);
            Assert.That(g.Ways, Is.Empty, Told(g));
            Assert.That(g.Crossings, Is.Empty);
            Assert.That(g.Unreached, Is.EqualTo(1));
            Assert.That(g.Patches.Count(p => p.Surface == SurfaceMaterials.Concrete), Is.GreaterThan(0), "the place itself is paved all the same");

            site.Tracks[0].Crossable = true;
            site.Tracks[0].CrossTo = 600f;
            Assert.That(TerminalGround.Build(site).Ways, Is.Not.Empty, "over a track of its own there is one");
            for (int i = 0; i < site.Tracks[0].Points.Length; i++) site.Tracks[0].Points[i].y = 2f;
            Assert.That(TerminalGround.Build(site).Ways, Is.Empty, "but not over one on a bank two metres high");

            for (int i = 0; i < site.Tracks[0].Points.Length; i++) site.Tracks[0].Points[i].y = 0f;
            site.Closed = p => p.y > -25f && p.y < -15f;
            Assert.That(TerminalGround.Build(site).Ways, Is.Empty, "nor through water");
        }

        [Test]
        public void ARollingRoadsLorriesComeFromBehindItsTrackWhichStaysInSight()
        {
            TerminalSite site = Site();
            PlatformTrack track = Track(-150f, 60f, 10f);
            track.EndDeadEnd = true;
            site.Tracks.Add(Line(track));
            PavedPart ramp = Place(LoadingPlaceKind.RollingRoadRamp, track, 180f, 210f, 0, 14f);
            site.Parts.Add(ramp);
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            Assert.That(g.Unreached, Is.Zero, Told(g));
            float2 end = g.Ways[0][g.Ways[0].Count - 1];
            Assert.That(end.x, Is.GreaterThan(60f), "behind the end of the track");
            foreach (PavedPatch p in g.Patches)
            {
                foreach (float2 c in new[] { new float2(40f, 10f), new float2(55f, 10f) })
                {
                    if (SurfaceGeometry.Contains(p.Ring, c)) Assert.That(p.Top(c), Is.LessThan(0.25f - 0.05f), "under the ballast");
                }
            }

            Assert.That(g.Patches.Any(p => SurfaceGeometry.Contains(p.Ring, new float2(66f, 10f))), Is.True, "the ground behind it is paved");
        }

        [Test]
        public void ADockIsServedFromTheSideAwayFromItsTrack()
        {
            TerminalSite site = Site();
            PlatformTrack track = Track(-150f, 150f, 30f);
            site.Tracks.Add(Line(track));
            PavedPart dock = Place(LoadingPlaceKind.GoodsDockRail, track, 100f, 200f, 1, 20f);
            site.Parts.Add(dock);
            TerminalGround g = TerminalGround.Build(site);
            CheckWays(site, g);
            float2 end = g.Ways[0][g.Ways[0].Count - 1];
            Assert.That(end.y, Is.LessThan(30f - 20f), Told(g));
        }

        [Test]
        public void TheKeyChangesWithWhatStandsThereAndNothingElse()
        {
            TerminalSite a = Site(), b = Site();
            Assert.That(a.Key(), Is.EqualTo(b.Key()));
            b.Blocks.Add(new Rect2(new float2(5f, 5f), new float2(0f, 1f), new float2(2f, 2f)));
            Assert.That(a.Key(), Is.Not.EqualTo(b.Key()));
        }

        // ---- the ready-made terminals -------------------------------------------------------------------------

        static readonly string[] s_Yards = { "rail.freight.sidings", "rail.goods.shed" };

        static TerminalSite ReadyMade(string id)
        {
            IReadOnlyList<DeclaredPart> parts = TerminalLayouts.Preset(OpenSquare.Core.Transport.TransportCatalog.Type(id));
            Assert.That(parts, Is.Not.Empty, id);
            var site = new TerminalSite();
            var tracks = new List<PlatformTrack>();
            foreach (DeclaredPart p in parts.Where(p => p.IsTrack))
            {
                PlatformTrack t = Track(p.X - p.Length / 2f, p.X + p.Length / 2f, p.Z);
                t.EndDeadEnd = true;
                tracks.Add(t);
                site.Tracks.Add(Line(t));
            }

            foreach (DeclaredPart p in parts)
            {
                var ground = new Rect2(new float2(p.X, p.Z), new float2(0f, -1f), new float2(p.HalfExtent.x, p.HalfExtent.z));
                if (p.IsGate)
                {
                    site.Gates.Add(FreightPartChecks.GateGround(new float2(p.X, p.Z), new float2(0f, -1f), p.Count));
                    site.Roads.Add(new SiteLine { Points = new[] { new float3(-400f, 0f, p.Z - 15f), new float3(400f, 0f, p.Z - 15f) }, HalfWidth = 5f });
                }
                else if (p.Store != FreightStorageKind.None)
                {
                    site.Parts.Add(Store(p.Store, p.X, p.Z, p.Length, p.Width));
                }
                else if (p.Place != LoadingPlaceKind.None && p.Track > 0)
                {
                    DeclaredPart on = parts.Where(t => t.IsTrack).ElementAt(p.Track - 1);
                    (float from, float to, int side) = TerminalLayouts.Stretch(p, on);
                    site.Parts.Add(Place(p.Place, tracks[p.Track - 1], from, to, side, p.Width));
                }
                else if (p.Place != LoadingPlaceKind.None)
                {
                    site.Parts.Add(new PavedPart { Surface = TerminalPaving.Under(p.Place), Ground = ground, FacesRoad = p.Place == LoadingPlaceKind.GoodsDockRoad });
                }
            }

            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach (DeclaredPart p in parts)
            {
                float2 at = new float2(p.X, p.Z), half = new float2(p.Length, p.Width) * 0.5f;
                box = new float4(math.min(box.xy, at - half), math.max(box.zw, at + half));
            }

            site.Box = new float4(box.xy - 45f, box.zw + 45f);   // as the game takes it
            return site;
        }

        [TestCaseSource(nameof(s_Yards))]
        public void AReadyMadeTerminalHasAWayToEveryPlace(string id)
        {
            TerminalSite site = ReadyMade(id);
            TerminalGround g = TerminalGround.Build(site);
            TestContext.WriteLine(Told(g));
            CheckWays(site, g);
            Assert.That(g.Unreached, Is.Zero, Told(g));
        }

        // ---- on a copy of the ground, off the main thread -------------------------------------------------------

        /// <summary>Ground as a map keeps it: samples 8 m apart, and finer ones on top where something was built. Water south of a line.</summary>
        sealed class Ground
        {
            const float Cell = 8f, Half = 1024f;
            const int Side = 257;
            readonly float[] m_Coarse = new float[Side * Side];
            public readonly TerrainDetail Detail = new TerrainDetail(-Half, -Half, Half * 2f, Half * 2f, Cell);
            public float Shore = float.NegativeInfinity;

            public Ground()
            {
                for (int k = 0; k < m_Coarse.Length; k++) m_Coarse[k] = 0.25f * math.sin(k % Side * 0.35f) + 0.2f * math.cos(k / Side * 0.5f);
            }

            /// <summary>A little unevenness a metre apart, as on graded ground.</summary>
            public void Grade(float4 box)
            {
                for (int z = (int)box.y; z <= (int)box.w; z++)
                {
                    for (int x = (int)box.x; x <= (int)box.z; x++) Detail.SetResidual(TerrainDetail.OneMetre, x + (int)Half, z + (int)Half, 0.03f * math.sin(x * 0.7f) * math.cos(z * 0.9f));
                }
            }

            public float At(float2 p)
            {
                float2 g = (p + Half) / Cell;
                int i = math.clamp((int)g.x, 0, Side - 2), j = math.clamp((int)g.y, 0, Side - 2), k = j * Side + i;
                float u = g.x - i, v = g.y - j;
                return math.lerp(math.lerp(m_Coarse[k], m_Coarse[k + 1], u), math.lerp(m_Coarse[k + Side], m_Coarse[k + Side + 1], u), v) + Detail.ResidualAt(p.x, p.y);
            }

            public GroundSnapshot In(float4 box)
            {
                GroundSnapshot copy = Begin(box);
                Assert.That(copy.Take(), Is.True);
                return copy;
            }

            public GroundSnapshot Begin(float4 box) => new GroundSnapshot(box, new float2(-Half, -Half), At, b =>
            {
                int fine = Detail.FinestSpacingIn(b.x, b.y, b.z, b.w);
                return fine > 0 ? TerrainDetail.Metres(fine) : Cell;
            }, p => p.y < Shore);
        }

        [Test]
        public void TheCopyOfTheGroundIsTheGround()
        {
            var ground = new Ground { Shore = -60f };
            ground.Grade(new float4(-30f, -20f, 37f, 45f));
            var box = new float4(-103f, -91f, 118f, 77f);
            GroundSnapshot copy = ground.In(box);
            var random = new System.Random(2068);
            for (int i = 0; i < 20_000; i++)
            {
                var p = new float2(math.lerp(box.x, box.z, (float)random.NextDouble()), math.lerp(box.y, box.w, (float)random.NextDouble()));
                Assert.That(copy.HeightAt(p), Is.EqualTo(ground.At(p)).Within(2e-3f), p.ToString());
                if (p.y < -60f) Assert.That(copy.IsClosed(p), Is.True, $"{p} is in the water");
                if (p.y > -60f + 4f) Assert.That(copy.IsClosed(p), Is.False, $"{p} is dry");
            }

            Assert.That(copy.IsClosed(new float2(box.z + 0.1f, 0f)), Is.True, "nothing is known out there");
            Assert.That(copy.HeightAt(new float2(5000f, 0f)), Is.Not.NaN);
        }

        [Test]
        public void TheCopyTellsWhetherTheWaterIsStill()
        {
            var ground = new Ground { Shore = -60f };
            GroundSnapshot.Water then = ground.In(new float4(-103f, -91f, 118f, 77f)).WaterThen;
            Assert.That(then.IsStill(p => p.y < ground.Shore), Is.True);
            ground.Shore = -50f;
            Assert.That(then.IsStill(p => p.y < ground.Shore), Is.False, "it rose");
            ground.Shore = -500f;
            Assert.That(then.IsStill(p => p.y < ground.Shore), Is.False, "it went");
        }

        [Test]
        public void TheSameWaysAreToldFromOthers()
        {
            TerminalSite site = ReadyMade(s_Yards[1]);
            List<List<float2>> a = TerminalGround.Build(site).Ways, b = TerminalGround.Build(ReadyMade(s_Yards[1])).Ways;
            Assert.That(TerminalGround.SameWays(a, b), Is.True);
            Assert.That(TerminalGround.SameWays(a, new List<List<float2>>()), Is.False, "taken up");
            b[0][1] += new float2(0.5f, 0f);
            Assert.That(TerminalGround.SameWays(a, b), Is.False, "moved");
        }

        /// <summary>What stands in the city is read once for all terminals: each gets from it what it got when it was read for its own box. The time of that part is printed.</summary>
        [Test]
        public void OneReadingOfTheCityGivesEachTerminalTheSame()
        {
            const int Things = 50_000, Terminals = 20;
            var random = new System.Random(2068);
            float Next(float from, float to) => math.lerp(from, to, (float)random.NextDouble());
            var things = new List<(float x, float z, float l, float w, float dx, float dz)>();
            for (int i = 0; i < Things; i++) things.Add((Next(-4000f, 4000f), Next(-4000f, 4000f), Next(1f, 30f), Next(1f, 30f), Next(-1f, 1f), Next(-1f, 1f)));
            var boxes = new List<LayerArea>();
            for (int i = 0; i < Terminals; i++)
            {
                float x = Next(-3500f, 3500f), z = Next(-3500f, 3500f);
                boxes.Add(new LayerArea(x - 210f, z - 130f, x + 210f, z + 130f));
            }

            void Read(GroundClearing into)
            {
                foreach ((float x, float z, float l, float w, float dx, float dz) in things) into.AddRect(x, z, l, w, dx, dz);
            }

            for (int run = 0; run < 3; run++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var each = new List<List<Rect2>>();
                foreach (LayerArea box in boxes)
                {
                    var own = new GroundClearing { Within = box };
                    Read(own);
                    each.Add(new List<Rect2>());
                    own.CopyTo(each[each.Count - 1]);
                }

                double before = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                var all = new GroundClearing();
                Read(all);
                double once = clock.Elapsed.TotalMilliseconds;
                var shared = new List<List<Rect2>>();
                foreach (LayerArea box in boxes)
                {
                    shared.Add(new List<Rect2>());
                    all.CopyTo(shared[shared.Count - 1], box);
                }

                double after = clock.Elapsed.TotalMilliseconds;
                TestContext.WriteLine($"{Things} things, {Terminals} terminals: each for itself {before:0.0} ms; once for all {after:0.0} ms, of that the reading {once:0.0} ms and {(after - once) / Terminals:0.00} ms a terminal");
                for (int i = 0; i < Terminals; i++)
                {
                    Assert.That(each[i], Is.Not.Empty);
                    Assert.That(shared[i].Count, Is.EqualTo(each[i].Count));
                    for (int k = 0; k < each[i].Count; k++)
                    {
                        Assert.That(shared[i][k].Centre.Equals(each[i][k].Centre) && shared[i][k].Forward.Equals(each[i][k].Forward) && shared[i][k].HalfSize.Equals(each[i][k].HalfSize), Is.True);
                    }
                }
            }
        }

        [Test]
        public void AWorkerLaysTheSameGroundFromTheCopy()
        {
            var ground = new Ground();
            TerminalSite live = ReadyMade(s_Yards[0]), copied = ReadyMade(s_Yards[0]);
            ground.Grade(live.Box);
            live.Height = ground.At;
            copied.StandOn(ground.In(copied.Box));
            TerminalGround here = TerminalGround.Build(live), there = System.Threading.Tasks.Task.Run(() => TerminalGround.Build(copied)).Result;
            Assert.That(there.Unreached, Is.Zero, Told(there));
            Assert.That(Told(there), Is.EqualTo(Told(here)));
            Assert.That(there.Patches.Count, Is.EqualTo(here.Patches.Count));
            for (int i = 0; i < here.Patches.Count; i++)
            {
                foreach (float2 c in here.Patches[i].Ring) Assert.That(there.Patches[i].Top(c), Is.EqualTo(here.Patches[i].Top(c)).Within(3e-3f));
            }
        }

        [Test]
        public void TheWorkEndsWhenItIsCalledOff()
        {
            using var stop = new CancellationTokenSource();
            TerminalSite site = ReadyMade(s_Yards[0]);
            int asked = 0;
            site.Height = _ =>
            {
                if (++asked == 500) stop.Cancel();
                return 0f;
            };
            Assert.Throws<OperationCanceledException>(() => TerminalGround.Build(site, stop.Token));
            Assert.That(asked, Is.LessThan(5_000), "soon after");
        }

        [Test]
        public void ALorryBesideTheRoadStandsOnTheFrontOfAGate()
        {
            TerminalGround g = TerminalGround.Build(Site());
            Assert.That(g.Fronts.Any(r => r.Contains(new float2(0f, -46f))), Is.True, "between the gate and the road's edge at -47");
            Assert.That(g.Fronts.Any(r => r.Contains(new float2(40f, -46f))), Is.False, "on the grass beside it");
            foreach (Rect2 r in g.Fronts) Assert.That(g.Patches.Any(p => SurfaceGeometry.Contains(p.Ring, r.Centre)), Is.True, "paved");
        }

        /// <summary>What a change of a terminal costs, printed: the copy of the ground and what is taken from the mesher on the main thread, the rest on a worker.</summary>
        [TestCaseSource(nameof(s_Yards))]
        public void WhatTheGroundCosts(string id)
        {
            var ground = new Ground();
            ground.Grade(ReadyMade(id).Box);
            for (int i = 0; i < 6; i++)
            {
                TerminalSite site = ReadyMade(id);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double last = 0.0;
                double Lap()
                {
                    double now = clock.Elapsed.TotalMilliseconds, took = now - last;
                    last = now;
                    return took;
                }

                GroundSnapshot taken = ground.Begin(site.Box);
                double copy = 0.0, longest = 0.0;
                int frames = 0;
                for (bool whole = false; !whole; frames++)
                {
                    whole = taken.Take(1.5);   // as the view does
                    double took = Lap();
                    copy += took;
                    longest = math.max(longest, took);
                }

                site.StandOn(taken);
                TerminalGround g = TerminalGround.Build(site);
                double build = Lap();
                SurfaceMesher mesh = g.Lay(float2.zero);
                double lay = Lap();
                // As the view fills its mesh: one list of each, by material.
                var positions = new List<float3>();
                var uvs = new List<float2>();
                var gloss = new List<float2>();
                foreach (SurfaceMesh m in mesh.Surfaces.Values)
                {
                    for (int k = 0; k < m.Positions.Count; k++)
                    {
                        positions.Add(m.Positions[k]);
                        uvs.Add(m.Uvs[k]);
                        gloss.Add(new float2(m.Gloss[k], 0f));
                    }
                }

                double arrays = Lap();
                float2 size = site.Box.zw - site.Box.xy;
                TestContext.WriteLine($"{id}, {size.x:0} x {size.y:0} m, run {i + 1}: main thread: ground {copy:0.00} ms over {frames} frames, at most {longest:0.00} ms in one, arrays {arrays:0.00} ms; worker: pieces and way {build:0.0} ms, triangles {lay:0.0} ms; {positions.Count} corners");
                Assert.That(g.Patches, Is.Not.Empty);
            }
        }
    }
}
