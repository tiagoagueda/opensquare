using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Replacing in an area (issue #692): what counts as the same thing, what may become what, and what a road keeps. Plain .NET.</summary>
    public class AreaReplaceTests
    {
        static CrossSection Preset(string id) => RoadPresets.Get(id);

        [Test]
        public void TheRowsCountAlikeThingsAndComeInOneOrder()
        {
            var a = new ReplaceKey(ReplaceKind.Roads, "core.avenue");
            var b = new ReplaceKey(ReplaceKind.Roads, "core.local-street");
            var changed = new ReplaceKey(ReplaceKind.Roads, "core.local-street", edited: true);
            var tree = new ReplaceKey(ReplaceKind.Trees, "core.props/tree-lime");
            List<AreaReplace.Row> rows = AreaReplace.Rows(new[] { tree, tree, tree, b, a, b, changed });
            Assert.That(rows.Count, Is.EqualTo(4), "a street changed by hand is a row of its own");
            Assert.That(rows[0].Key, Is.EqualTo(b), "roads first, the most common first");
            Assert.That(rows[0].Count, Is.EqualTo(2));
            Assert.That(rows[1].Key, Is.EqualTo(a), "then by id");
            Assert.That(rows[2].Key, Is.EqualTo(changed));
            Assert.That(rows[3].Key, Is.EqualTo(tree));
            Assert.That(rows[3].Count, Is.EqualTo(3));

            List<AreaReplace.Row> again = AreaReplace.Rows(new[] { changed, b, tree, a, tree, b, tree });
            for (int i = 0; i < rows.Count; i++) Assert.That(again[i].Key, Is.EqualTo(rows[i].Key));
            Assert.That(AreaReplace.Rows(new ReplaceKey[0]), Is.Empty);
        }

        [Test]
        public void ARoadAsItsPresetIsNotEditedWhateverHangsOnIt()
        {
            CrossSection street = Preset(RoadPresets.LocalStreet);
            Assert.That(AreaReplace.IsEdited(street, Preset(RoadPresets.LocalStreet)), Is.False);
            Assert.That(AreaReplace.IsEdited(street.Reversed(), Preset(RoadPresets.LocalStreet)), Is.False);
            CrossSection oneWay = Preset(RoadPresets.OneWayStreet);
            Assert.That(AreaReplace.IsEdited(oneWay.Reversed(), oneWay), Is.False, "drawn the other way");

            CrossSection hung = street.WithStreetLights(false).WithModule(UtilityKind.Water, true)
                .WithNoiseWalls(RoadSide.Right, true).WithOverhead(OverheadWires.Trolleybus, true);
            hung.SpeedLimit = 5f;
            Assert.That(AreaReplace.IsEdited(hung, street), Is.False, "lines, lamps, walls, wires and signs are the place's");

            Assert.That(AreaReplace.IsEdited(street.InsertLane(1, LaneType.Biking), street), Is.True);
            Assert.That(AreaReplace.IsEdited(street, null), Is.True, "its preset is not known any more");

            CrossSection track = Preset(RoadPresets.TramTrack);
            Assert.That(AreaReplace.IsEdited(track.WithTrackGauge(1000), track), Is.False, "a metre-gauge line's own track");
        }

        [Test]
        public void ARoadBecomesOnlyAnotherOfItsNetwork()
        {
            CrossSection street = Preset(RoadPresets.LocalStreet), avenue = Preset(RoadPresets.Avenue), tram = Preset(RoadPresets.TramTrack);
            Assert.That(AreaReplace.MayBecome(street, false, avenue), Is.True);
            Assert.That(AreaReplace.MayBecome(street, false, street), Is.False, "it is that already");
            Assert.That(AreaReplace.MayBecome(street, true, street), Is.True, "one changed by hand can go back to its preset");
            Assert.That(AreaReplace.MayBecome(street, false, tram), Is.False);
            Assert.That(AreaReplace.MayBecome(tram, false, street), Is.False);
            Assert.That(AreaReplace.MayBecome(tram, false, Preset(RoadPresets.TramTrackBallast)), Is.True);
            Assert.That(AreaReplace.MayBecome(null, false, street), Is.False);

            CrossSection ring = RoundaboutDesign.RingSection(RoundaboutSize.Compact, TrafficSide.Right, RoadClass.Local);
            Assert.That(AreaReplace.Replaceable(ring), Is.False, "a roundabout's ring is the roundabout tool's");
            Assert.That(AreaReplace.MayBecome(ring, true, street), Is.False);
        }

        [Test]
        public void ARailwayBecomesOnlyAnotherOfItsKind()
        {
            CrossSection Line(RailKind kind, Electrification power) => Preset(RailPresets.DefaultId(kind, 2, power, RailRules.Current));
            CrossSection diesel = Line(RailKind.Commuter, Electrification.None);
            Assert.That(AreaReplace.MayBecome(diesel, false, Line(RailKind.Commuter, Electrification.Overhead)), Is.True);
            Assert.That(AreaReplace.MayBecome(diesel, false, Line(RailKind.Metro, Electrification.Overhead)), Is.False, "the lines it meets would refuse it");
            Assert.That(AreaReplace.MayBecome(diesel, false, Preset(RoadPresets.LocalStreet)), Is.False);
        }

        [Test]
        public void TheNewRoadKeepsWhatIsThePlaces()
        {
            CrossSection old = Preset(RoadPresets.LocalStreet).WithModule(UtilityKind.Water, true, 2).WithModule(UtilityKind.Sewage, true)
                .WithStreetLights(false).WithNoiseWalls(RoadSide.Left, true, 4f).WithOverhead(OverheadWires.Trolleybus, true);
            old.Link = true;
            CrossSection avenue = Preset(RoadPresets.Avenue);
            CrossSection kept = AreaReplace.Keeping(old, avenue);
            Assert.That(kept.Id, Is.EqualTo(RoadPresets.Avenue));
            Assert.That(kept.Validate(), Is.Empty);
            Assert.That(AreaReplace.IsEdited(kept, avenue), Is.False, "it counts as an avenue from now on");
            Assert.That(kept.Modules, Is.EquivalentTo(old.Modules), "nobody digs up the lines");
            Assert.That(kept.Unlit, Is.True);
            Assert.That(kept.NoiseWalls, Is.EqualTo(NoiseWallSides.Left));
            Assert.That(kept.NoiseWallHeight, Is.EqualTo(4f));
            Assert.That(kept.Overhead & OverheadWires.Trolleybus, Is.EqualTo(OverheadWires.Trolleybus));
            Assert.That(kept.Link, Is.True);
            Assert.That(avenue.Modules, Is.Empty, "the preset itself is left alone");
            Assert.That(avenue.Unlit, Is.False);
        }

        [Test]
        public void LinesMoveInUnderANarrowerRoad()
        {
            CrossSection old = Preset(RoadPresets.Avenue).WithModule(UtilityKind.Water, true, 1).WithModule(UtilityKind.Sewage, true);
            CrossSection kept = AreaReplace.Keeping(old, Preset(RoadPresets.NarrowStreet));
            Assert.That(kept.Validate(), Is.Empty);
            Assert.That(kept.Modules.Count, Is.EqualTo(old.Modules.Count));
            foreach (UndergroundModule m in old.Modules)
            {
                Assert.That(kept.Modules.Exists(k => k.Kind == m.Kind && k.Rating == m.Rating), Is.True, m.Kind.ToString());
            }
        }

        [Test]
        public void AOneWayStreetKeepsItsWay()
        {
            CrossSection oneWay = Preset(RoadPresets.OneWayStreet);
            CrossSection wider = oneWay.Clone(); // a one-way street of two lanes
            wider.Id = "test.one-way-wide";
            int lane = wider.Lanes.FindIndex(l => l.Type == LaneType.Driving);
            wider.Lanes.Insert(lane, wider.Lanes[lane]);
            LaneDirection Way(CrossSection s) => s.Lanes.Find(l => l.Type == LaneType.Driving).Direction;
            Assert.That(wider.IsOneWay, Is.True);
            Assert.That(Way(oneWay.Reversed()), Is.Not.EqualTo(Way(oneWay)));
            Assert.That(Way(AreaReplace.Keeping(oneWay, wider)), Is.EqualTo(Way(oneWay)));
            CrossSection turned = AreaReplace.Keeping(oneWay.Reversed(), wider);
            Assert.That(Way(turned), Is.EqualTo(Way(oneWay.Reversed())));
            Assert.That(AreaReplace.IsEdited(turned, wider), Is.False);
            CrossSection avenue = Preset(RoadPresets.Avenue);
            Assert.That(AreaReplace.IsEdited(AreaReplace.Keeping(oneWay.Reversed(), avenue), avenue), Is.False, "a two-way road is laid as its preset");
        }

        [Test]
        public void TramTrackKeepsItsGauge()
        {
            CrossSection metre = Preset(RoadPresets.TramTrack).WithTrackGauge(1000);
            Assert.That(AreaReplace.Keeping(metre, Preset(RoadPresets.TramTrackBallast)).TrackGaugeMm, Is.EqualTo(1000));
        }

        [Test]
        public void ATreeBecomesATreeAndAPropAProp()
        {
            AssetDefinition Prop(string id) => new AssetDefinition { Id = id, Name = id, Type = BuildingType.Prop };
            AssetDefinition lime = Prop("tree-lime"), oak = Prop("tree-oak"), bench = Prop("bench"), bin = Prop("bin");
            Assert.That(AreaReplace.MayBecome(lime, oak), Is.True);
            Assert.That(AreaReplace.MayBecome(bench, bin), Is.True);
            Assert.That(AreaReplace.MayBecome(lime, bench), Is.False);
            Assert.That(AreaReplace.MayBecome(bench, oak), Is.False);
            Assert.That(AreaReplace.MayBecome(lime, lime), Is.False);
            Assert.That(AreaReplace.MayBecome(null, lime), Is.False);

            AssetDefinition tower = Prop("tower");
            tower.Unique = true;
            Assert.That(AreaReplace.MayBecome(bench, tower), Is.False, "a landmark stands once");
            AssetDefinition bridge = Prop("bridge");
            bridge.Decks.Add(new StructureDeck());
            Assert.That(AreaReplace.TryKindOf(bridge, out _), Is.False, "roads run on it");
            AssetDefinition quay = Prop("quay");
            quay.Port = new PortSpec();
            Assert.That(AreaReplace.TryKindOf(quay, out _), Is.False);
            AssetDefinition kiosk = Prop("kiosk");
            kiosk.Commerce = new AssetCommerce();
            Assert.That(AreaReplace.TryKindOf(kiosk, out _), Is.False, "a firm keeps shop in it");
            Assert.That(AreaReplace.TryKindOf(new AssetDefinition { Id = "house", Type = BuildingType.Residential }, out _), Is.False);
        }

        // ---- Natural woodland -------------------------------------------------

        const byte Natural = 6, Protected = 7;

        static ForestStands Forest()
        {
            var s = new ForestStands(0f, 0f, 1024f, 1024f);
            s.Sync((x, z) => x < 512f ? Natural : Protected, null, null);
            return s;
        }

        [Test]
        public void WoodlandBecomesTheOtherKindAndStaysAWood()
        {
            ForestStands forest = Forest();
            AreaSelection area = AreaSelection.Drag(0f, 0f, 256f, 256f);
            int conifer = WoodlandSwap.Find(forest, area, TreeKind.Broadleaf, out _).Count;
            int broadleaf = WoodlandSwap.Find(forest, area, TreeKind.Conifer, out _).Count;
            Assert.That(conifer + broadleaf, Is.EqualTo(16), "every stand is one or the other");

            var before = new Dictionary<int, Stand>();
            for (int k = 0; k < 16; k++)
            {
                forest.TryGet(k % 4, k / 4, out Stand s);
                before[k] = s;
            }

            uint revision = forest.Revision;
            Assert.That(WoodlandSwap.Swap(forest, area, TreeKind.Conifer).Length, Is.EqualTo(broadleaf));
            if (broadleaf > 0) Assert.That(forest.Revision, Is.GreaterThan(revision));
            int[] swapped = WoodlandSwap.Swap(forest, area, TreeKind.Broadleaf);
            Assert.That(swapped.Length, Is.EqualTo(16));
            Assert.That(WoodlandSwap.Swap(forest, area, TreeKind.Broadleaf), Is.Empty, "once is enough");
            for (int k = 0; k < 16; k++)
            {
                forest.TryGet(k % 4, k / 4, out Stand s);
                Assert.That(s.Kind, Is.EqualTo(TreeKind.Broadleaf));
                Assert.That(s.AgeYears, Is.EqualTo(before[k].AgeYears), "the wood is as old as it was");
                Assert.That(s.VolumePerHa, Is.EqualTo((float)TreeKinds.VolumeAt(TreeKind.Broadleaf, s.Site, s.AgeYears)).Within(0.05f));
                Assert.That(ForestStands.CanopyOf(s), Is.GreaterThan(0f));
            }

            Assert.That(forest.ScarCount, Is.EqualTo(0), "no bare ground");
            Assert.That(forest.FelledTonnes, Is.EqualTo(0.0));
            forest.TryGet(4, 0, out Stand outside);
            Assert.That(outside.VolumePerHa, Is.GreaterThan(0f));
        }

        [Test]
        public void AThinnedStandStaysThinned()
        {
            ForestStands forest = Forest();
            forest.BurnAt(32f, 32f, 0.5);
            forest.TryGet(0, 0, out Stand was);
            TreeKind other = AreaReplace.Other(was.Kind);
            WoodlandSwap.Swap(forest, AreaSelection.Drag(0f, 0f, 60f, 60f), other);
            forest.TryGet(0, 0, out Stand now);
            Assert.That(now.Kind, Is.EqualTo(other));
            Assert.That(now.VolumePerHa / TreeKinds.VolumeAt(now.Kind, now.Site, now.AgeYears), Is.EqualTo(0.5).Within(0.01));
        }

        [Test]
        public void ProtectedWoodsStayAndUndoGivesTheKindBack()
        {
            ForestStands forest = Forest();
            Assert.That(WoodlandSwap.Swap(forest, AreaSelection.Drag(512f, 0f, 768f, 256f), TreeKind.Broadleaf), Is.Empty);
            WoodlandSwap.Find(forest, AreaSelection.Drag(512f, 0f, 768f, 256f), TreeKind.Broadleaf, out int reserve);
            Assert.That(reserve, Is.EqualTo(16));

            AreaSelection area = AreaSelection.Drag(0f, 0f, 256f, 256f);
            WoodlandSwap.Swap(forest, area, TreeKind.Conifer);
            int[] swapped = WoodlandSwap.Swap(forest, area, TreeKind.Broadleaf);
            WoodlandClearing.Clear(forest, AreaSelection.Drag(0f, 0f, 60f, 60f));
            Assert.That(WoodlandSwap.Restore(forest, swapped, TreeKind.Conifer), Is.EqualTo(15), "the cleared one is left");
            forest.TryGet(1, 1, out Stand back);
            Assert.That(back.Kind, Is.EqualTo(TreeKind.Conifer));
            Assert.That(WoodlandSwap.Restore(forest, new[] { -1, 1 << 30 }, TreeKind.Conifer), Is.EqualTo(0), "off the map");
        }
    }
}
