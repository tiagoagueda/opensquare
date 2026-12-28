using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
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

        const string MyPath = "test.my-path";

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

        /// <summary>A hill with a slope of one in one on both sides and 100 m of ground over the line, to go straight into (#1763).</summary>
        public static float Mesa(float x, float z) => Foot + math.clamp(800f - math.abs(x), 0f, 100f);

        /// <summary>Open ground, without a hill.</summary>
        public static float Plain(float x, float z) => Foot;

        public sealed class Source : IHeightSource
        {
            readonly Func<float, float, float> m_Height;
            public Source(Func<float, float, float> height = null) => m_Height = height ?? Ridge;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = m_Height(p.x, p.y);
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

        public static void OpenMap(Func<float, float, float> height = null) =>
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, height == null ? 16f : 8f), new Source(height)), "Ridge");

        /// <summary>
        /// Where a tunnel is built: the ground and a level line through it from <see cref="Reach"/> metres west to as far east of
        /// the middle. The short ones have hills of the same height and slopes as the long ridge, with less road before them and
        /// less tunnel under them: a build's time is that of the ground and the line it works through.
        /// </summary>
        public sealed class Site
        {
            public readonly float Reach;
            readonly float m_Z, m_Size, m_Cell;
            readonly Func<float, float, float> m_Ground;

            public Site(Func<float, float, float> ground, float reach, float z, float size, float cell) =>
                (m_Ground, Reach, m_Z, m_Size, m_Cell) = (ground, reach, z, size, cell);

            public void Open() => MapSession.Open(new TerrainMap(MapDefinition.Create(m_Size, m_Size, m_Cell), new Source(m_Ground)), "Tunnel matrix");

            public Bezier3 Line => Bezier3.Line(new float3(-Reach, 0f, m_Z), new float3(Reach, 0f, m_Z));
        }

        /// <summary>The long ridge where it is high, and where it is low.</summary>
        public static readonly Site HighRidge = new Site(Ridge, TunnelMatrix.Reach, HighZ, 4096f, 16f), LowRidge = new Site(Ridge, TunnelMatrix.Reach, LowZ, 4096f, 16f);

        /// <summary>A hill of 100 m whose first 150 m rise gently, 3 in 10: the ground's own pick there is a cutting.</summary>
        public static readonly Site Rise = new Site((x, z) => Foot + math.clamp((230f - math.abs(x)) * 0.3f, 0f, 45f) + math.clamp(80f - math.abs(x), 0f, 55f), 270f, 0f, 1024f, 2f);

        /// <summary>A bank of 20 m, as gentle: dug from the surface.</summary>
        public static readonly Site Bank = new Site((x, z) => Foot + math.clamp((190f - math.abs(x)) * 0.3f, 0f, 20f), 230f, 0f, 1024f, 2f);

        /// <summary>A hillside of one in one on both sides, 100 m high, as <see cref="Mesa"/>.</summary>
        public static readonly Site Hillside = new Site((x, z) => Foot + math.clamp(180f - math.abs(x), 0f, 100f), 230f, 0f, 1024f, 2f);

        /// <summary>Open ground without a hill, for ramps as long as the gentlest railway's.</summary>
        public static readonly Site Flat = new Site(Plain, TunnelMatrix.Reach, 0f, 4096f, 8f);

        /// <summary>A level line through the ridge, as the planner samples one.</summary>
        public static float3[] Profile(bool high)
        {
            const int Steps = 340;
            var profile = new float3[Steps + 1];
            for (int i = 0; i <= Steps; i++) profile[i] = new float3(math.lerp(-Reach, Reach, i / (float)Steps), Foot, high ? HighZ : LowZ);
            return profile;
        }

        /// <summary>Every road and path preset, and a path of the player's own, its strips as narrow as the lane editor lets them be or wider.</summary>
        public static List<(string name, CrossSection section)> Roads()
        {
            var all = new List<(string, CrossSection)>();
            foreach (string id in RoadPresets.Ids) all.Add((id, RoadPresets.Get(id)));
            all.Add(("a path of the player's own", new CrossSection(MyPath, "My path", RoadClass.Footway, 20f / 3.6f, new[]
            {
                new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 1.8f), new LaneSpec(LaneType.Biking, LaneDirection.Backward, 1.6f),
                new LaneSpec(LaneType.Biking, LaneDirection.Forward, 1.6f), new LaneSpec(LaneType.Planting, LaneDirection.Both, LaneType.Planting.MinWidth()),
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

        /// <summary>The roads and paths, then each kind of railway: a case each for the tests that build them, so that none runs too long and a new kind has its own.</summary>
        public static IEnumerable<string> Families()
        {
            yield return "roads";
            foreach (RailKind kind in (RailKind[])Enum.GetValues(typeof(RailKind))) yield return kind.ToString();
        }

        /// <summary>Every road and path of a family (<see cref="Families"/>), those with supplements too, or every one of its railways.</summary>
        static IEnumerable<(string name, CrossSection section)> All(string family) =>
            family == "roads" ? Roads().Concat(Supplemented(RoadPresets.LocalStreet, RoadPresets.Avenue)) : Rails().Where(r => RailSections.RailOf(r.section).Kind.ToString() == family);

        /// <summary>
        /// What is built of a family: one of each shape of tunnel in it. A shape is what runs in it (a road's use, a railway's
        /// tracks, with a wire or without, on tyres, a rack or glass-topped), whether it can have a bore each way and two decks,
        /// and the width of its box to 3 m; the path of the player's own is one by itself. Presets of one shape differ in the metres of their bores, their gauge, voltage and
        /// slopes, all of which the design tests go through preset by preset (<see cref="TunnelMatrixDesignTests"/>).
        /// </summary>
        public static List<(string name, CrossSection section)> Shapes(string family)
        {
            var seen = new HashSet<string>();
            var shapes = new List<(string, CrossSection)>();
            foreach ((string name, CrossSection section) in All(family))
            {
                RailCrossSection rail = RailSections.RailOf(section);
                TunnelSection box = UndergroundTunnels.SectionOf(section, DigMethod.CutAndCover, TunnelLayout.SingleBore, 0f, DigClass.Soil);
                string wide = rail == null ? ((int)math.round(box.InnerWidth / 3f)).ToString() : $"{rail.TrackCount} {rail.Electrification == Electrification.Overhead} {rail.RubberTyred} {rail.RackSystem != null} {rail.Glazed}";
                if (seen.Add($"{UndergroundTunnels.UseOf(section)} {section.IsStairs} {UndergroundTunnels.CanHaveTwinBores(section)} {UndergroundTunnels.CanHave(section, TunnelForm.DoubleDeck)} {section.Id == MyPath} {wide}")) shapes.Add((name, section));
            }

            return shapes;
        }

        /// <summary>What of a family is built down slopes: one of each set of limits (<see cref="UndergroundTunnels.GradesOf"/>) of each use.</summary>
        public static List<(string name, CrossSection section)> Slopes(string family)
        {
            var seen = new HashSet<string>();
            return All(family).Where(a => Excluded(a.section) == null && seen.Add($"{UndergroundTunnels.UseOf(a.section)} {a.section.IsStairs} {UndergroundTunnels.GradesOf(a.section)}")).ToList();
        }

        /// <summary>
        /// One of each set of presets whose tunnels are the same in kind, tracks, power, tyres, rack and slopes, and whose
        /// bores are the same size to the centimetre: they differ in what a tunnel does not see.
        /// </summary>
        public static List<(string name, CrossSection section)> Distinct(IEnumerable<(string name, CrossSection section)> all)
        {
            int Size(float metres) => (int)math.round(metres * 100f);
            var seen = new HashSet<string>();
            var distinct = new List<(string, CrossSection)>();
            foreach ((string name, CrossSection section) in all)
            {
                RailCrossSection rail = RailSections.RailOf(section);
                TunnelSection round = UndergroundTunnels.SectionOf(section, DigMethod.TunnelBoring, TunnelLayout.TwinBore, 0f, DigClass.Soil);
                TunnelSection box = UndergroundTunnels.SectionOf(section, DigMethod.CutAndCover, TunnelLayout.SingleBore, 0f, DigClass.Soil);
                if (seen.Add($"{rail?.Kind} {rail?.TrackCount} {rail?.Electrification} {rail?.Glazed} {rail?.RubberTyred} {rail?.RackSystem} {rail?.SecondGaugeMm > 0} {UndergroundTunnels.GradesOf(section)} " +
                    $"{Size(round.InnerWidth)} {Size(box.InnerWidth)} {Size(box.InnerHeight)}")) distinct.Add((name, section));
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

                if (section.Validate().Count > 0) wrong.Add($"{name}: {string.Join(' ', section.Validate())}");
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

        /// <summary>A level line through the hill that is open now, its mouths placed by the rule of every tunnel.</summary>
        static UndergroundTunnels.Result Enter(CrossSection section, float3[] profile, TunnelWish wish)
        {
            bool[] inTunnel = UndergroundTunnels.InTunnel(MapSession.Current, profile, section, null, wish.Form, UndergroundTunnels.OverheadOf(section, wish), UndergroundTunnels.WideOf(section, wish));
            var mouths = new TunnelMouthPlan();
            mouths.Add(profile, inTunnel);
            mouths.Place(MapSession.Current, section, null, wish, true, true);
            return UndergroundTunnels.Assess(profile, inTunnel, section, null, TunnelLayout.Auto, null, null, true, wish: wish, mouths: mouths);
        }

        [Test]
        public void EveryTypeGoesStraightIntoASteepHillsideAndDownACuttingInOpenGround()
        {
            var wrong = new List<string>();
            int dug = 0;
            foreach (bool steep in new[] { true, false })
            {
                MapSession.Close();
                TunnelMatrix.OpenMap(steep ? TunnelMatrix.Mesa : (Func<float, float, float>)null);
                foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Supplemented(RoadPresets.LocalStreet, RoadPresets.Avenue)).Concat(TunnelMatrix.Rails()))
                {
                    if (TunnelMatrix.Excluded(section) != null) continue;
                    foreach (MouthApproach asked in new[] { MouthApproach.Auto, MouthApproach.Cutting, MouthApproach.Straight })
                    {
                        dug++;
                        string what = $"{name}, {(steep ? "hillside" : "open ground")}, {asked}";
                        UndergroundTunnels.Result r = Enter(section, m_High, new TunnelWish { ApproachStart = asked, ApproachEnd = asked });
                        if (!steep && asked == MouthApproach.Straight)
                        {
                            if (r.Problem != TunnelMouthPlacing.TooFlat) wrong.Add($"{what}: {r.Problem ?? "not refused"}");
                            continue;
                        }

                        MouthApproach right = asked != MouthApproach.Auto ? asked : steep ? MouthApproach.Straight : MouthApproach.Cutting;
                        if (r.Problem != null) wrong.Add($"{what}: {r.Problem}");
                        else if (r.ApproachStart != right || r.ApproachEnd != right) wrong.Add($"{what}: {r.ApproachStart} and {r.ApproachEnd}");
                    }
                }
            }

            TunnelMatrix.AssertNone(wrong, $"{dug} tunnels");
        }

        [Test]
        public void EveryTypeHasEveryKindOfEntranceItMayHave()
        {
            var wrong = new List<string>();
            var had = new HashSet<TunnelPortalKind>();
            MapSession.Close();
            TunnelMatrix.OpenMap(TunnelMatrix.Mesa);
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Distinct(TunnelMatrix.Rails())))
            {
                if (TunnelMatrix.Excluded(section) != null) continue;
                foreach (TunnelPortalKind kind in (TunnelPortalKind[])Enum.GetValues(typeof(TunnelPortalKind)))
                {
                    // A long hood is vented by itself; the game's own pick is in every other test.
                    if (kind == TunnelPortalKind.Auto || kind == TunnelPortalKind.VentedHood || !TunnelPortals.Allows(UndergroundTunnels.UseOf(section), kind)) continue;
                    UndergroundTunnels.Result r = Enter(section, m_High, new TunnelWish { PortalStart = kind, PortalEnd = kind });
                    bool Is(TunnelPortalKind built) => built == kind || (kind == TunnelPortalKind.Hood && built == TunnelPortalKind.VentedHood);
                    if (r.Problem != null) wrong.Add($"{name}, {kind}: {r.Problem}");
                    else if (!Is(r.PortalStart) || !Is(r.PortalEnd)) wrong.Add($"{name}, {kind}: {r.PortalStart} and {r.PortalEnd}");
                    else if (TunnelPortals.OnRamp(kind) != (r.ApproachStart == MouthApproach.Cutting)) wrong.Add($"{name}, {kind}: {r.ApproachStart}");
                    else had.Add(kind);
                }
            }

            TunnelMatrix.AssertNone(wrong, "the entrances");
            Assert.That(had.Count, Is.EqualTo(Enum.GetValues(typeof(TunnelPortalKind)).Length - 2), "each is for something");
        }

        /// <summary>
        /// What a tunnel says that goes down from open ground at one slope, <paramref name="run"/> metres of it below its mouth.
        /// A railway's slope is no matter of its tunnel's design: the road editor holds the line to it, with the rule asked here
        /// (<see cref="TunnelGrades.OnlyShortRampsSteeper"/>); <see cref="TunnelMatrixEcsTests"/> asks the editor itself.
        /// </summary>
        static string Down(CrossSection section, float grade, float run)
        {
            const float Ground = 20f;
            float deep = UndergroundTunnels.TunnelFrom(section) + grade * run, length = deep / grade;
            int steps = math.max(8, (int)math.ceil(length / 4f));
            var profile = new float3[steps + 1];
            for (int i = 0; i <= steps; i++) profile[i] = new float3(-length * 0.5f + length * i / steps, Ground - deep * i / steps, 0f);
            bool[] inTunnel = UndergroundTunnels.InTunnel(MapSession.Current, profile, section);
            GradeLimits limits = UndergroundTunnels.GradesOf(section);
            string said = UndergroundTunnels.Assess(profile, inTunnel, section, null, TunnelLayout.Auto, null, null, true, limits: limits).Problem;
            if (said != null || section.Network != TrackNetwork.Rail) return said;
            var below = new List<System.Numerics.Vector3>();
            for (int i = 0; i <= steps; i++)
            {
                if (inTunnel[i]) below.Add(new System.Numerics.Vector3(profile[i].x, profile[i].y, profile[i].z));
            }

            Assert.That(below.Count, Is.GreaterThan(2), "it reaches a tunnel");
            return TunnelGrades.OnlyShortRampsSteeper(limits, below, below.Select(_ => true).ToList(), 0, below.Count - 1) ? null : TunnelSafety.TooSteep;
        }

        [Test]
        public void EveryTypeMayBeAsSteepAsItsLimitAndNoSteeper()
        {
            var wrong = new List<string>();
            MapSession.Close();
            TunnelMatrix.OpenMap(TunnelMatrix.Plain);
            foreach ((string name, CrossSection section) in TunnelMatrix.Roads().Concat(TunnelMatrix.Supplemented(RoadPresets.LocalStreet, RoadPresets.Avenue)).Concat(TunnelMatrix.Rails()))
            {
                if (TunnelMatrix.Excluded(section) != null) continue;
                GradeLimits l = UndergroundTunnels.GradesOf(section);
                void Try(string what, float grade, float run, bool allowed)
                {
                    string said = Down(section, grade, run);
                    if (allowed ? said != null : !TunnelSafety.IsGrade(said)) wrong.Add($"{name} ({l}), {what}, {grade:P2} for {run:0} m: {said ?? "not refused"}");
                }

                // A short ramp at its steepest, and a step beyond that.
                float brief = l.HasShort ? math.min(l.ShortLength * 0.6f, 240f) : math.min(240f, 40f / l.Normal);
                Try("ramp", l.Short * 0.999f, brief, true);
                Try("ramp", l.Short * 1.02f + 0.002f, brief, false);
                Try("gentle", l.Gentle, 240f, true);
                if (!l.HasShort || l.ShortLength > 600f) continue;
                // A long one at the slope for any length, and a step beyond that.
                float longer = l.ShortLength + 120f;
                Try("long", l.Normal * 0.999f, longer, true);
                Try("long", l.Normal * 1.02f + 0.002f, longer, false);
            }

            TunnelMatrix.AssertNone(wrong, "the slopes");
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

        [Test]
        public void TwinBoresDugForShuttlesMayHaveReliefDucts()
        {
            // Two tracks 4.0 m apart: ordinary trains share a bore, car shuttles cannot pass each other in one.
            CrossSection line = RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current));
            var both = new TunnelWish { Fittings = TunnelFittings.ReliefDucts | TunnelFittings.WideShuttles };
            Assert.That(UndergroundTunnels.FittingRefusal(line, TunnelFittings.ReliefDucts, null, TunnelLayout.Auto, default), Is.Not.Null, "one bore");
            Assert.That(UndergroundTunnels.FittingRefusal(line, TunnelFittings.ReliefDucts, null, TunnelLayout.Auto, both), Is.Null);
            Assert.That(UndergroundTunnels.Fitting(line, null, TunnelLayout.Auto, both).Fittings, Is.EqualTo(both.Fittings), "and the tool keeps them");
            Assert.That(UndergroundTunnels.Fitting(line, null, TunnelLayout.Auto, new TunnelWish { Fittings = TunnelFittings.ReliefDucts }).Fittings, Is.EqualTo(TunnelFittings.None));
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
            Assert.That(UndergroundTunnels.IsOneWay(oneWay, TunnelDugRule.BeforeLoadingGauge), Is.EqualTo(oneWay.IsOneWay), "a tunnel dug before keeps what it was dug by");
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
    /// The tunnel matrix built (#1763): every family of way the game ships is drawn through a hill as the road tool draws
    /// it, planned without a refusal, built, and has bores that hold it, an entrance at each end and a price. A build takes
    /// a second or so, so one of each shape of tunnel in a family is built (<see cref="TunnelMatrix.Shapes"/>), through short hills;
    /// every preset, with its own bores, gauge, power, slopes and entrances, is designed in <see cref="TunnelMatrixDesignTests"/>.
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
        void Clear(TunnelMatrix.Site site)
        {
            MapSession.Close();
            m_World.Dispose();
            m_World = new World("Tunnel Matrix Test World");
            site.Open();
            GroundModel.Current = new TunnelMatrix.Ground();
        }

        /// <summary>What is wrong with a tunnel of a section through a site's hill (none given: the long ridge), planned and built as the tool does it, or null.</summary>
        string Wrong(CrossSection section, TunnelMatrix.Site site = null, DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, TunnelWish wish = default,
            MouthApproach comes = MouthApproach.Auto)
        {
            site ??= TunnelMatrix.HighRidge;
            Clear(site);
            Bezier3 line = site.Line;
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
                    TunnelRunning running = TunnelRunning.Of(Em, e);
                    bool straight = (end == 1 ? running.ApproachEnd : running.ApproachStart) == MouthApproach.Straight;
                    if (comes != MouthApproach.Auto && straight != (comes == MouthApproach.Straight)) return straight ? "straight into the hillside" : "in a cutting";
                }
            }

            return tunnels == 0 ? "no tunnel was built" : mouths != 2 ? $"{mouths} entrances" : null;
        }

        [Test, Category(TestCategories.Slow), Timeout(TestTimeouts.Slow)]
        public void EveryShapeOfRoadPathTramAndBuswayIsBuiltAsATunnel()
        {
            var wrong = new List<string>();
            List<(string name, CrossSection section)> all = TunnelMatrix.Shapes("roads");
            foreach ((string name, CrossSection section) in all)
            {
                Assert.That(TunnelMatrix.Excluded(section), Is.Null, name + ": no road is left out");
                // Both hills rise gently: the ground's own pick there is a cutting.
                if (Wrong(section, TunnelMatrix.Rise, comes: MouthApproach.Cutting) is string deep) wrong.Add($"{name}, deep: {deep}");
                if (Wrong(section, TunnelMatrix.Bank, comes: MouthApproach.Cutting) is string low) wrong.Add($"{name}, from the surface: {low}");
            }

            TunnelMatrix.AssertNone(wrong, $"{all.Count} roads and paths");
            Assert.That(all.Select(a => UndergroundTunnels.UseOf(a.section)).Distinct(), Is.EquivalentTo(new[] { TunnelUse.Road, TunnelUse.BusRoad, TunnelUse.Tram, TunnelUse.FootCycle }), "roads, busways, tram tracks and paths");
        }

        [Test, Category(TestCategories.Slow), Timeout(TestTimeouts.Slow)]
        public void EveryShapeOfRailwayMetroMaglevAndVacuumTubeIsBuiltAsATunnel([Values] RailKind kind)
        {
            var wrong = new List<string>();
            int built = 0;
            List<(string name, CrossSection section)> all = TunnelMatrix.Shapes(kind.ToString());
            foreach ((string name, CrossSection section) in all)
            {
                string left = TunnelMatrix.Excluded(section);
                string why = Wrong(section, TunnelMatrix.Rise, comes: MouthApproach.Cutting);
                if (left != null)
                {
                    if (why == null) wrong.Add($"{name}: built, although: {left}");
                    continue;
                }

                built++;
                if (why != null) wrong.Add($"{name}: {why}");
            }

            TunnelMatrix.AssertNone(wrong, $"{all.Count} railways");
            Assert.That(built, Is.GreaterThan(0), "every kind of railway");
        }

        /// <summary>Down a cutting on a gentle rise, the ground's own pick, is what the two tests above build.</summary>
        [Category(TestCategories.Slow), Timeout(TestTimeouts.Slow), TestCaseSource(typeof(TunnelMatrix), nameof(TunnelMatrix.Families))]
        public void EveryShapeIsBuiltStraightIntoAHillsideAndDownACutting(string family)
        {
            var wrong = new List<string>();
            foreach ((string name, CrossSection section) in TunnelMatrix.Shapes(family))
            {
                if (TunnelMatrix.Excluded(section) != null) continue;
                if (Wrong(section, TunnelMatrix.Hillside, comes: MouthApproach.Straight) is string cliff) wrong.Add($"{name}, the ground's pick at a hillside: {cliff}");
                var asked = new TunnelWish { ApproachStart = MouthApproach.Cutting, ApproachEnd = MouthApproach.Cutting };
                if (Wrong(section, TunnelMatrix.Hillside, wish: asked, comes: MouthApproach.Cutting) is string cutting) wrong.Add($"{name}, a cutting asked for there: {cutting}");
            }

            TunnelMatrix.AssertNone(wrong, "the entrances");
        }

        /// <summary>A line down from open ground at one slope, <paramref name="run"/> metres of it below its mouth, as the tool plans it; built when it can be.</summary>
        string Down(CrossSection section, float grade, float run, out bool refusedForSlope)
        {
            Clear(TunnelMatrix.Flat);
            float deep = UndergroundTunnels.TunnelFrom(section) + grade * run, half = deep / grade * 0.5f;
            Bezier3 line = Bezier3.Line(new float3(-half, 20f, 0f), new float3(half, 20f, 0f));
            var shape = new RoadShape(BridgeStyle.Auto, 0f, -deep);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, line, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: shape);
            refusedForSlope = plan.Issue == RoadPlan.Problem.TooSteep || (plan.Issue == RoadPlan.Problem.Tunnel && TunnelSafety.IsGrade(plan.Tunnel.Problem));
            if (!plan.Valid) return $"{plan.Issue}, {RoadPlanText.Why(plan, section)}";
            return RoadNetworkEditor.BuildRoad(Em, line, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _, shape: shape) > 0
                ? null : "planned, then not built: " + RoadNetworkEditor.LastRefusal;
        }

        [Category(TestCategories.Slow), Timeout(TestTimeouts.Slow), TestCaseSource(typeof(TunnelMatrix), nameof(TunnelMatrix.Families))]
        public void EveryUseIsBuiltAtItsLimitAndRefusedWithTheReasonBeyond(string family)
        {
            var wrong = new List<string>();
            foreach ((string name, CrossSection section) in TunnelMatrix.Slopes(family))
            {
                GradeLimits l = UndergroundTunnels.GradesOf(section);
                // All of a railway's ramp counts, of a road's only what is in the tunnel: both stay short here, or use the slope for any length.
                float whole = UndergroundTunnels.TunnelFrom(section) / l.Short + 60f;
                bool brief = l.HasShort && 20f <= l.ShortLength && (section.Network != TrackNetwork.Rail || whole <= l.ShortLength);
                float steepest = brief ? l.Short : l.Normal, run = brief ? math.min(60f, l.ShortLength * 0.6f) : math.max(60f, l.ShortLength + 60f);
                if (run * steepest > 60f) run = 60f / steepest;   // too deep for the map: a slope over the short one is refused at any length
                if (Down(section, steepest * 0.999f, run, out _) is string why) wrong.Add($"{name} ({l}) at {steepest:P1}: {why}");
                if (Down(section, l.Short * 1.02f + 0.002f, run, out bool slope) == null || !slope) wrong.Add($"{name} ({l}) beyond {l.Short:P1}: not refused for its slope");
            }

            TunnelMatrix.AssertNone(wrong, "the slopes");
        }

        [Test]
        public void ChosenDesignsAreBuiltAsChosen()
        {
            var wrong = new List<string>();
            void Try(string id, TunnelMatrix.Site site, DigMethod? dig, TunnelLayout layout, TunnelWish wish, Func<RoadTunnel, bool> right)
            {
                CrossSection section = RoadPresets.Get(id);
                string what = $"{id}, {dig}, {layout}, {wish.Form}, {wish.Fittings}: ";
                if (Wrong(section, site, dig, layout, wish) is string why)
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
            Try(RoadPresets.Motorway, TunnelMatrix.HighRidge, DigMethod.TunnelBoring, TunnelLayout.TwinBore, new TunnelWish { Form = TunnelForm.ServiceBore }, h => h.Form == TunnelForm.ServiceBore && h.Layout == TunnelLayout.TwinBore);
            Try(RoadPresets.Motorway, TunnelMatrix.HighRidge, DigMethod.TunnelBoring, TunnelLayout.Auto, new TunnelWish { Form = TunnelForm.DoubleDeck }, h => h.Form == TunnelForm.DoubleDeck);
            Try(RoadPresets.Busway, TunnelMatrix.LowRidge, DigMethod.CutAndCover, TunnelLayout.Auto, default, h => h.Method == DigMethod.CutAndCover);
            Try(RoadPresets.BuswayPassing, TunnelMatrix.HighRidge, DigMethod.TunnelBoring, TunnelLayout.TwinBore, default, h => h.Layout == TunnelLayout.TwinBore);
            Try(RoadPresets.CycleTrack, TunnelMatrix.LowRidge, DigMethod.CutAndCover, TunnelLayout.Auto, default, h => h.Method == DigMethod.CutAndCover);
            Try(Rail(RailKind.Heavy), TunnelMatrix.HighRidge, DigMethod.TunnelBoring, TunnelLayout.TwinBore, new TunnelWish { Fittings = TunnelFittings.WideShuttles }, h => (h.Fittings & TunnelFittings.WideShuttles) != 0);
            Try(Rail(RailKind.HighSpeed), TunnelMatrix.HighRidge, DigMethod.TunnelBoring, TunnelLayout.TwinBore, new TunnelWish { Fittings = TunnelFittings.ReliefDucts }, h => (h.Fittings & TunnelFittings.ReliefDucts) != 0);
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
        public void TheWireOfAWideBoreIsOverTheShuttlesAndOneFromBeforeSaysItIsTooLow()
        {
            CrossSection line = RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current));
            var how = new RoadTunnel
            {
                Method = DigMethod.TunnelBoring, Layout = TunnelLayout.TwinBore, Stretch = true, Overhead = TunnelOverhead.ConductorRail, OverheadBore = TunnelOverhead.ConductorRail,
                Fittings = TunnelFittings.WideShuttles,
            };
            // 5.6 m of shuttle and 0.25 m (up to 3 kV) or 0.27 m of air under the wire.
            float wire = UndergroundTunnels.WireHeight(line, how, out float tallest, out bool tooLow);
            Assert.That((tallest, tooLow), Is.EqualTo((5.6f, false)));
            Assert.That(wire, Is.InRange(5.849f, 5.871f));
            Assert.That(UndergroundTunnels.SectionOf(line, how, 3000f).InnerHeight, Is.GreaterThan(wire));

            how.Dug.Rule = TunnelDugRule.BeforeLoadingGauge;
            Assert.That(UndergroundTunnels.WireHeight(line, how, out _, out tooLow), Is.EqualTo(5.1f).Within(1e-3f), "a bore from before the rule keeps its wire");
            Assert.That(tooLow, Is.True);

            how.Dug.Rule = TunnelDugRule.Today;
            how.Fittings = TunnelFittings.None;
            Assert.That(UndergroundTunnels.WireHeight(line, how, out _, out tooLow), Is.EqualTo(5.1f).Within(1e-3f), "an ordinary main line");
            Assert.That(tooLow, Is.False);
        }

        [Test]
        public void ARailwaysTunnelFromBeforeStaysAsItWasDug()
        {
            string four = RailPresets.DefaultId(RailKind.Heavy, 4, Electrification.Overhead, RailRules.Current);
            Assert.That(Wrong(RoadPresets.Get(four)), Is.Null);
            int pinned = UndergroundTunnels.PinAsDugBefore(Em, TunnelDugRule.BeforeLoadingGauge);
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
        }

        [Test]
        public void TunnelsOfAFirstVersionSaveKeepTheirBoresAndEquipment()
        {
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelBoresSaveSection() };
            foreach (string id in new[] { RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current), RoadPresets.Avenue, RoadPresets.TrunkRoad, RoadPresets.LocalStreetParking })
            {
                Assert.That(Wrong(RoadPresets.Get(id)), Is.Null, id);
                List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
                foreach (int version in new[] { 2, 1 })
                {
                    foreach (Core.Saving.SaveChunk chunk in saved)
                    {
                        if (chunk.Id == "core.tunnel-bores") chunk.Version = version;   // both versions say as much of a tunnel without a mark
                    }

                    using var other = new World("Tunnel Matrix Load World");
                    Core.Saving.WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
                    using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
                    using NativeArray<RoadTunnel> hows = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                    Assert.That(hows.Length, Is.GreaterThan(0));
                    CrossSection section = RoadPresets.Get(id);
                    foreach (RoadTunnel how in hows)
                    {
                        Assert.That(how.Dug.Rule, Is.EqualTo(version == 1 ? TunnelDugRule.BeforeLoadingGauge : TunnelDugRule.Today), $"{id}, version {version}");
                        if (section.Network == TrackNetwork.Rail) continue;
                        // A road's bores were dug for every strip already: they are the same by both rules.
                        RoadTunnel built = how;
                        built.Dug = default;
                        TunnelSection bores = UndergroundTunnels.SectionOf(section, how, 3000f);
                        Assert.That(TunnelLaneChanges.Same(bores, UndergroundTunnels.SectionOf(section, built, 3000f)), Is.True, id);
                        // Of its equipment the lay-bys differ, in one bore for both ways beside a hard shoulder.
                        bores.Bores = 1;
                        int LayBys(in RoadTunnel t) => TunnelSafety.Equip(UndergroundTunnels.BriefOf(section, bores, t, 3000f, 0f, 30f, 0.02f), TunnelRules.Current).LayBys;
                        bool spared = version == 1 && section.Has(LaneType.Shoulder);
                        Assert.That(LayBys(how), Is.EqualTo(spared ? 0 : LayBys(built)), $"{id}, version {version}");
                        if (section.Has(LaneType.Shoulder)) Assert.That(LayBys(built), Is.GreaterThan(0));
                    }
                }
            }
        }

        [Test]
        public void AFirstVersionSaveTellsTheOlderTunnelsApart()
        {
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelBoresSaveSection() };
            Assert.That(Wrong(RoadPresets.Get(RoadPresets.LocalStreetParking)), Is.Null);
            Assert.That(UndergroundTunnels.PinAsDugBefore(Em), Is.GreaterThan(0));
            List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
            foreach (Core.Saving.SaveChunk chunk in saved)
            {
                if (chunk.Id == "core.tunnel-bores") chunk.Version = 1;   // a mark of 1 is the first version's "yes"
            }

            using var other = new World("Tunnel Matrix Older Load World");
            Core.Saving.WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
            using EntityQuery q = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
            using NativeArray<RoadTunnel> hows = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
            Assert.That(hows.Length, Is.GreaterThan(0));
            foreach (RoadTunnel how in hows) Assert.That(how.Dug.Rule, Is.EqualTo(TunnelDugRule.BeforeStrips));
        }
    }
}
