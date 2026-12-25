using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The station parts' models (#1390): every placed kind has one, named as the catalog names it, shipped at the size
    /// its table says, built for the rules' stairs, escalators, ramps and lifts; and how the view fits them to a part
    /// (<see cref="StationPartModels.Pieces"/>): stretched, repeated in sections, turned to the edge, going down, on
    /// trestles, with a crossing's lights. Plain .NET.
    /// </summary>
    public class StationPartModelsTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();

        static IEnumerable<StationPartKind> Placed()
        {
            for (int k = 1; k <= 26; k++) yield return (StationPartKind)k;
        }

        [Test]
        public void EveryPlacedKindHasTheModelTheCatalogNames()
        {
            foreach (StationPartKind kind in Placed())
            {
                PartModel model = StationPartModels.Of(kind);
                Assert.IsTrue(model.IsSet, kind + " has a model");
                Assert.That(model.Id, Is.EqualTo(StationPartCatalog.ModelId(kind)), kind + ": the catalog's id");
                Assert.That(model.Length, Is.GreaterThan(0f), kind + ": built for a length");
                Assert.That(model.Width, Is.GreaterThan(0f), kind + ": built for a width");
            }

            Assert.IsFalse(StationPartModels.Of(StationPartKind.StationBox).IsSet, "the box is a volume, not a model");
            Assert.IsFalse(StationPartModels.Of(StationPartKind.Cavern).IsSet);
            Assert.That(StationPartModels.Pieces(new PartPose { Kind = StationPartKind.StationBox }, new List<PartPiece>()), Is.EqualTo(0));
        }

        [Test]
        public void TheModelsAreBuiltForTheRulesSizes()
        {
            Assert.That(StationPartModels.Of(StationPartKind.Stairs).Length, Is.EqualTo(Rules.Stairs.Length(4.8f)).Within(1e-3), "stairs for a 4.8 m rise");
            Assert.That(StationPartModels.Of(StationPartKind.Escalator).Length, Is.EqualTo(Rules.Stairs.EscalatorLength(4.8f)).Within(1e-3));
            Assert.That(StationPartModels.Of(StationPartKind.Ramp).Length, Is.EqualTo(Rules.Ramp.Length(1f) + 2f * Rules.Ramp.LandingLength).Within(1e-3), "a ramp for 1 m");
            Assert.That(StationPartModels.Of(StationPartKind.EndRamp).Length, Is.EqualTo(StationPartChecks.EndRampLength(550, Rules)).Within(1e-3), "an end ramp for 550 mm");
            (float liftLength, float liftWidth) = StationPartChecks.Footprint(StationPartKind.Lift, 4.8f, Rules, StationPartCosts.Default());
            Assert.That(StationPartModels.Of(StationPartKind.Lift).Length, Is.EqualTo(liftLength).Within(1e-3));
            Assert.That(StationPartModels.Of(StationPartKind.Lift).Width, Is.EqualTo(liftWidth).Within(1e-3));
            Assert.That(StationPartModels.DeckDepth, Is.EqualTo(Rules.Stairs.DeckDepth).Within(1e-4), "the footbridge's deck as the rules'");
        }

        [Test]
        public void EachModelIsShippedAtItsSize()
        {
            string assets = Assets();
            Assert.IsNotNull(assets, "core.stations' assets folder");
            var models = new List<PartModel> { StationPartModels.Support, StationPartModels.CrossingLight, StationPartModels.CanopyColumn, StationPartModels.StairWell };
            foreach (StationPartKind kind in Placed()) models.Add(StationPartModels.Of(kind));
            foreach (PartModel model in models)
            {
                string id = model.Id.Substring(model.Id.IndexOf('/') + 1);
                string toml = Path.Combine(assets, id, "asset.toml");
                Assert.IsTrue(File.Exists(toml), id + " is shipped");
                Assert.IsTrue(File.Exists(Path.Combine(assets, id, "model.glb")), id + ": its model");
                string text = File.ReadAllText(toml);
                float width = Number(text, "width_m"), depth = Number(text, "depth_m"), height = Number(text, "height_m");
                Assert.That(width, Is.InRange(model.Width - 0.2f, model.Width + 1.4f), id + ": as wide as built for, with its rails and eaves");
                Assert.That(depth, Is.InRange(0.25f, model.Length + 0.3f), id + ": no longer than built for");
                if (model.Fit == PartModelFit.Footprint || model.Fit == PartModelFit.Sections)
                {
                    Assert.That(height, Is.EqualTo(model.Rise).Within(0.05f), id + ": as tall as its table says");
                }
            }
        }

        [Test]
        public void EveryPartModelPassesTheChecksWithoutWarnings()
        {
            string assets = Assets();
            Assert.IsNotNull(assets);
            var problems = new List<string>();
            using (ModPackage package = ModPackage.Open(Path.GetDirectoryName(assets)))
            {
                Assert.That(package.Id, Is.EqualTo(StationPartCatalog.Package));
                Assert.That(package.Manifest.Kind & ModKind.Assets, Is.EqualTo(ModKind.Assets), "the presets' package carries the parts too");
                var errors = new List<string>();
                List<AssetDefinition> all = AssetDefinition.ReadAll(package, errors);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
                Assert.That(all.Count, Is.EqualTo(30), "the 26 placed parts, the trestle, the crossing lights, the canopy's column and the street stairs' flight");
                foreach (AssetDefinition asset in all)
                {
                    string path = $"{AssetDefinition.Folder}/{asset.Id}/{asset.Model}";
                    Assert.That(package.Exists(path), Is.True, path);
                    GltfInfo model = GltfInfo.Read(package.ReadBytes(path));
                    problems.AddRange(AssetChecks.Run(asset, model).Where(c => c.Severity != CheckSeverity.Info).Select(c => $"{asset.Id}: {c}"));
                    Assert.That(asset.Type, Is.EqualTo(BuildingType.Prop).Or.EqualTo(BuildingType.Transport), asset.Id);
                    if (asset.Type != BuildingType.Prop) Assert.That(asset.Available.HasValue, Is.True, asset.Id + ": dated, as the base packs' buildings");
                }
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void StairsAreStretchedToTheirRiseAndTurnedAndLoweredGoingDown()
        {
            var pieces = new List<PartPiece>();
            float length = Rules.Stairs.Length(6f);
            Assert.That(StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Stairs, Length = length, Width = 1.9f, Rise = 6f }, pieces), Is.EqualTo(1));
            PartPiece up = pieces[0];
            Assert.That(up.ScaleY, Is.EqualTo(6f / 4.8f).Within(1e-4));
            Assert.That(up.ScaleZ, Is.EqualTo(length / StationPartModels.Of(StationPartKind.Stairs).Length).Within(1e-4));
            Assert.That(up.ScaleX, Is.EqualTo(1f).Within(1e-4));
            Assert.IsFalse(up.Turn);
            Assert.That(up.Up, Is.EqualTo(0f));

            pieces.Clear();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Escalator, Length = 20f, Width = 1.6f, Rise = 6f, Descends = true, EdgeTurn = true }, pieces);
            Assert.IsTrue(pieces[0].Turn, "going down: turned half round (the edge does not turn a symmetric flight)");
            Assert.That(pieces[0].Up, Is.EqualTo(-6f).Within(1e-4), "and lowered by its rise");

            pieces.Clear();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Lift, Length = 7.8f, Width = 1.8f, Rise = 9f, Descends = true }, pieces);
            Assert.That(pieces[0].ScaleY, Is.EqualTo((9f + StationPartModels.LiftTop) / (4.8f + StationPartModels.LiftTop)).Within(1e-4), "the shaft to the rise and the room over the top");
            Assert.That(pieces[0].Up, Is.EqualTo(-9f).Within(1e-4));
            Assert.IsFalse(pieces[0].Turn);
        }

        [Test]
        public void WaysGoDownToALowerFloorOrFromARaisedPlatform()
        {
            Assert.IsTrue(StationPartModels.Descends(0, -4f), "to an underpass");
            Assert.IsFalse(StationPartModels.Descends(0, 6f), "to a footbridge");
            Assert.IsFalse(StationPartModels.Descends(1, 3f), "up from a raised platform to a hall over it");
            Assert.IsTrue(StationPartModels.Descends(1, float.NaN), "down from a raised platform to the street");
            Assert.IsFalse(StationPartModels.Descends(-1, float.NaN), "up from under the street");
            Assert.IsFalse(StationPartModels.Descends(0, float.NaN), "up to a footbridge over its own track");
        }

        [Test]
        public void LongPartsAreRepeatedSectionsThatFillTheirLength()
        {
            var pieces = new List<PartPiece>();
            int n = StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Canopy, Length = 47f, Width = 8f, EdgeTurn = true }, pieces);
            Assert.That(n, Is.EqualTo(10), "47 m of 10 m sections: five, each with its column (#1525)");
            Assert.That(pieces.GetRange(5, 5).All(p => p.Id == StationPartModels.CanopyColumnId), Is.True);
            pieces.RemoveRange(5, 5);
            float total = 0f;
            foreach (PartPiece p in pieces)
            {
                total += p.ScaleZ * 10f;
                Assert.IsTrue(p.Turn, "the edge on the other side: every section turned");
                Assert.That(p.ScaleX, Is.EqualTo(8f / 6f).Within(1e-4), "across the platform");
                Assert.That(p.ScaleY, Is.EqualTo(1f));
            }

            Assert.That(total, Is.EqualTo(47f).Within(1e-3), "the sections fill the canopy");
            Assert.That(pieces[0].Along - pieces[0].ScaleZ * 5f, Is.EqualTo(-23.5f).Within(1e-3), "from its start");
            Assert.That(pieces[4].Along + pieces[4].ScaleZ * 5f, Is.EqualTo(23.5f).Within(1e-3), "to its end");

            Assert.That(StationPartModels.SectionCount(2f, 5f), Is.EqualTo(1), "a short stretch is one section");
            Assert.That(StationPartModels.SectionCount(162.5f, 5f), Is.EqualTo(33));
            pieces.Clear();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.ScreenDoorsFull, Length = 120f, Width = 0.3f }, pieces);
            Assert.That(pieces.Count, Is.EqualTo(24));
            Assert.IsFalse(pieces[0].Turn, "the edge on its +X");
        }

        [Test]
        public void DecksStandOnTrestlesAndCrossingsHaveTheirLights()
        {
            var pieces = new List<PartPiece>();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Footbridge, Length = 20f, Width = 3f, DropAtStart = 6.2f, DropAtEnd = 0.2f }, pieces);
            Assert.That(pieces.Count, Is.EqualTo(5 + 1), "five sections and one trestle: the far end is on the ground");
            PartPiece trestle = pieces[5];
            Assert.That(trestle.Id, Is.EqualTo(StationPartModels.SupportId));
            Assert.That(trestle.Along, Is.EqualTo(-9.5f).Within(1e-4));
            Assert.That(trestle.Up, Is.EqualTo(-StationPartModels.DeckDepth - 6.2f).Within(1e-4), "from the ground");
            Assert.That(trestle.ScaleY, Is.EqualTo(6.2f / StationPartModels.SupportHeight).Within(1e-4), "up to the deck");

            pieces.Clear();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.FootCrossing, Length = 12f, Width = 3f }, pieces);
            Assert.That(pieces.Count, Is.EqualTo(3));
            Assert.That(pieces[0].ScaleZ, Is.EqualTo(1.2f).Within(1e-4), "the crossing stretched across the tracks");
            Assert.That(pieces[1].Id, Is.EqualTo(StationPartModels.CrossingLightId));
            Assert.That(pieces[1].Along, Is.EqualTo(-6f).Within(1e-4));
            Assert.IsTrue(pieces[1].Turn, "facing people at the start");
            Assert.That(pieces[1].Across, Is.GreaterThan(1.5f), "on their right, beside the crossing");
            Assert.That(pieces[2].Along, Is.EqualTo(6f).Within(1e-4));
            Assert.IsFalse(pieces[2].Turn);
            Assert.That(pieces[2].Across, Is.LessThan(-1.5f));
            Assert.That(pieces[1].ScaleX * pieces[1].ScaleY * pieces[1].ScaleZ, Is.EqualTo(1f), "the lights are never stretched");
        }

        [Test]
        public void ACanopysColumnsStandAMetreFromTheBackAtAnyWidth([Values(3f, 6f, 8f, 12f)] float width, [Values(false, true)] bool turned)
        {
            var pieces = new List<PartPiece>();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Canopy, Length = 30f, Width = width, EdgeTurn = turned }, pieces);
            List<PartPiece> columns = pieces.Where(p => p.Id == StationPartModels.CanopyColumnId).ToList();
            Assert.That(columns.Count, Is.EqualTo(3));
            foreach (PartPiece c in columns)
            {
                // The model's column stands 0.25 m in from its -X end; the platform's edge is on +X, or on -X when turned.
                float inModel = (-StationPartModels.CanopyColumn.Width * 0.5f + StationPartModels.ColumnInFoot) * c.ScaleX;
                float x = c.Across + (c.Turn ? -inModel : inModel);
                float fromBack = turned ? width * 0.5f - x : x + width * 0.5f;
                Assert.That(fromBack, Is.EqualTo(StationPartChecks.CanopyColumnsFromBack).Within(1e-3), "on the line the clear widths are checked with");
                Assert.That(c.Turn, Is.EqualTo(turned));
                Assert.That(Math.Abs(c.Across) + c.ScaleX * StationPartModels.CanopyColumn.Width * 0.5f, Is.LessThanOrEqualTo(width * 0.5f + 1e-3f), "within the platform");
                Assert.That(c.ScaleY, Is.EqualTo(1f));
            }

            Assert.That(columns.Select(c => c.Along), Is.EqualTo(new[] { -10f, 0f, 10f }).Within(1e-3f), "one under each section");
        }

        [Test]
        public void AnIslandsCanopyStandsOnColumnsDownItsMiddle([Values(5f, 8f, 12f)] float width, [Values(false, true)] bool turned)
        {
            var pieces = new List<PartPiece>();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Canopy, Length = 30f, Width = width, EdgeTurn = turned, Island = true }, pieces);
            Assert.That(pieces[0].Id, Is.EqualTo(StationPartModels.Of(StationPartKind.Canopy).Id), "the part's own model first");
            List<PartPiece> columns = pieces.Where(p => p.Id == StationPartModels.CanopyColumnId).ToList();
            Assert.That(columns.Count, Is.EqualTo(6), "one each way under each of three sections");
            foreach (PartPiece c in columns)
            {
                float inModel = (-StationPartModels.CanopyColumn.Width * 0.5f + StationPartModels.ColumnInFoot) * c.ScaleX;
                Assert.That(c.Across + (c.Turn ? -inModel : inModel), Is.Zero.Within(1e-3), "clear of the tracks on both sides");
                Assert.That(Math.Abs(c.Across) + c.ScaleX * StationPartModels.CanopyColumn.Width * 0.5f, Is.LessThanOrEqualTo(width * 0.5f + 1e-3f), "within the platform");
            }

            foreach (PartPiece r in pieces.Where(p => p.Id != StationPartModels.CanopyColumnId))
            {
                // The section's back, with its gutter and downpipe, is its -X side: at the middle of the island.
                float half = StationPartModels.Of(StationPartKind.Canopy).Width * 0.5f * r.ScaleX;
                Assert.That(r.Across + (r.Turn ? half : -half), Is.Zero.Within(1e-3));
                Assert.That(Math.Abs(r.Across) + half, Is.EqualTo(width * 0.5f).Within(1e-3), "out to the edge");
            }
        }

        [Test]
        public void ALongDeckStandsOnTrestlesBetweenItsEndsClearOfTheTracks()
        {
            var middle = new List<(float along, float drop)>();
            StationPartModels.MiddleSupports(20f, _ => 6f, _ => false, middle);
            Assert.That(middle, Is.Empty, "a short one needs none");
            StationPartModels.MiddleSupports(61f, _ => 6f, _ => false, middle);
            Assert.That(middle.Select(m => m.along), Is.EqualTo(new[] { -10f, 10f }).Within(1e-3f), "60 m between the end trestles: three spans of 20");
            middle.Clear();
            StationPartModels.MiddleSupports(41f, x => x > 0f ? 5f : 6f, x => Math.Abs(x) < 3f, middle);
            Assert.That(middle.Count, Is.EqualTo(1));
            Assert.That(Math.Abs(middle[0].along), Is.EqualTo(3f).Within(1e-3f), "beside the track in the middle, no further than it must");
            Assert.That(middle[0].drop, Is.EqualTo(middle[0].along > 0f ? 5f : 6f), "down to the ground where it stands");
            middle.Clear();
            StationPartModels.MiddleSupports(41f, _ => 6f, _ => true, middle);
            Assert.That(middle, Is.Empty, "none where there is no room");
            StationPartModels.MiddleSupports(41f, _ => 0.2f, _ => false, middle);
            Assert.That(middle, Is.Empty, "nor where the deck lies on the ground");
            Assert.That(StationPartModels.IsLongDeck(StationPartKind.Footbridge, 21f), Is.False);
            Assert.That(StationPartModels.IsLongDeck(StationPartKind.Footbridge, 22f), Is.True);
            Assert.That(StationPartModels.IsLongDeck(StationPartKind.Canopy, 100f), Is.False);

            var pieces = new List<PartPiece>();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Footbridge, Length = 41f, Width = 3f, DropAtStart = 6f, DropAtEnd = 6f, Middle = new[] { (3f, 5f) } }, pieces);
            List<PartPiece> trestles = pieces.Where(p => p.Id == StationPartModels.SupportId).ToList();
            Assert.That(trestles.Count, Is.EqualTo(3));
            Assert.That(trestles[2].Along, Is.EqualTo(3f));
            Assert.That(trestles[2].Up, Is.EqualTo(-StationPartModels.DeckDepth - 5f).Within(1e-4));
            Assert.That(trestles[2].ScaleY, Is.EqualTo(5f / StationPartModels.SupportHeight).Within(1e-4));
        }

        [Test]
        public void StairsFromTheStreetGoAsDeepAsTheWayDown([Values(4f, 6f, 9f, 20f)] float depth)
        {
            var pieces = new List<PartPiece>();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.StreetEntranceStairs, Length = 9f, Width = 4.17f, Rise = depth }, pieces);
            Assert.That(pieces[0].Id, Is.EqualTo("core.stations/station-part-street-entrance-stairs"), "the head at the street");
            Assert.That(pieces[0].ScaleY, Is.EqualTo(1f), "its railing and totem as they are");
            List<PartPiece> flights = pieces.Where(p => p.Id == StationPartModels.StairWellId).ToList();
            float top = 0f;
            for (int i = 0; i < flights.Count; i++)
            {
                float rise = flights[i].ScaleY * StationPartModels.StairWell.Rise;
                Assert.That(rise, Is.LessThanOrEqualTo(StationPartModels.StairWell.Rise + 0.01f), "no steeper than built");
                Assert.That(flights[i].Up + rise, Is.EqualTo(top).Within(1e-3), "from where the last one ended");
                Assert.That(flights[i].Turn, Is.EqualTo(i % 2 == 1), "each turned back under the last");
                top = flights[i].Up;
            }

            Assert.That(top, Is.EqualTo(-depth).Within(1e-3), "down to the floor");
        }

        [Test]
        public void AnEndRampRunsOutFromItsEndDownToTheGround()
        {
            var pieces = new List<PartPiece>();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.EndRamp, Length = 6.08f, Width = 7f, PlatformHeight = 0.76f, AtStart = true, EdgeTurn = true }, pieces);
            Assert.That(pieces.Count, Is.EqualTo(1));
            Assert.IsTrue(pieces[0].Turn, "at the platform's start it runs towards -Z");
            Assert.That(pieces[0].Along, Is.EqualTo(-3.04f).Within(1e-4), "out from the end");
            Assert.That(pieces[0].ScaleY, Is.EqualTo(0.76f / 0.55f).Within(1e-4), "down the platform's height");
            Assert.That(pieces[0].ScaleZ, Is.EqualTo(6.08f / 4.4f).Within(1e-4));
            Assert.That(pieces[0].ScaleX, Is.EqualTo(7f / 6f).Within(1e-4));
            pieces.Clear();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.EndRamp, Length = 6.08f, Width = 7f, PlatformHeight = 0.76f }, pieces);
            Assert.IsFalse(pieces[0].Turn, "at its far end it runs on towards +Z");
            Assert.That(pieces[0].Along, Is.EqualTo(3.04f).Within(1e-4));
            pieces.Clear();
            StationPartModels.Pieces(new PartPose { Kind = StationPartKind.Bench, Length = 2f, Width = 0.6f, EdgeTurn = true }, pieces);
            Assert.IsTrue(pieces[0].Turn, "a bench faces the track");
            Assert.That(pieces[0].ScaleX, Is.EqualTo(1f).Within(1e-4));
        }

        static float Number(string toml, string key) =>
            float.Parse(Regex.Match(toml, "^" + key + "\\s*=\\s*([0-9.]+)", RegexOptions.Multiline).Groups[1].Value, CultureInfo.InvariantCulture);

        static string Assets()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", StationPartCatalog.Package, "assets");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            return null;
        }
    }
}
