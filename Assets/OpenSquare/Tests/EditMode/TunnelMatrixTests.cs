using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the tunnel matrix (#1763) goes through: every road, path, tram, busway, railway, maglev and vacuum tube the
    /// game ships, read from the registries so that a new preset is in it by itself, roads made with the street's
    /// supplements, and a path the player made. And the ground it digs them through: a long ridge across the map, 100 m
    /// high to the south (bored or blasted, with cover for the widest single bore) and 20 m high to the north (dug from the surface).
    /// </summary>
    static class TunnelMatrix
    {
        /// <summary>Half the length of a line through the ridge, and how far north and south of the middle one is drawn.</summary>
        public const float Reach = 1700f, HighZ = -1000f, LowZ = 1000f;

        const float Foot = 20f;

        /// <summary>
        /// What cannot have a tunnel, and why. Whatever is not here must build. A glass-topped vacuum tube is for the
        /// open air (#1179, <see cref="TubeView.GlazedUnderground"/>); the same tube without the glass is laid below.
        /// </summary>
        public static string Excluded(CrossSection section) =>
            RailSections.RailOf(section) is { Glazed: true } ? TubeView.GlazedUnderground : null;

        public static float Ridge(float x, float z)
        {
            float north = math.smoothstep(-400f, 400f, z);
            float width = math.lerp(400f, 500f, north);
            return Foot + math.lerp(100f, 20f, north) * math.exp(-(x * x) / (width * width));
        }

        public sealed class Source : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = Ridge(p.x, p.y);
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>One kind of ground all the way down, dry.</summary>
        public sealed class Ground : IGroundModel
        {
            public DigClass Class = DigClass.Soil;
            public DigClass DigClassAt(float x, float z, float depth) => Class;
            public float WaterTableDepth(float x, float z) => 200f;
        }

        public static void OpenMap() => MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 16f), new Source()), "Ridge");

        /// <summary>A level line through the ridge, as the planner samples one.</summary>
        public static float3[] Profile(bool high)
        {
            const int Steps = 340;
            var profile = new float3[Steps + 1];
            for (int i = 0; i <= Steps; i++) profile[i] = new float3(math.lerp(-Reach, Reach, i / (float)Steps), Foot, high ? HighZ : LowZ);
            return profile;
        }

        public static Bezier3 Line(bool high) => Bezier3.Line(new float3(-Reach, 0f, high ? HighZ : LowZ), new float3(Reach, 0f, high ? HighZ : LowZ));

        /// <summary>Every road and path preset, and a path of the player's own.</summary>
        public static List<(string name, CrossSection section)> Roads()
        {
            var all = new List<(string, CrossSection)>();
            foreach (string id in RoadPresets.Ids) all.Add((id, RoadPresets.Get(id)));
            all.Add(("a path of the player's own", new CrossSection("test.my-path", "My path", RoadClass.Footway, 20f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 1.8f), new LaneSpec(LaneType.Biking, LaneDirection.Backward, 1.6f),
                new LaneSpec(LaneType.Biking, LaneDirection.Forward, 1.6f), new LaneSpec(LaneType.Planting, LaneDirection.Both, 0.6f),
            })));
            return all;
        }

        /// <summary>Plain roads with each of the street's supplements that they can have, and with the wheels' ones together.</summary>
        public static List<(string name, CrossSection section)> Supplemented(params string[] presets)
        {
            var all = new List<(string, CrossSection)>();
            foreach (string id in presets)
            {
                CrossSection plain = RoadPresets.Get(id);
                foreach (RoadSupplement s in RoadSupplements.Street)
                {
                    if (RoadSupplements.AppliesTo(plain, s)) all.Add(($"{id} with {s}", RoadSupplements.Apply(plain, s, true)));
                }

                CrossSection together = plain;
                foreach (RoadSupplement s in new[] { RoadSupplement.BusLanes, RoadSupplement.TramTracks, RoadSupplement.TrolleybusWires, RoadSupplement.BikeLanes })
                {
                    if (RoadSupplements.AppliesTo(together, s)) together = RoadSupplements.Apply(together, s, true);
                }

                all.Add(($"{id} with bus lanes, tram, trolleybus and cycles", together));
            }

            return all;
        }

        /// <summary>Every railway, metro, light rail, rack, maglev and tube preset.</summary>
        public static List<(string name, CrossSection section)> Rails() => RailPresets.Ids.Select(id => (id, RoadPresets.Get(id))).ToList();

        /// <summary>One of each set of presets whose tunnels are the same in kind, tracks, wires and size: they differ in what a tunnel does not see.</summary>
        public static List<(string name, CrossSection section)> Distinct(IEnumerable<(string name, CrossSection section)> all)
        {
            var seen = new HashSet<string>();
            var distinct = new List<(string, CrossSection)>();
            foreach ((string name, CrossSection section) in all)
            {
                RailCrossSection rail = RailSections.RailOf(section);
                TunnelSection round = UndergroundTunnels.SectionOf(section, DigMethod.TunnelBoring, TunnelLayout.TwinBore, 0f, DigClass.Soil);
                TunnelSection box = UndergroundTunnels.SectionOf(section, DigMethod.CutAndCover, TunnelLayout.SingleBore, 0f, DigClass.Soil);
                if (seen.Add($"{rail?.Kind} {rail?.TrackCount} {rail?.Electrification} {rail?.Glazed} {round.InnerWidth:0.00} {box.InnerWidth:0.00} {box.InnerHeight:0.00}")) distinct.Add((name, section));
            }

            return distinct;
        }

        /// <summary>Metres that what runs in a tunnel takes side by side: its lanes and tracks, and the sidewalks that go on through it.</summary>
        public static float Needed(CrossSection section, bool sidewalks)
        {
            float width = 0f;
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null)
            {
                TunnelProfiles.LargestTrain(rail, false, false, out float train, out _);
                return train * rail.TrackCount;
            }

            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type.IsForMovingVehicles() || (lane.Type == LaneType.Sidewalk && (sidewalks || section.Class == RoadClass.Footway))) width += lane.Width;
            }

            return width;
        }

        /// <summary>What is wrong with the bores for what runs in them, or null.</summary>
        public static string TooNarrow(CrossSection section, in TunnelSection bores, bool sidewalks)
        {
            float has = bores.InnerWidth * math.max(1, bores.Bores) * math.max(1, bores.Decks), needs = Needed(section, sidewalks);
            return has >= needs - 0.01f && bores.InnerHeight > 2f ? null : $"{needs:0.0} m of lanes in {bores.Bores} bores {bores.InnerWidth:0.0} m wide, {bores.InnerHeight:0.0} m high, of {bores.Decks} decks";
        }

        public static void AssertNone(List<string> wrong, string what) => Assert.That(wrong, Is.Empty, $"{wrong.Count} of {what}:\n" + string.Join("\n", wrong.Take(60)));
    }

    /// <summary>
    /// The designs of a tunnel for every type of way (#1763): each the menus offer can be dug, and one that cannot is
    /// not offered, or is grey with its reason. Designed through the ridge without building it; what is built is
    /// <see cref="TunnelMatrixEcsTests"/>.
    /// </summary>
    public class TunnelMatrixDesignTests
    {
        static readonly TunnelLayout[] s_Layouts = { TunnelLayout.Auto, TunnelLayout.SingleBore, TunnelLayout.TwinBore };
        static readonly TunnelForm[] s_Forms = { TunnelForm.Auto, TunnelForm.Plain, TunnelForm.ServiceBore, TunnelForm.DoubleDeck, TunnelForm.FlatArch };
        static readonly TunnelFittings[] s_Fittings = { TunnelFittings.ReliefDucts, TunnelFittings.Cooling, TunnelFittings.WideShuttles };

        /// <summary>The ways the ridge can be dug: which side of it, in what ground, by which methods.</summary>
        static readonly (bool high, DigClass ground, DigMethod? dig)[] s_Digs =
        {
            (true, DigClass.Soil, null), (true, DigClass.Soil, DigMethod.TunnelBoring), (false, DigClass.Soil, DigMethod.CutAndCover), (true, DigClass.HardRock, DigMethod.DrillAndBlast),
        };

        TunnelMatrix.Ground m_Ground;
        float3[] m_High, m_Low;

        [SetUp]
        public void SetUp()
        {
            TunnelMatrix.OpenMap();
            GroundModel.Current = m_Ground = new TunnelMatrix.Ground();
            m_High = TunnelMatrix.Profile(true);
            m_Low = TunnelMatrix.Profile(false);
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GroundModel.Current = null;
        }

        UndergroundTunnels.Result Dig(CrossSection section, (bool high, DigClass ground, DigMethod? dig) way, TunnelLayout layout = TunnelLayout.Auto, TunnelWish wish = default)
        {
            m_Ground.Class = way.ground;
            float3[] profile = way.high ? m_High : m_Low;
            bool[] inTunnel = UndergroundTunnels.InTunnel(MapSession.Current, profile, section, way.dig, wish.Form, UndergroundTunnels.OverheadOf(section, wish), UndergroundTunnels.WideOf(section, wish));
            return UndergroundTunnels.Assess(profile, inTunnel, section, way.dig, layout, null, null, true, wish: wish);
        }

        [Test]
        public void EveryPresetHasATunnelByEveryMethodOnLand()
        {
            var wrong = new List<string>();
            int dug = 0, left = 0;
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads()
                         .Concat(TunnelMatrix.Supplemented(RoadPresets.LocalStreet, RoadPresets.RuralRoad, RoadPresets.Collector, RoadPresets.Avenue, RoadPresets.WideStreet))
                         .Concat(TunnelMatrix.Rails())
                         .Append(("a gauge changer", RoadPresets.Get(GaugeChangers.BaseId))))
            {
                if (TunnelMatrix.Excluded(section) != null)
                {
                    left++;
                    continue;
                }

                foreach (var way in s_Digs)
                {
                    UndergroundTunnels.Result r = Dig(section, way);
                    dug++;
                    if (r.Problem != null) wrong.Add($"{name}, {way.dig}: {r.Problem}");
                    else if (r.Length < 50.0) wrong.Add($"{name}, {way.dig}: only {r.Length:0} m of tunnel");
                    else if (!(r.Cost > 0.0)) wrong.Add($"{name}, {way.dig}: no price");
                    else if (r.Portals != 2 || r.PortalStart == TunnelPortalKind.Auto || r.PortalEnd == TunnelPortalKind.Auto) wrong.Add($"{name}, {way.dig}: {r.Portals} entrances, {r.PortalStart} and {r.PortalEnd}");
                    else if (TunnelMatrix.TooNarrow(section, r.Section, TunnelSidewalkRules.Walked(r.Sidewalks)) is string narrow) wrong.Add($"{name}, {way.dig}: {narrow}");
                }
            }

            TunnelMatrix.AssertNone(wrong, $"{dug} tunnels");
            TestContext.WriteLine($"{dug} tunnels, {left} presets left out");
        }

        [Test]
        public void EveryDesignOfferedCanBeDug()
        {
            var wrong = new List<string>();
            int dug = 0, grey = 0;
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Supplemented(RoadPresets.LocalStreet, RoadPresets.Avenue)).Concat(TunnelMatrix.Distinct(TunnelMatrix.Rails())))
            {
                if (TunnelMatrix.Excluded(section) != null) continue;
                bool walks = UndergroundTunnels.HasSidewalks(section);
                foreach (var way in s_Digs)
                foreach (TunnelLayout layout in s_Layouts)
                {
                    if (layout == TunnelLayout.TwinBore && !UndergroundTunnels.CanHaveTwinBores(section)) continue;
                    foreach (TunnelForm form in s_Forms)
                    foreach (bool without in walks ? new[] { false, true } : new[] { false })
                    {
                        if (!UndergroundTunnels.CanHave(section, form)) continue;
                        if (form == TunnelForm.FlatArch && way.ground == DigClass.Soil) continue;   // the ground's to say, not the road's
                        var wish = new TunnelWish { Form = form, NoSidewalks = without };
                        string what = $"{name}, {way.dig}, {layout}, {form}{(without ? ", no sidewalks" : "")}";
                        if (UndergroundTunnels.FormRefusal(section, form, way.dig, layout, wish) != null)
                        {
                            // Grey, and asked for all the same it is the game's own pick: never a refusal.
                            grey++;
                            wish = UndergroundTunnels.Fitting(section, way.dig, layout, wish);
                            if (wish.Form != TunnelForm.Auto) wrong.Add(what + ": greyed and still asked for");
                            continue;
                        }

                        UndergroundTunnels.Result r = Dig(section, way, layout, wish);
                        dug++;
                        if (r.Problem != null) wrong.Add($"{what}: offered, then {r.Problem}");
                        else if (form != TunnelForm.Auto && r.Form != form) wrong.Add($"{what}: built as {r.Form}");
                        else if (layout == TunnelLayout.TwinBore && r.Section.Bores < 2) wrong.Add($"{what}: one bore");
                        else if (TunnelMatrix.TooNarrow(section, r.Section, TunnelSidewalkRules.Walked(r.Sidewalks)) is string narrow) wrong.Add($"{what}: {narrow}");
                    }
                }
            }

            TunnelMatrix.AssertNone(wrong, $"{dug} designs");
            Assert.That(grey, Is.GreaterThan(0), "some are grey");
            TestContext.WriteLine($"{dug} designs dug, {grey} grey");
        }

        [Test]
        public void EveryAdditionOfferedIsBuiltWithTheTunnel()
        {
            var wrong = new List<string>();
            var had = new HashSet<TunnelFittings>();
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Distinct(TunnelMatrix.Rails())))
            {
                if (TunnelMatrix.Excluded(section) != null) continue;
                foreach (var way in s_Digs)
                foreach (TunnelLayout layout in s_Layouts)
                foreach (TunnelFittings fitting in s_Fittings)
                {
                    if (layout == TunnelLayout.TwinBore && !UndergroundTunnels.CanHaveTwinBores(section)) continue;
                    var wish = new TunnelWish { Fittings = fitting };
                    if (!UndergroundTunnels.CanHave(section, fitting) || UndergroundTunnels.FittingRefusal(section, fitting, way.dig, layout, wish) != null) continue;
                    UndergroundTunnels.Result r = Dig(section, way, layout, wish);
                    if (r.Problem != null) wrong.Add($"{name}, {way.dig}, {layout}, {fitting}: offered, then {r.Problem}");
                    else if ((r.Fittings & fitting) == 0) wrong.Add($"{name}, {way.dig}, {layout}, {fitting}: offered, not built");
                    else had.Add(fitting);
                }
            }

            TunnelMatrix.AssertNone(wrong, "the additions");
            Assert.That(had, Is.EquivalentTo(s_Fittings), "each is offered for something");
        }

        [Test]
        public void EveryLineOfferedIsAcceptedAndEveryOtherSaysWhy()
        {
            var wrong = new List<string>();
            var carried = new HashSet<BoreLine>();
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Supplemented(RoadPresets.LocalStreet, RoadPresets.Avenue)).Concat(TunnelMatrix.Distinct(TunnelMatrix.Rails())))
            {
                if (TunnelMatrix.Excluded(section) != null) continue;
                CrossSection bare = BoreLines.Apply(section, BoreLineSet.None);
                foreach (var way in s_Digs)
                foreach (TunnelForm form in new[] { TunnelForm.Auto, TunnelForm.ServiceBore })
                {
                    if (way.dig == null) continue;   // which method the ground gives decides the room
                    var wish = new TunnelWish { Form = form };
                    if (!UndergroundTunnels.CanHave(bare, form) || UndergroundTunnels.FormRefusal(bare, form, way.dig, TunnelLayout.Auto, wish) != null) continue;
                    UndergroundTunnels.Result r = Dig(bare, way, TunnelLayout.Auto, wish);
                    BoreLineSet lines = BoreLineSet.None;
                    foreach (BoreLine line in BoreLines.All)
                    {
                        if (!BoreLines.Offered(line)) continue;
                        string grey = UndergroundTunnels.LineRefusal(bare, lines, line, way.dig, TunnelLayout.Auto, wish);
                        if (grey != null) continue;
                        lines = lines.With(line);
                        carried.Add(line);
                        CrossSection with = BoreLines.Apply(bare, lines);
                        var plan = new RoadPlan();
                        plan.TunnelStretches.Add(new RoadPlan.TunnelStretch { From = 0f, To = 1f, Run = r });
                        if (TunnelOperationsSystem.LinesRefusal(plan, with) is string why) wrong.Add($"{name}, {way.dig}, {form}: {line} offered with {lines}, then {why}");
                    }

                    if (lines == BoreLineSet.None) wrong.Add($"{name}, {way.dig}, {form}: no line at all");
                }
            }

            TunnelMatrix.AssertNone(wrong, "the lines");
            Assert.That(carried, Is.EquivalentTo(BoreLines.All.Where(BoreLines.Offered)), "each line has a tunnel that takes it");
        }

        // ---- what is offered ----------------------------------------------

        [Test]
        public void OnlyWhatCanBeHadIsOffered()
        {
            CrossSection path = RoadPresets.Get(RoadPresets.Footpath), oneWay = RoadPresets.Get(RoadPresets.OneWayStreet), avenue = RoadPresets.Get(RoadPresets.Avenue);
            CrossSection motorway = RoadPresets.Get(RoadPresets.Motorway), brt = RoadPresets.Get(RoadPresets.BusRapidTransitAvenue);
            Assert.That(UndergroundTunnels.CanHaveTwinBores(path), Is.False, "a path has one bore");
            Assert.That(UndergroundTunnels.CanHaveTwinBores(oneWay), Is.False, "a one-way road has no second direction");
            Assert.That(UndergroundTunnels.CanHaveTwinBores(avenue), Is.True);
            Assert.That(UndergroundTunnels.CanHave(path, TunnelForm.ServiceBore), Is.False);
            Assert.That(UndergroundTunnels.CanHave(path, TunnelForm.DoubleDeck), Is.False);
            Assert.That(UndergroundTunnels.CanHave(motorway, TunnelForm.DoubleDeck), Is.True);
            Assert.That(UndergroundTunnels.CanHave(brt, TunnelForm.DoubleDeck), Is.False, "buses do not fit under a deck");

            // A flat arch of 25 m at most: one bore of a motorway's viaduct is wider, a bore each way is not.
            CrossSection viaduct = RoadPresets.Get(RoadPresets.MotorwayViaduct);
            var flat = new TunnelWish { Form = TunnelForm.FlatArch };
            Assert.That(UndergroundTunnels.FormRefusal(viaduct, TunnelForm.FlatArch, DigMethod.DrillAndBlast, TunnelLayout.SingleBore, flat), Is.Not.Null);
            Assert.That(UndergroundTunnels.FormRefusal(viaduct, TunnelForm.FlatArch, DigMethod.DrillAndBlast, TunnelLayout.TwinBore, flat), Is.Null);
            Assert.That(UndergroundTunnels.FormRefusal(viaduct, TunnelForm.FlatArch, DigMethod.CutAndCover, TunnelLayout.TwinBore, flat), Is.Not.Null, "a flat arch is blasted");

            // Relief ducts join two bores of a fast line.
            CrossSection fast = RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 2, Electrification.Overhead, RailRules.Current));
            CrossSection single = RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 1, Electrification.Overhead, RailRules.Current));
            var ducts = new TunnelWish { Fittings = TunnelFittings.ReliefDucts };
            Assert.That(UndergroundTunnels.CanHave(fast, TunnelFittings.ReliefDucts), Is.True);
            Assert.That(UndergroundTunnels.CanHave(single, TunnelFittings.ReliefDucts), Is.False);
            Assert.That(UndergroundTunnels.CanHave(avenue, TunnelFittings.ReliefDucts), Is.False);
            Assert.That(UndergroundTunnels.FittingRefusal(fast, TunnelFittings.ReliefDucts, DigMethod.TunnelBoring, TunnelLayout.SingleBore, ducts), Is.Not.Null);
            Assert.That(UndergroundTunnels.FittingRefusal(fast, TunnelFittings.ReliefDucts, DigMethod.CutAndCover, TunnelLayout.TwinBore, ducts), Is.Not.Null);
            Assert.That(UndergroundTunnels.FittingRefusal(fast, TunnelFittings.ReliefDucts, DigMethod.TunnelBoring, TunnelLayout.TwinBore, ducts), Is.Null);
        }

        [Test]
        public void ChoicesMadeForARoadDoNotRefuseAPath()
        {
            CrossSection motorway = RoadPresets.Get(RoadPresets.Motorway), path = RoadPresets.Get(RoadPresets.SharedPath);
            var wish = new TunnelWish { Form = TunnelForm.DoubleDeck, PortalStart = TunnelPortalKind.DaylightScreens, Fittings = TunnelFittings.WideShuttles, NoSidewalks = true };
            TunnelWish kept = UndergroundTunnels.Fitting(motorway, DigMethod.TunnelBoring, TunnelLayout.Auto, wish);
            Assert.That((kept.Form, kept.PortalStart), Is.EqualTo((TunnelForm.DoubleDeck, TunnelPortalKind.DaylightScreens)));

            TunnelWish fitted = UndergroundTunnels.Fitting(path, DigMethod.TunnelBoring, TunnelLayout.TwinBore, wish);
            Assert.That((fitted.Form, fitted.PortalStart, fitted.Fittings), Is.EqualTo((TunnelForm.Auto, TunnelPortalKind.Auto, TunnelFittings.None)));
            Assert.That(UndergroundTunnels.Fitting(path, TunnelLayout.TwinBore), Is.EqualTo(TunnelLayout.Auto));
            Assert.That(UndergroundTunnels.Fitting(motorway, TunnelLayout.TwinBore), Is.EqualTo(TunnelLayout.TwinBore));
            Assert.That(Dig(path, s_Digs[1], UndergroundTunnels.Fitting(path, TunnelLayout.TwinBore), fitted).Problem, Is.Null);
        }

        [Test]
        public void ATubeInTheWaterNeedsWaterNear()
        {
            foreach (DigMethod dig in new[] { DigMethod.ImmersedTube, DigMethod.Floating })
            {
                Assert.That(UndergroundTunnels.WaterRefusal(dig, MapSession.Current, float2.zero, 1500f), Is.Not.Null, dig.ToString());
            }

            Assert.That(UndergroundTunnels.WaterRefusal(DigMethod.TunnelBoring, MapSession.Current, float2.zero, 1500f), Is.Null);
            Assert.That(UndergroundTunnels.WaterRefusal(null, MapSession.Current, float2.zero, 1500f), Is.Null);
        }

        // ---- roads for buses ----------------------------------------------

        [Test]
        public void ARoadForBusesAloneIsOneWayWhenItsBusesAre()
        {
            CrossSection busway = RoadPresets.Get(RoadPresets.Busway);
            Assert.That(busway.Has(LaneType.Driving), Is.False);
            Assert.That(UndergroundTunnels.UseOf(busway), Is.EqualTo(TunnelUse.BusRoad));
            Assert.That(UndergroundTunnels.IsOneWay(busway), Is.False);
            Assert.That(UndergroundTunnels.CanHaveTwinBores(busway), Is.True);

            CrossSection oneWay = busway.Clone();
            oneWay.Lanes.RemoveAll(l => l.Type == LaneType.Bus && l.Direction == LaneDirection.Backward);
            Assert.That(UndergroundTunnels.IsOneWay(oneWay), Is.True);
            Assert.That(UndergroundTunnels.IsOneWay(oneWay, before: true), Is.EqualTo(oneWay.IsOneWay), "a tunnel dug before keeps what it was dug by");
            Assert.That(UndergroundTunnels.CanHaveTwinBores(oneWay), Is.False);
            Assert.That(UndergroundTunnels.IsOneWay(RoadPresets.Get(RoadPresets.OneWayStreet)), Is.True);
            Assert.That(UndergroundTunnels.IsOneWay(RoadPresets.Get(RoadPresets.LocalStreet)), Is.False);
        }

        [Test]
        public void ARoadWithAHardShoulderHasLayBysInItsTunnelsOneBore()
        {
            CrossSection trunk = RoadPresets.Get(RoadPresets.TrunkRoad);
            Assert.That(trunk.Has(LaneType.Shoulder), Is.True);
            m_Ground.Class = DigClass.HardRock;
            var profile = new float3[201];
            var inside = new bool[profile.Length];
            for (int i = 0; i < profile.Length; i++) (profile[i], inside[i]) = (new float3(i * 20f, -60f, TunnelMatrix.HighZ), true);
            UndergroundTunnels.Result r = UndergroundTunnels.Assess(profile, inside, trunk, DigMethod.DrillAndBlast, TunnelLayout.SingleBore, null, null, true);
            Assert.That(r.Problem, Is.Null);
            Assert.That(r.LayBys, Is.GreaterThan(0), "the shoulder ends at the mouth, so a car that breaks down needs a bay");
        }
    }

    /// <summary>
    /// The tunnel matrix built (#1763): every type of way the game ships is drawn through a ridge as the road tool draws
    /// it, planned without a refusal, built, and has bores that hold it, an entrance at each end and a price. Railways
    /// that differ only in what a tunnel does not see are built once; all of them are designed in <see cref="TunnelMatrixDesignTests"/>.
    /// </summary>
    public class TunnelMatrixEcsTests
    {
        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Tunnel Matrix Test World");
            TunnelMatrix.OpenMap();
            GroundModel.Current = new TunnelMatrix.Ground();
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            TunnelOperationsSession.Reset();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        /// <summary>An empty map and world for the next one: no road of the one before to join, and none of its cuttings.</summary>
        void Clear()
        {
            MapSession.Close();
            m_World.Dispose();
            m_World = new World("Tunnel Matrix Test World");
            TunnelMatrix.OpenMap();
            GroundModel.Current = new TunnelMatrix.Ground();
        }

        /// <summary>What is wrong with a tunnel of a section through the ridge, planned and built as the tool does it, or null.</summary>
        string Wrong(CrossSection section, bool high = true, DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, TunnelWish wish = default)
        {
            Clear();
            Bezier3 line = TunnelMatrix.Line(high);
            var shape = new RoadShape { Tunnel = wish };
            RoadPlan plan = RoadNetworkEditor.Plan(Em, line, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, dig, layout, shape);
            if (!plan.Valid) return $"refused: {plan.Issue}, {RoadPlanText.Why(plan, section)}";
            if (!(plan.Tunnel.Cost > 0.0)) return "the tunnel has no price";
            if (!(plan.Construction.Total > 0)) return "the road in it has no price";

            var made = new List<Entity>();
            int built = RoadNetworkEditor.BuildRoad(Em, line, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, out _, out RoadGrading.StructureResult structures, dig, layout, shape, made);
            if (built <= 0) return $"planned, then not built: {RoadNetworkEditor.LastRefusal} {RoadNetworkEditor.LastRefusalDetail}";
            if (!(structures.Cost > 0.0)) return "nothing was paid for the tunnel";

            int tunnels = 0, mouths = 0;
            foreach (Entity e in made)
            {
                if (!Em.Exists(e) || !Em.HasComponent<RoadTunnel>(e)) continue;
                tunnels++;
                RoadTunnel how = Em.GetComponentData<RoadTunnel>(e);
                RoadSegment s = Em.GetComponentData<RoadSegment>(e);
                CrossSection inside = SegmentCrossSection.Read(Em, e);
                if (how.Dug.Pinned) return "a new tunnel is marked as an old one";
                if (TunnelMatrix.TooNarrow(section, UndergroundTunnels.SectionOf(Em, e, inside, how, s.Length), TunnelSidewalkRules.Walked(how.Sidewalks)) is string narrow) return narrow;
                for (int end = 0; end < 2; end++)
                {
                    if (!UndergroundTunnels.PortalAtEnd(Em, e, end == 1)) continue;
                    mouths++;
                    if ((end == 1 ? how.PortalEnd : how.PortalStart) == TunnelPortalKind.Auto) return "an end without an entrance";
                }
            }

            return tunnels == 0 ? "no tunnel was built" : mouths != 2 ? $"{mouths} entrances" : null;
        }

        [Test, Category(TestCategories.Slow)]
        public void EveryRoadPathTramAndBuswayIsBuiltAsATunnel()
        {
            var wrong = new List<string>();
            int built = 0;
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Supplemented(RoadPresets.LocalStreet, RoadPresets.Avenue)))
            {
                Assert.That(TunnelMatrix.Excluded(section), Is.Null, name + ": no road is left out");
                foreach (bool high in new[] { true, false })
                {
                    built++;
                    if (Wrong(section, high) is string why) wrong.Add($"{name}, {(high ? "bored" : "from the surface")}: {why}");
                }
            }

            TunnelMatrix.AssertNone(wrong, $"{built} tunnels");
        }

        [Test, Category(TestCategories.Slow)]
        public void EveryRailwayMetroMaglevAndVacuumTubeIsBuiltAsATunnel()
        {
            var wrong = new List<string>();
            var kinds = new HashSet<RailKind>();
            List<(string name, CrossSection section)> all = TunnelMatrix.Distinct(TunnelMatrix.Rails());
            foreach ((string name, CrossSection section) in all)
            {
                string left = TunnelMatrix.Excluded(section);
                string why = Wrong(section);
                if (left != null)
                {
                    if (why == null) wrong.Add($"{name}: built, although: {left}");
                    continue;
                }

                kinds.Add(RailSections.RailOf(section).Kind);
                if (why != null) wrong.Add($"{name}: {why}");
            }

            TunnelMatrix.AssertNone(wrong, $"{all.Count} railways");
            Assert.That(kinds, Is.EquivalentTo((RailKind[])Enum.GetValues(typeof(RailKind))), "every kind of railway");
        }

        [Test]
        public void ChosenDesignsAreBuiltAsChosen()
        {
            var wrong = new List<string>();
            void Try(string id, bool high, DigMethod? dig, TunnelLayout layout, TunnelWish wish, Func<RoadTunnel, bool> right)
            {
                CrossSection section = RoadPresets.Get(id);
                string what = $"{id}, {dig}, {layout}, {wish.Form}, {wish.Fittings}: ";
                if (Wrong(section, high, dig, layout, wish) is string why)
                {
                    wrong.Add(what + why);
                    return;
                }

                using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel));
                using NativeArray<RoadTunnel> hows = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                foreach (RoadTunnel how in hows)
                {
                    if (!right(how)) wrong.Add(what + $"{how.Method}, {how.Layout}, {how.Form}, {how.Fittings}");
                }
            }

            string Rail(RailKind kind) => RailPresets.DefaultId(kind, 2, Electrification.Overhead, RailRules.Current);
            Try(RoadPresets.Motorway, true, DigMethod.TunnelBoring, TunnelLayout.TwinBore, new TunnelWish { Form = TunnelForm.ServiceBore }, h => h.Form == TunnelForm.ServiceBore && h.Layout == TunnelLayout.TwinBore);
            Try(RoadPresets.Motorway, true, DigMethod.TunnelBoring, TunnelLayout.Auto, new TunnelWish { Form = TunnelForm.DoubleDeck }, h => h.Form == TunnelForm.DoubleDeck);
            Try(RoadPresets.Busway, false, DigMethod.CutAndCover, TunnelLayout.Auto, default, h => h.Method == DigMethod.CutAndCover);
            Try(RoadPresets.BuswayPassing, true, DigMethod.TunnelBoring, TunnelLayout.TwinBore, default, h => h.Layout == TunnelLayout.TwinBore);
            Try(RoadPresets.CycleTrack, false, DigMethod.CutAndCover, TunnelLayout.Auto, default, h => h.Method == DigMethod.CutAndCover);
            Try(Rail(RailKind.Heavy), true, DigMethod.TunnelBoring, TunnelLayout.TwinBore, new TunnelWish { Fittings = TunnelFittings.WideShuttles }, h => (h.Fittings & TunnelFittings.WideShuttles) != 0);
            Try(Rail(RailKind.HighSpeed), true, DigMethod.TunnelBoring, TunnelLayout.TwinBore, new TunnelWish { Fittings = TunnelFittings.ReliefDucts }, h => (h.Fittings & TunnelFittings.ReliefDucts) != 0);
            TunnelMatrix.AssertNone(wrong, "the designs");
        }

        [Test]
        public void AWideBoreTakesACarShuttleAndAnOrdinaryOneSaysNo()
        {
            CrossSection line = RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current));
            var plain = new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.TwinBore, Stretch = true };
            RoadTunnel wide = plain;
            wide.Fittings = TunnelFittings.WideShuttles;
            Assert.That(TunnelTrains.Fits(line, plain, 4.08, 5.6, out _, out _), Is.False);
            Assert.That(TunnelTrains.Fits(line, wide, 4.08, 5.6, out float width, out float height), Is.True);
            Assert.That((width, height), Is.EqualTo((TunnelRules.Current.WideShuttleWidth, TunnelRules.Current.WideShuttleHeight)));
            Assert.That(TunnelTrains.Fits(line, plain, 2.9, 4.3, out _, out _), Is.True, "an ordinary train");
            Assert.That(TunnelTrains.Fits(RoadPresets.Get(RoadPresets.Avenue), plain, 9.0, 9.0, out _, out _), Is.True, "no railway");
            Assert.That(UndergroundTunnels.SectionOf(line, wide, 3000f).InnerWidth, Is.GreaterThan(UndergroundTunnels.SectionOf(line, plain, 3000f).InnerWidth));
        }

        [Test]
        public void ARailwaysTunnelFromBeforeStaysAsItWasDugAndARoadsIsNotTouched()
        {
            string four = RailPresets.DefaultId(RailKind.Heavy, 4, Electrification.Overhead, RailRules.Current);
            Assert.That(Wrong(RoadPresets.Get(four)), Is.Null);
            int pinned = UndergroundTunnels.PinAsDugBefore(Em, railwaysOnly: true);
            Assert.That(pinned, Is.GreaterThan(0));
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel)))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    RoadTunnel how = Em.GetComponentData<RoadTunnel>(e);
                    Assert.That(how.Dug.Pinned, Is.True);
                    CrossSection section = SegmentCrossSection.Read(Em, e);
                    float length = Em.GetComponentData<RoadSegment>(e).Length;
                    TunnelSection dug = UndergroundTunnels.SectionOf(Em, e, section, how, length);
                    how.Dug = default;
                    Assert.That(dug.PerBore * dug.Bores, Is.EqualTo(2), "sized as two tracks, as it was");
                    Assert.That(UndergroundTunnels.SectionOf(section, how, length).PerBore * UndergroundTunnels.SectionOf(section, how, length).Bores, Is.EqualTo(4), "a new one for all four");
                }
            }

            Assert.That(Wrong(RoadPresets.Get(RoadPresets.Avenue)), Is.Null);
            Assert.That(UndergroundTunnels.PinAsDugBefore(Em, railwaysOnly: true), Is.Zero);
        }

        [Test]
        public void ASaveOfTheFirstVersionMarksItsRailwayTunnels()
        {
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelBoresSaveSection() };
            foreach ((string id, bool rail) in new[] { (RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current), true), (RoadPresets.Avenue, false) })
            {
                Assert.That(Wrong(RoadPresets.Get(id)), Is.Null, id);
                List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
                foreach (int version in new[] { 2, 1 })
                {
                    foreach (Core.Saving.SaveChunk chunk in saved)
                    {
                        if (chunk.Id == "core.tunnel-bores") chunk.Version = version;   // the two versions are written alike
                    }

                    using var other = new World("Tunnel Matrix Load World");
                    Core.Saving.WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
                    using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
                    using NativeArray<RoadTunnel> hows = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                    Assert.That(hows.Length, Is.GreaterThan(0));
                    foreach (RoadTunnel how in hows) Assert.That(how.Dug.Pinned, Is.EqualTo(rail && version == 1), $"{id}, version {version}");
                }
            }
        }
    }
}
