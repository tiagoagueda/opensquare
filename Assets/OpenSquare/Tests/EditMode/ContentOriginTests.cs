using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Custom content in the HUD's normal places (M13 w2 B3): which package a
    /// tile's content came from, so a tile from a package not of the game's
    /// own shows the custom mark. Road presets' packages are tested with the
    /// presets (<see cref="ContentOriginPresetTests"/>, Unity only).
    /// </summary>
    public class ContentOriginTests
    {
        [Test]
        public void OnlyContentFromAPackageNotOfTheGamesOwnIsCustom()
        {
            Assert.That(ContentOrigin.IsCustom(null), Is.False);
            Assert.That(ContentOrigin.IsCustom(string.Empty), Is.False, "the game's code");
            Assert.That(ContentOrigin.IsCustom("core.roads"), Is.False);
            Assert.That(ContentOrigin.IsCustom(PlayerContent.PackageId), Is.True, "the player's own");
            Assert.That(ContentOrigin.IsCustom("someone.trees"), Is.True);
        }

        [Test]
        public void AnAssetsPackageIsTheFirstPartOfItsFullId()
        {
            Assert.That(ContentOrigin.PackageOfAsset("someone.trees/oak"), Is.EqualTo("someone.trees"));
            Assert.That(ContentOrigin.PackageOfAsset("oak"), Is.Null);
            Assert.That(ContentOrigin.PackageOfAsset(null), Is.Null);
        }

        [Test]
        public void ATilesPackageIsFoundFromItsId()
        {
            string Presets(string id) => id == "player.avenue" ? PlayerContent.PackageId : null;
            string Types(string id) => id == "someone.bus.depot" ? "someone.depots" : null;
            Assert.That(ContentOrigin.PackageOfTile("road.preset.player.avenue", Presets, Types), Is.EqualTo(PlayerContent.PackageId));
            Assert.That(ContentOrigin.PackageOfTile("track.preset.player.avenue", Presets, Types), Is.EqualTo(PlayerContent.PackageId));
            Assert.That(ContentOrigin.PackageOfTile("track.package.player.avenue", Presets, Types), Is.EqualTo(PlayerContent.PackageId));
            Assert.That(ContentOrigin.PackageOfTile("road.preset.core.avenue", Presets, Types), Is.Null);
            Assert.That(ContentOrigin.PackageOfTile("props.asset.someone.trees/oak", Presets, Types), Is.EqualTo("someone.trees"));
            Assert.That(ContentOrigin.PackageOfTile("transport.someone.bus.depot", Presets, Types), Is.EqualTo("someone.depots"));
            Assert.That(ContentOrigin.PackageOfTile("transport.lines.panel", Presets, Types), Is.Null);
            Assert.That(ContentOrigin.PackageOfTile("road.straight", Presets, Types), Is.Null);
            Assert.That(ContentOrigin.PackageOfTile(null, Presets, Types), Is.Null);
        }

        [Test]
        public void ATransportTypeKnowsThePackageThatGaveIt()
        {
            var errors = new List<string>();
            TransportContent content = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty);
            Assert.That(content.PackageOf("bus.depot"), Is.EqualTo(TransportContent.BasePackage));

            string folder = Path.Combine(Path.GetTempPath(), "os-origin-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "transport"));
                File.WriteAllText(Path.Combine(folder, ModManifest.FileName),
                    "id = \"someone.depots\"\nname = \"Depots\"\nversion = \"1.0.0\"\ntransport = [\"transport/depots.toml\"]\n");
                File.WriteAllText(Path.Combine(folder, "transport", "depots.toml"), @"
catalog = ""facilities""

[""someone.bus.stop.double""]
name = ""Double bus stop""
kind = ""bus-stop""
asset_id = ""someone.stops/double""
cost_key = ""bus_shelter""
width = 9.0
depth = 1.65
stop_bays = 2

[""bus.depot""]
name = ""Bus depot, 60 buses""
kind = ""bus-depot""
asset_id = ""core.europe-starter/bus-depot""
cost_key = ""bus_depot""
width = 72.06
depth = 80.0
bus_bays = 60
");
                using (ModPackage package = ModPackage.Open(folder))
                {
                    Assert.That(content.AddPackage(package, errors), Is.EqualTo(2));
                }

                Assert.That(errors, Is.Empty);
                Assert.That(content.PackageOf("someone.bus.stop.double"), Is.EqualTo("someone.depots"));
                Assert.That(content.PackageOf("bus.depot"), Is.EqualTo("someone.depots"), "a package that replaces a type is its package");
                Assert.That(content.PackageOf("parking.surface"), Is.EqualTo(TransportContent.BasePackage));
                Assert.That(content.PackageOf("no.such.type"), Is.Null);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
