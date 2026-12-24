using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>The ground vehicles on the apron roads (issue #1455): they queue and give way, none drives through another, none is stuck, and the tug pushes the plane back.</summary>
    public class GroundTrafficTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AircraftDesign Wide => AircraftDesign.Derive(64.75, 66.8, 325, 20, 140, 2_800, 0, null);
        static AircraftDesign A320 => AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);

        static Airport Preset(string id, int lanes = 1)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            var rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            var a = new Airport { Number = 1, TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1), Today = 0 };
            foreach (AirportPart road in a.Plan.Of(AirportPartKind.ServiceRoad)) road.Count = lanes;
            return a;
        }

        /// <summary>A vehicle or trailer as a box on the ground.</summary>
        struct Box
        {
            public int Vehicle;
            public string Model;
            public double X, Z, Ux, Uz, HalfLength, HalfWidth;

            public override string ToString() => $"#{Vehicle} {Model} ({X:0.0}, {Z:0.0})";

            /// <summary>Whether two boxes overlap (separating axes).</summary>
            public bool Hits(in Box o)
            {
                double dx = o.X - X, dz = o.Z - Z;
                if (dx * dx + dz * dz > 900) return false;
                foreach ((double ax, double az) in new[] { (Ux, Uz), (Uz, -Ux), (o.Ux, o.Uz), (o.Uz, -o.Ux) })
                {
                    double ra = HalfLength * Math.Abs(Ux * ax + Uz * az) + HalfWidth * Math.Abs(Uz * ax - Ux * az);
                    double rb = o.HalfLength * Math.Abs(o.Ux * ax + o.Uz * az) + o.HalfWidth * Math.Abs(o.Uz * ax - o.Ux * az);
                    if (Math.Abs(dx * ax + dz * az) >= ra + rb) return false;
                }

                return true;
            }
        }

        static bool IsTrailer(string model) => model.Contains("dolly") || model.Contains("baggage-cart");

        static float LengthOf(string model)
        {
            string id = model.Substring(model.IndexOf('/') + 1);
            if (id.EndsWith("-e", StringComparison.Ordinal)) id = id.Substring(0, id.Length - 2);
            return GroundVehicles.All.First(t => t.Id == id).LengthM;
        }

        /// <summary>The widths of the models (width_m of core.vehicles-airport) that are not the 2.7 m or less of a truck.</summary>
        static double WidthOf(string model) =>
            model.Contains("apron-bus") ? 3.08 : model.Contains("main-deck-loader") ? 4.31 : model.Contains("hold-loader") ? 3.41 :
            model.Contains("towbarless-heavy") ? 4.38 : model.Contains("towbarless") ? 3.68 : IsTrailer(model) ? 2.4 : model.Contains("tractor") ? 1.53 : 2.68;

        /// <summary>The vehicles of some turns that are driving at a second, a hand's breadth inside their outlines.</summary>
        static List<Box> Driving(GroundTraffic traffic, IEnumerable<int> planes, double now)
        {
            var boxes = new List<Box>();
            int vehicle = 0;
            var poses = new List<GsePose>();
            var driving = new List<bool>();
            foreach (int plane in planes)
            {
                poses.Clear();
                driving.Clear();
                traffic.Poses(plane, now, poses, driving);
                Assert.AreEqual(poses.Count, driving.Count);
                for (int i = 0; i < poses.Count; i++)
                {
                    if (!IsTrailer(poses[i].Model)) vehicle++;
                    if (!driving[i]) continue;
                    double h = poses[i].YawDeg * Math.PI / 180;
                    boxes.Add(new Box
                    {
                        Vehicle = vehicle, Model = poses[i].Model, X = poses[i].X, Z = poses[i].Z, Ux = Math.Sin(h), Uz = Math.Cos(h),
                        HalfLength = LengthOf(poses[i].Model) * 0.5 - 0.15, HalfWidth = WidthOf(poses[i].Model) * 0.5 - 0.1,
                    });
                }
            }

            return boxes;
        }

        static void AssertNobodyDrivesThroughAnother(GroundTraffic traffic, IReadOnlyList<int> planes, double gap, double to)
        {
            for (double now = 0; now <= to; now += 1)
            {
                // A plane's vehicles are seen from when it is there: plane n comes at (n - 1) gaps.
                List<Box> boxes = Driving(traffic, planes.Where(p => (p - 1) * gap <= now), now);
                for (int i = 0; i < boxes.Count; i++)
                {
                    for (int j = i + 1; j < boxes.Count; j++)
                    {
                        if (boxes[i].Vehicle != boxes[j].Vehicle) Assert.That(boxes[i].Hits(boxes[j]), Is.False, $"at {now:0} s: {boxes[i]} drives through {boxes[j]}");
                    }
                }
            }
        }

        [TestCase("international", 1, 240, false)]
        [TestCase("international", 2, 240, false)]
        [TestCase("international", 1, 150, false)]
        [TestCase("regional", 1, 240, false)]
        [TestCase("low-cost", 1, 60, false)]
        [TestCase("hub-starter", 1, 97, false)]
        [TestCase("hub-starter", 1, 240, true)]
        [TestCase("hub-starter", 2, 240, false)]
        public void VehiclesQueueAndGiveWayAndEveryOneGetsHome(string preset, int lanes, int gap, bool left)
        {
            Airport a = Preset(preset, lanes);
            AirportLayout layout = a.Layout;
            var traffic = new GroundTraffic(layout.Ground, left);
            var planes = new List<int>();
            double end = 0, waited = 0, late = 0;
            int stands = 0;
            foreach (AirportPart stand in a.Plan.Stands())
            {
                if (layout.Ground.YardOf(stand.Id)?.Reached != true || !layout.Ground.Reached(stand.Id)) continue;
                AircraftDesign jet = stand.Letter >= CodeLetter.E || stand.Stand == StandKind.Mars ? Wide : A320;
                Turnaround.Plan turn = GroundMovements.TurnOf(a, stand, jet);
                List<GroundMovements.Visit> visits = GroundMovements.Visits(layout, stand, jet, turn);
                // A busy hour: a plane every few minutes, planned as it comes; the plane is pushed back a little late.
                double start = stands * gap;
                int plane = ++stands;
                planes.Add(plane);
                traffic.Begin(plane, stand.Id, visits, start, start);
                double off = start + turn.Minutes * 60 + 30;
                traffic.Release(plane, null, off);
                waited += traffic.WaitedS(plane);
                late = Math.Max(late, traffic.LateS(plane));
                end = Math.Max(end, off);
            }

            Assert.That(stands, Is.GreaterThanOrEqualTo(3));
            Assert.That(waited, Is.GreaterThan(0), "somebody waits for another");
            Assert.That(late, Is.LessThan(120), "none is stuck");
            AssertNobodyDrivesThroughAnother(traffic, planes, gap, end + 900);
            foreach (int plane in planes) Assert.IsFalse(traffic.Active(plane, end + 1_800), "all are home half an hour after the last plane left");
            TestContext.WriteLine($"{preset}, {lanes} lane(s), every {gap} s, {stands} turns: {waited:0} s waited, {late:0} s late at most");
        }

        [Test]
        public void WhatIsPlannedDoesNotChangeWhenAnotherPlaneComesAndIsTheSameEveryTime()
        {
            Airport a = Preset("international");
            List<AirportPart> stands = a.Plan.Stands().Where(s => a.Layout.Ground.YardOf(s.Id)?.Reached == true && a.Layout.Ground.Reached(s.Id)).Take(3).ToList();
            List<GsePose> Run(int turns)
            {
                var traffic = new GroundTraffic(a.Layout.Ground);
                for (int i = 0; i < turns; i++)
                {
                    traffic.Begin(i + 1, stands[i].Id, GroundMovements.Visits(a.Layout, stands[i], A320, GroundMovements.TurnOf(a, stands[i], A320)), i * 60, i * 60);
                }

                var poses = new List<GsePose>();
                for (double now = 0; now < 3_600; now += 30) traffic.Poses(1, now, poses);
                return poses;
            }

            List<string> alone = Run(1).Select(p => p.ToString()).ToList();
            Assert.That(alone, Is.Not.Empty);
            Assert.That(Run(3).Select(p => p.ToString()), Is.EqualTo(alone), "the first planned goes first");
        }

        [Test]
        public void VehiclesKeepToTheirSideOfATwoLaneRoad()
        {
            Airport a = Preset("international", 2);
            // The stand furthest from its yard, so there is a stretch of road to look at.
            List<GroundMovements.Visit> visits = a.Plan.Stands().Where(s => a.Layout.Ground.YardOf(s.Id)?.Reached == true && a.Layout.Ground.Reached(s.Id))
                .SelectMany(s => GroundMovements.Visits(a.Layout, s, A320, GroundMovements.TurnOf(a, s, A320)).Where(v => v.Type.Pool == (int)GroundPool.Catering))
                .OrderByDescending(v => v.DriveMin).Take(1).ToList();
            int stand = a.Plan.Stands().OrderBy(s => Math.Pow(s.At.x - visits[0].X, 2) + Math.Pow(s.At.z - visits[0].Z, 2)).First().Id;
            foreach (bool left in new[] { false, true })
            {
                var traffic = new GroundTraffic(a.Layout.Ground, left);
                traffic.Begin(1, stand, visits, 0, -3_600);
                int beside = 0;
                for (double now = visits[0].Arrive * 60 - visits[0].DriveMin * 60; now < visits[0].Arrive * 60; now += 1)
                {
                    foreach (Box b in Driving(traffic, new[] { 1 }, now))
                    {
                        if (a.Layout.Ground.Gap(((float)b.X, (float)b.Z), out (float x, float z) on) > 3) continue;
                        // Along the road, not turning on or off it.
                        a.Layout.Ground.Gap(((float)(b.X + b.Ux), (float)(b.Z + b.Uz)), out (float x, float z) next);
                        if (Math.Pow(next.x - on.x, 2) + Math.Pow(next.z - on.z, 2) < 0.9) continue;
                        double right = (b.X - on.x) * b.Uz - (b.Z - on.z) * b.Ux;
                        Assert.That(left ? -right : right, Is.GreaterThan(-0.5), $"never on the other side: {b} at {now:0} s of {visits[0].Arrive * 60:0}");
                        if (Math.Abs(Math.Abs(right) - GroundTraffic.SideM) < 0.05) beside++;
                    }
                }

                Assert.That(beside, Is.GreaterThan(3), $"a drive of {visits[0].DriveMin:0.0} min");
            }
        }

        // ---------------------------------------------------------------- the pushback

        [Test]
        public void TheTugPushesThePlaneBackAndDrivesHome()
        {
            Airport a = Preset("international");
            Airfield field = a.ToAirfield();
            var jet = new AircraftType { FullId = "test/jet", Wingspan = 35.8, Length = 37.57, Seats = 180 };
            AirportPart stand = a.Plan.Stands().First(s => GroundVehicles.NoseIn(s) && a.Layout.Ground.YardOf(s.Id)?.Reached == true && a.Layout.Ground.Reached(s.Id));
            AircraftDesign d = jet.Design;
            Turnaround.Plan turn = GroundMovements.TurnOf(a, stand, d);
            var traffic = new GroundTraffic(a.Layout.Ground);
            traffic.Begin(1, stand.Id, GroundMovements.Visits(a.Layout, stand, d, turn), 0, 0);
            GroundMovements.Visit tug = traffic.TugOf(1);
            Assert.NotNull(tug);

            // It waits with the plane, however late that is.
            double off = turn.Minutes * 60 + 1_200;
            var poses = new List<GsePose>();
            traffic.Poses(1, off, poses);
            Assert.That(poses.Count(p => p.Model == tug.Model), Is.EqualTo(1));
            Assert.IsTrue(traffic.Active(1, off));

            FlightPath path = FlightPlans.Pushback(field, field.Runways[0], true, jet, field.StandIndex(stand.Id));
            GsePose at = GroundMovements.PushTug(tug, d, path, 0);
            Assert.That(at.X, Is.EqualTo(tug.X).Within(0.1), "it takes the plane where it stood");
            Assert.That(at.Z, Is.EqualTo(tug.Z).Within(0.1));
            Assert.That(Turn(at.YawDeg, tug.YawDeg), Is.LessThan(0.5));

            traffic.Push(1);
            poses.Clear();
            traffic.Poses(1, off + 5, poses);
            Assert.That(poses.Any(p => p.Model == tug.Model), Is.False, "pushing, it is drawn with the plane");
            GsePose last = at;
            for (double s = 0; s <= path.Length; s += 0.5)
            {
                GsePose now = GroundMovements.PushTug(tug, d, path, s);
                FlightPose plane = path.Sample(s);
                double nx = -Math.Sin(plane.Yaw), nz = -Math.Cos(plane.Yaw), ahead = (now.X - plane.X) * nx + (now.Z - plane.Z) * nz;
                Assert.That(ahead, Is.GreaterThan(d.LengthM * 0.36), "before the nose wheel");
                double gap = Math.Sqrt(Math.Pow(now.X - plane.X - nx * d.LengthM * 0.36, 2) + Math.Pow(now.Z - plane.Z - nz * d.LengthM * 0.36, 2));
                Assert.That(gap, Is.EqualTo((tug.Type.LengthM + 5.84) / 2).Within(0.05), "on its tow bar");
                Assert.That(Math.Sqrt(Math.Pow(now.X - last.X, 2) + Math.Pow(now.Z - last.Z, 2)), Is.LessThan(5), "no leaps");
                last = now;
            }

            traffic.Release(1, last, off + 60);
            poses.Clear();
            traffic.Poses(1, off + 60.01, poses);
            Assert.That(poses.Any(p => p.Model == tug.Model && Math.Abs(p.X - last.X) + Math.Abs(p.Z - last.Z) < 1f), "it lets go there");
            Assert.IsNull(traffic.TugOf(1));
            Assert.IsFalse(traffic.Active(1, off + 1_800), "and is home soon");
            traffic.Release(1, last, off + 1_900);
            Assert.IsFalse(traffic.Active(1, off + 1_900), "once only");
        }

        static double Turn(float a, float b)
        {
            double d = Math.Abs(a - b) % 360;
            return Math.Min(d, 360 - d);
        }

        [Test]
        public void OnCountedVehiclesTheyStandAtTheirPlacesWithoutRoads()
        {
            Airport a = Preset("international");
            AirportPart stand = a.Plan.Stands().First(GroundVehicles.NoseIn);
            List<GroundMovements.Visit> visits = GroundMovements.Visits(null, stand, A320, Turnaround.Work(A320, new Turnaround.Setting { Stand = StandKind.Contact, Bridges = 1 }));
            var traffic = new GroundTraffic(null);
            traffic.Begin(1, stand.Id, visits, 0, 0);
            var poses = new List<GsePose>();
            GroundMovements.Visit cater = visits.First(v => v.Task == TurnTask.Cater);
            traffic.Poses(1, (cater.Arrive + cater.Leave) * 30, poses);
            Assert.That(poses.Any(p => p.Model == cater.Model && p.X == cater.X && p.Z == cater.Z));
            GroundMovements.Visit tug = traffic.TugOf(1);
            traffic.Release(1, new GsePose(tug.Model, 0, 0, 0), visits.Max(v => v.Leave) * 60);
            Assert.IsFalse(traffic.Active(1, visits.Max(v => v.Leave) * 60 + 1));
        }

        // ---------------------------------------------------------------- the liveries (issue #1432)

        [Test]
        public void VehiclesAreInTheirHandlersColour()
        {
            Airport a = Preset("international");
            AirportPart stand = a.Plan.Stands().First(s => a.Layout.Ground.YardOf(s.Id)?.Reached == true && a.Layout.Ground.Reached(s.Id));
            int yard = a.Layout.Ground.YardOf(stand.Id).Part.Id;
            List<GsePose> Poses()
            {
                var layout = new AirportLayout(a.Type, a.Runway, a.Plan);
                var traffic = new GroundTraffic(layout.Ground);
                traffic.Begin(1, stand.Id, GroundMovements.Visits(layout, stand, A320, GroundMovements.TurnOf(a, stand, A320)), 0, 0);
                var poses = new List<GsePose>();
                for (double now = 0; now < 2_400; now += 60) traffic.Poses(1, now, poses);
                Assert.That(poses, Is.Not.Empty);
                return poses;
            }

            Assert.That(Poses().All(p => p.Colour == AirportPlan.CompanyColour), "the airport company's by default");
            a.Plan.Handler(0).Colour = 0x112233;
            Assert.That(Poses().All(p => p.Colour == 0x112233), "in the colour it is given");
            AirportHandler h = a.Plan.AddHandler(HandlerKind.Licensed, "Ramp", 0x3070C0);
            a.Plan.SetYard(yard, new YardSetting { HandlerId = h.Id, FleetPct = 100 });
            Assert.That(Poses().All(p => p.Colour == 0x3070C0), "a licensed handler's in its own");
            h.Colour = 0;
            Assert.AreEqual(0x112233u, AirportHandling.LiveryOf(a.Plan, h.Id), "one without a colour in the operator's");
            Assert.AreEqual(0x112233u, AirportHandling.LiveryOf(a.Plan, 99));
            Assert.AreEqual(AirportPlan.CompanyColour, AirportHandling.LiveryOf(null, 0));
        }

        [Test]
        public void ANewHandlerGetsAColourNobodyHas()
        {
            var plan = new AirportPlan();
            var seen = new HashSet<uint> { AirportHandling.LiveryOf(plan, 0) };
            for (int i = 0; i < 7; i++) Assert.IsTrue(seen.Add(plan.AddHandler(HandlerKind.Licensed, null, AirportHandling.FreeColour(plan)).Colour));
            Assert.AreEqual(AirportHandling.LiveryPalette.Length, AirportHandling.LiveryPalette.Distinct().Count());
        }
    }
}
