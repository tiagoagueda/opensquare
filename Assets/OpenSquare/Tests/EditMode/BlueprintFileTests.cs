using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Saved blueprints (issue #688), turned and mirrored as copies are (#706): the file,
    /// read back strictly, the catalogue of the packages' blueprints, and saving one into
    /// the player's own package. Pure: runs in .NET too.
    /// </summary>
    public class BlueprintFileTests
    {
        /// <summary>A corner: a lamp and a bench, a street, a power line, a substation and a school, around (100, 50).</summary>
        static PlacedGroup Corner()
        {
            var props = new List<(string, float, float, float, float)>
            {
                ("core.europe-city/lamp", 95f, 50f, 0f, 1f),
                ("core.nature/tree-plane", 105f, 50f, 90f, 1.15f),
            };
            var roads = new List<(float[], int, object)>
            {
                (new[] { 80f, 0f, 40f, 90f, 0f, 40f, 110f, 0f, 40f, 120f, 0.5f, 40f }, 2, "SECTION"),
            };
            var wires = new List<(string, float, float, float, float, float, float)> { ("power-lv", 80f, 9f, 60f, 120f, 9f, 60f) };
            var services = new List<(string, float, float, float)> { ("core.europe-services/primary-school", 100f, 30f, 180f) };
            var facilities = new List<(string, float, float, float, float)> { ("substation-small", 115f, 0f, 50f, 45f) };
            return PlacedGroup.Of(props, roads, wires, services, facilities);
        }

        static Blueprint Saved(PlacedGroup g) =>
            Blueprint.Of(g, "Corner café", s => ("core.roads.local-street", "[road]\nid = \"x\"\n" + s), v => v == 2 ? "ConstantSlopeElevated" : "FollowTerrain");

        static Blueprint ReadBack(string text)
        {
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(text, problems);
            Assert.That(problems, Is.Empty);
            Assert.That(b, Is.Not.Null);
            return b;
        }

        [Test]
        public void ACopyComesBackFromItsFileWithEveryPiece()
        {
            Blueprint b = Saved(Corner());
            b.Author = "Ana";
            b.Created = "2026-12-20";
            Blueprint read = ReadBack(b.ToJson());

            Assert.That(read.Name, Is.EqualTo("Corner café"));
            Assert.That(read.Author, Is.EqualTo("Ana"));
            Assert.That(read.Props.Count, Is.EqualTo(2));
            Assert.That(read.Props[1].AssetId, Is.EqualTo("core.nature/tree-plane"));
            Assert.That(read.Props[1].Size, Is.EqualTo(1.15f).Within(1e-3f));
            Assert.That(read.Props[1].Yaw, Is.EqualTo(90f));
            Assert.That(read.Roads.Count, Is.EqualTo(1));
            Assert.That(read.Roads[0].Vertical, Is.EqualTo("ConstantSlopeElevated"));
            Assert.That(read.Roads[0].Preset, Is.EqualTo("core.roads.local-street"));
            Assert.That(read.Roads[0].Section, Does.EndWith("SECTION"), "the cross-section text, quotes and newlines and all");
            Assert.That(read.Roads[0].Points[10], Is.EqualTo(0.5f), "heights above the ground are kept");
            Assert.That(read.Lines[0].Type, Is.EqualTo("power-lv"));
            Assert.That(read.Lines[0].Ay, Is.EqualTo(9f));
            Assert.That(read.Facilities[0].Type, Is.EqualTo("substation-small"));
            Assert.That(read.Facilities[0].Yaw, Is.EqualTo(45f));
            Assert.That(read.Services[0].Id, Is.EqualTo("core.europe-services/primary-school"));
            Assert.That(read.Width, Is.EqualTo(40f).Within(1e-3f));
            Assert.That(read.Depth, Is.EqualTo(30f).Within(1e-3f));
            Assert.That(read.Packages.Keys, Has.Member("core.nature"));
            Assert.That(read.Packages.Keys, Has.Member("core.europe-services"));
            Assert.That(read.ToJson(), Is.EqualTo(b.ToJson()), "written the same way again");
        }

        [Test]
        public void ABlueprintPutDownTurnsAndMirrorsAsACopyDoes()
        {
            Blueprint b = ReadBack(Saved(Corner()).ToJson());
            var problems = new List<string>();
            PlacedGroup g = b.ToGroup((preset, text) => text, v => v == "ConstantSlopeElevated" ? 2 : 0, problems);
            Assert.That(problems, Is.Empty);
            Assert.That(g.Count, Is.EqualTo(2));
            Assert.That(g.PieceCount, Is.EqualTo(4));
            Assert.That(g.Roads[0].Vertical, Is.EqualTo(2));
            Assert.That((string)g.Roads[0].Section, Does.EndWith("SECTION"));

            // The substation 15 m east and 5 m north of the middle.
            Assert.That(g.Facilities[0].Dx, Is.EqualTo(15f).Within(1e-3f));
            Assert.That(g.Facilities[0].Dz, Is.EqualTo(5f).Within(1e-3f));
            g.Turn(90f);
            Assert.That(g.Facilities[0].Dx, Is.EqualTo(5f).Within(1e-3f));
            Assert.That(g.Facilities[0].Dz, Is.EqualTo(-15f).Within(1e-3f));
            Assert.That(g.Facilities[0].Yaw, Is.EqualTo(135f).Within(1e-3f));
            g.Mirror();
            Assert.That(g.Facilities[0].Dx, Is.EqualTo(-5f).Within(1e-3f));
            Assert.That(g.Facilities[0].Yaw, Is.EqualTo(225f).Within(1e-3f));
            Assert.That(g.Facilities[0].Dy, Is.EqualTo(0f));

            // Saved again as it is held now: turned and mirrored.
            Blueprint again = Blueprint.Of(g, "Turned", s => ("p", (string)s), v => v.ToString());
            Assert.That(again.Facilities[0].X, Is.EqualTo(-5f).Within(1e-3f));
            Assert.That(again.Width, Is.EqualTo(30f).Within(1e-2f), "east to west is now what was north to south");
        }

        [Test]
        public void ARoadThisGameCannotBuildIsLeftOutAndSaid()
        {
            Blueprint b = ReadBack(Saved(Corner()).ToJson());
            var problems = new List<string>();
            PlacedGroup g = b.ToGroup((preset, text) => null, v => 0, problems);
            Assert.That(g.Roads.Count, Is.EqualTo(0));
            Assert.That(g.Count, Is.EqualTo(2), "the rest comes");
            Assert.That(problems.Count, Is.EqualTo(1));
        }

        [Test]
        public void AFileThatIsNotABlueprintIsRefusedWithAReason()
        {
            foreach (string text in new[] { "", "not json", "[1, 2]", "{\"name\": \"no format\"}", "{\"format\": 99, \"props\": []}", "{\"format\": 1}" })
            {
                var problems = new List<string>();
                Assert.That(Blueprint.Parse(text, problems), Is.Null, text);
                Assert.That(problems, Is.Not.Empty, text);
            }

            var newer = new List<string>();
            Blueprint.Parse("{\"format\": 4, \"props\": [{\"asset\": \"a/b\", \"x\": 0, \"z\": 0}]}", newer);
            Assert.That(newer[0], Does.Contain("newer"));
        }

        [Test]
        public void PiecesThatCannotBeReadAreLeftOutAndTheRestKept()
        {
            string text = "{\"format\": 1, \"name\": \"x\", \"unknown\": {\"later\": true}, \"props\": [" +
                          "{\"asset\": \"a/ok\", \"x\": 1, \"z\": 2, \"yaw\": -90}," +
                          "{\"asset\": \"a/far\", \"x\": 1e9, \"z\": 0}," +
                          "{\"x\": 0, \"z\": 0}," +
                          "{\"asset\": \"a/big\", \"x\": 0, \"z\": 0, \"size\": 500}," +
                          "\"text\"]," +
                          "\"roads\": [{\"points\": [1, 2, 3]}, {\"points\": [0,0,0, 1,0,0, 2,0,0, 3,0,0]}]," +
                          "\"lines\": [{\"type\": \"t\", \"a\": [0, 0, 0], \"b\": [0, 5000, 0]}]," +
                          "\"picture\": \"../../secret.png\"}";
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(text, problems);
            Assert.That(b, Is.Not.Null);
            Assert.That(b.Props.Count, Is.EqualTo(1));
            Assert.That(b.Props[0].Yaw, Is.EqualTo(270f), "headings wrap to 0–360");
            Assert.That(b.Roads.Count, Is.EqualTo(0), "short points, and no preset or cross-section");
            Assert.That(b.Lines.Count, Is.EqualTo(0), "a line 5 km up");
            Assert.That(b.Picture, Is.Empty, "a picture outside its folder is not read");
            Assert.That(problems.Count, Is.EqualTo(8));
        }

        [Test]
        public void ManyMorePiecesThanACopyHoldsAreCutToItsLimits()
        {
            var sb = new StringBuilder("{\"format\": 1, \"props\": [");
            for (int i = 0; i < Blueprint.MaxProps + 10; i++) sb.Append(i == 0 ? "" : ",").Append("{\"asset\": \"a/b\", \"x\": 0, \"z\": 0}");
            sb.Append("], \"services\": [");
            for (int i = 0; i < Blueprint.MaxPieces + 10; i++) sb.Append(i == 0 ? "" : ",").Append("{\"asset\": \"a/s\", \"x\": 0, \"z\": 0}");
            sb.Append("]}");
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(sb.ToString(), problems);
            Assert.That(b.Props.Count, Is.EqualTo(Blueprint.MaxProps));
            Assert.That(b.Services.Count, Is.EqualTo(Blueprint.MaxPieces));
            Assert.That(problems.Count, Is.EqualTo(2));

            var huge = new List<string>();
            Assert.That(Blueprint.Parse("{\"format\": 1, \"name\": \"" + new string('x', Blueprint.MaxChars) + "\"}", huge), Is.Null);
        }

        [Test]
        public void TheCatalogueReadsEachPackagesFilesAndFolders()
        {
            string corner = Saved(Corner()).ToJson().Replace("\"name\": \"Corner café\"", "\"name\": \"Corner\", \"picture\": \"corner.png\"");
            var files = new Dictionary<string, byte[]>
            {
                ["blueprints/corner.json"] = Encoding.UTF8.GetBytes(corner),
                ["blueprints/corner.png"] = new byte[] { 0x89, 0x50, 0x4e, 0x47 },
                ["blueprints/broken.json"] = Encoding.UTF8.GetBytes("{not json"),
                ["blueprints/old/kept-apart.json"] = Encoding.UTF8.GetBytes(corner),
                ["extra/square.json"] = Encoding.UTF8.GetBytes(corner.Replace("\"Corner\"", "\"Square\"")),
            };
            ModPackage package = ModPackage.FromMemoryBinary(
                "id = \"ana.blocks\"\nname = \"Blocks\"\nversion = \"1.0.0\"\ngame = \"*\"\nblueprints = [\"blueprints\", \"extra/square.json\", \"extra/missing.json\"]\n", files);
            var errors = new List<string>();
            BlueprintCatalog catalog = BlueprintCatalog.Load(new[] { package }, errors);

            Assert.That(catalog.Entries.Count, Is.EqualTo(2), "the folder's own files and the file named; not a sub-folder's");
            BlueprintEntry entry = catalog.Find("ana.blocks/blueprints/corner");
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Picture, Is.EqualTo(files["blueprints/corner.png"]));
            Assert.That(entry.Blueprint.Name, Is.EqualTo("Corner"));
            Assert.That(entry.Own, Is.False);
            Assert.That(catalog.Find("ana.blocks/extra/square").Blueprint.Name, Is.EqualTo("Square"));
            Assert.That(errors.Count, Is.EqualTo(2), string.Join("\n", errors));
            Assert.That(errors.Exists(e => e.Contains("broken.json")), Is.True);
            Assert.That(errors.Exists(e => e.Contains("missing.json")), Is.True);
        }

        [Test]
        public void ACopyKnowsWhereItWasTakenFromAndTheCatalogueCountsItsChanges()
        {
            PlacedGroup group = PlacedGroup.Of(new List<(string, float, float, float)> { ("ana.blocks/bench", 100f, 40f, 0f), ("ana.blocks/bench", 110f, 60f, 0f) });
            Assert.That(group.OriginX, Is.EqualTo(105f).Within(1e-4f));
            Assert.That(group.OriginZ, Is.EqualTo(50f).Within(1e-4f));

            BlueprintCatalog before = BlueprintCatalog.Current;
            try
            {
                int start = BlueprintCatalog.Generation;
                BlueprintCatalog.Current = new BlueprintCatalog();
                Assert.That(BlueprintCatalog.Generation, Is.EqualTo(start + 1));
                int changed = 0;
                void Count() => changed++;
                BlueprintCatalog.Changed += Count;
                try
                {
                    var b = new Blueprint { Name = "Bench" };
                    b.Props.Add(new Blueprint.Prop { AssetId = "ana.blocks/bench", Size = 1f });
                    BlueprintCatalog.Current.Add(BlueprintCatalog.Entry("ana.blocks", "blueprints/bench.json", b, null));
                    Assert.That(BlueprintCatalog.Current.Remove("ana.blocks/blueprints/bench"), Is.True);
                    Assert.That(BlueprintCatalog.Current.Remove("ana.blocks/blueprints/bench"), Is.False);
                }
                finally
                {
                    BlueprintCatalog.Changed -= Count;
                }

                Assert.That(changed, Is.EqualTo(2));
                Assert.That(BlueprintCatalog.Generation, Is.EqualTo(start + 3));
            }
            finally
            {
                BlueprintCatalog.Current = before;
            }
        }

        [Test]
        public void ThePlayersOwnComeFirst()
        {
            var catalog = new BlueprintCatalog();
            Blueprint b = Saved(Corner());
            catalog.Put(BlueprintCatalog.Entry("ana.blocks", "blueprints/a.json", b, null));
            catalog.Put(BlueprintCatalog.Entry("player.ana.my-content", "blueprints/z.json", b, null));
            Assert.That(catalog.Entries[0].Own, Is.True);
            catalog.Put(BlueprintCatalog.Entry("ana.blocks", "blueprints/a.json", b, null));
            Assert.That(catalog.Entries.Count, Is.EqualTo(2), "the same key is replaced");
            Assert.That(catalog.Remove("ana.blocks/blueprints/a"), Is.True);
            Assert.That(catalog.Entries.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheManifestLineGoesBeforeItsFirstTable()
        {
            string manifest = "id = \"ana.x\"\nname = \"X\"\n\n[dependencies]\n\"core.roads\" = \"*\"\n";
            string with = PlayerContent.WithBlueprintsLine(manifest);
            Assert.That(with, Is.EqualTo("id = \"ana.x\"\nname = \"X\"\n\n" + PlayerContent.BlueprintsLine + "\n[dependencies]\n\"core.roads\" = \"*\"\n"));
            Assert.That(ModManifest.Parse("game = \"*\"\nversion = \"1.0.0\"\n" + with).Blueprints, Has.Member("blueprints"));
            Assert.That(PlayerContent.WithBlueprintsLine("id = \"x\""), Is.EqualTo("id = \"x\"\n" + PlayerContent.BlueprintsLine + "\n"));
        }

        [Test]
        public void SavingIntoThePlayersPackageWritesTheFileItsPictureAndTheManifestLine()
        {
            string mods = Path.Combine(Path.GetTempPath(), "os-blueprints-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(mods);
            try
            {
                var content = new PlayerContent(mods, null, "Ana");
                var problems = new List<string>();
                SavedBlueprint first = content.SaveBlueprint(Saved(Corner()), new byte[] { 1, 2, 3 }, problems);
                Assert.That(first, Is.Not.Null, string.Join("; ", problems));
                Assert.That(first.Created, Is.True);
                Assert.That(first.Path, Is.EqualTo("blueprints/corner-cafe.json"));
                Assert.That(first.GitProblem, Is.Not.Null, "no git client here: saved, not committed");
                string folder = Path.Combine(content.Folder, "blueprints");
                Assert.That(File.ReadAllBytes(Path.Combine(folder, "corner-cafe.png")), Is.EqualTo(new byte[] { 1, 2, 3 }));

                SavedBlueprint second = content.SaveBlueprint(Saved(Corner()), null, problems);
                Assert.That(second.Path, Is.EqualTo("blueprints/corner-cafe-2.json"), "another of the same name gets a number");

                // The package, as the game opens it, lists both.
                List<ModPackage> packages = ModPackage.OpenFolder(mods);
                Assert.That(packages.Count, Is.EqualTo(1));
                var errors = new List<string>();
                BlueprintCatalog catalog = BlueprintCatalog.Load(packages, errors);
                Assert.That(errors, Is.Empty);
                Assert.That(catalog.Entries.Count, Is.EqualTo(2));
                Assert.That(catalog.Entries[0].Own, Is.True);
                Assert.That(catalog.Find(content.Id + "/blueprints/corner-cafe").Picture, Is.EqualTo(new byte[] { 1, 2, 3 }));
                foreach (ModPackage p in packages) p.Dispose();

                Assert.That(content.DeleteBlueprint(first.Path, problems), Is.True);
                Assert.That(File.Exists(Path.Combine(folder, "corner-cafe.json")), Is.False);
                Assert.That(File.Exists(Path.Combine(folder, "corner-cafe.png")), Is.False, "its picture goes with it");
                var refused = new List<string>();
                Assert.That(content.DeleteBlueprint("../manifest.toml", refused), Is.False);
                Assert.That(refused, Is.Not.Empty);
            }
            finally
            {
                try
                {
                    Directory.Delete(mods, true);
                }
                catch (IOException)
                {
                    // Left in the temporary folder.
                }
            }
        }
    }
}
