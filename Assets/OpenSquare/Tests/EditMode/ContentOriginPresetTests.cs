using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A road or railway preset remembers the package that registered it (M13 w2 B3), so its tile in the Roads or
    /// Tracks menu shows the custom mark when that package is not the game's own.
    /// </summary>
    public class ContentOriginPresetTests
    {
        const string Road = "[\"player.avenue\"]\nclass = \"local\"\nspeed = 50\nlanes = [\"driving backward 3\", \"driving forward 3\"]\n";

        const string Rail = "[\"someone.rail.heritage\"]\nnetwork = \"rail\"\nkind = \"heavy\"\nspeed = 60\nstrips = [\"cess 3\", \"track both main 4 1000\", \"cess 3\"]\n";

        [TearDown]
        public void TearDown()
        {
            RoadPresets.ResetToBuiltIn();
            RailPresets.ResetToBuiltIn();
        }

        [Test]
        public void APresetKnowsThePackageThatRegisteredIt()
        {
            var errors = new List<string>();
            Assert.That(RoadPresetLoader.Register("test", Road, errors, PlayerContent.PackageId), Is.EqualTo(1));
            Assert.That(RoadPresetLoader.Register("test", Rail, errors, "someone.rail"), Is.EqualTo(1));
            Assert.That(errors, Is.Empty);

            Assert.That(RoadPresets.PackageOf("player.avenue"), Is.EqualTo(PlayerContent.PackageId));
            Assert.That(RoadPresets.PackageOf("someone.rail.heritage"), Is.EqualTo("someone.rail"));
            Assert.That(RoadPresets.PackageOf(RoadPresets.Avenue), Is.Null, "the built-in ones have none");
            Assert.That(ContentOrigin.PackageOfTile("road.preset.player.avenue", RoadPresets.PackageOf, null), Is.EqualTo(PlayerContent.PackageId));
            Assert.That(ContentOrigin.IsCustom(RoadPresets.PackageOf("player.avenue")), Is.True);
        }

        [Test]
        public void ANewGameForgetsThePackagesAndOneWithoutAPackageHasNone()
        {
            var errors = new List<string>();
            RoadPresetLoader.Register("test", Road, errors, PlayerContent.PackageId);
            RoadPresetLoader.Register("test", Road, errors);
            Assert.That(RoadPresets.PackageOf("player.avenue"), Is.Null, "registered again with no package");

            RoadPresetLoader.Register("test", Road, errors, PlayerContent.PackageId);
            RoadPresets.ResetToBuiltIn();
            Assert.That(RoadPresets.PackageOf("player.avenue"), Is.Null);
            Assert.That(errors, Is.Empty);
        }

        [Test]
        public void ARoadWithAnotherPlayersIdIsRenamedOnImportNotReplaced()
        {
            RoadPresets.ResetToBuiltIn();
            string road = "[\"player.avenue\"]\nclass = \"local\"\nspeed = 50\nlanes = [\"driving backward 3\", \"driving forward 3\"]\n";
            try
            {
                var errors = new List<string>();
                Assert.That(RoadPresetLoader.Register("a", road, errors, "alice.roads"), Is.EqualTo(1));
                Assert.That(RoadPresetLoader.Register("b", road, errors, "bob.roads"), Is.EqualTo(1));
                Assert.That(errors, Is.Empty);
                Assert.That(RoadPresets.PackageOf("player.avenue"), Is.EqualTo("alice.roads"));
                Assert.That(RoadPresets.PackageOf("bob.roads.player.avenue"), Is.EqualTo("bob.roads"));
                Assert.That(RoadPresets.Get("bob.roads.player.avenue"), Is.Not.Null);

                // The same package again keeps its id (a reload), and an id nobody else has is untouched.
                Assert.That(RoadPresetLoader.Unclashed("player.avenue", "alice.roads"), Is.EqualTo("player.avenue"));
                Assert.That(RoadPresetLoader.Unclashed("player.other", "bob.roads"), Is.EqualTo("player.other"));
                Assert.That(RoadPresetLoader.Unclashed("core.local-street", "bob.roads"), Is.EqualTo("core.local-street"));
            }
            finally
            {
                RoadPresets.ResetToBuiltIn();
            }
        }
    }
}
