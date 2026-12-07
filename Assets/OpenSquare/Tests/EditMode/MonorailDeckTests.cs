using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A landmark's monorail deck (#592, after #591): asset.toml's
    /// <c>network = "monorail"</c> read, written back and refused when wrong,
    /// and where its line carries a beam drawn over it.
    /// </summary>
    public class MonorailDeckTests
    {
        const string Head = @"id = ""skyway""
name = ""A monorail viaduct""
type = ""landmark""
model = ""model.glb""
width_m = 12.0
depth_m = 400.0
height_m = 30.0
";

        const string Deck = @"
[deck-beams]
network = ""monorail""
line = [[0.0, 12.0, -200.0], [0.0, 16.0, 0.0], [0.0, 12.0, 200.0]]
join = ""none""
";

        [Test]
        public void AMonorailDeckIsReadAndWrittenBack()
        {
            AssetDefinition a = AssetDefinition.Parse(Head + Deck);
            Assert.That(a.Decks.Count, Is.EqualTo(1));
            StructureDeck beams = a.Decks[0];
            Assert.That(beams.Network, Is.EqualTo(DeckNetwork.Monorail));
            Assert.That(beams.Line.Count, Is.EqualTo(3));
            Assert.That(beams.JoinStart || beams.JoinEnd, Is.False);

            StructureDeck again = AssetDefinition.Parse(a.ToToml()).Decks[0];
            Assert.That(again.Network, Is.EqualTo(DeckNetwork.Monorail));
            Assert.That(again.Line, Is.EqualTo(beams.Line));
        }

        [Test]
        public void AMonorailDeckHasNoPresetSpeedUtilitiesOrTrack()
        {
            const string line = "line = [[0.0, 12.0, 0.0], [0.0, 12.0, 100.0]]\n";
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Head + "[deck-a]\nnetwork = \"monorail\"\npreset = \"core.motorway\"\n" + line), "a preset");
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Head + "[deck-a]\nnetwork = \"monorail\"\nspeed_kmh = 60\n" + line), "a speed");
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Head + "[deck-a]\nnetwork = \"monorail\"\nutilities = [\"water:300\"]\n" + line), "utilities");
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Head + "[deck-a]\nnetwork = \"monorail\"\ntracks = 2\n" + line), "railway tracks");
            Assert.Throws<ModException>(() => AssetDefinition.Parse(Head + "[deck-a]\nnetwork = \"monorail\"\nlanes = [1, 1]\n" + line), "road lanes");
        }

        [Test]
        public void TheDeckCarriesABeamAlongItsLineAtItsHeight()
        {
            var line = new List<(double X, double Y, double Z)> { (0, 10, 0), (0, 20, 100), (100, 20, 100) };
            Assert.That(StructureDeck.Carries(line, 1.0, 50.0, 4.0, out double y), Is.True);
            Assert.That(y, Is.EqualTo(15.0).Within(1e-9), "halfway up the first stretch");
            Assert.That(StructureDeck.Carries(line, 50.0, 102.0, 4.0, out y), Is.True);
            Assert.That(y, Is.EqualTo(20.0).Within(1e-9));
            Assert.That(StructureDeck.Carries(line, 10.0, 50.0, 4.0, out _), Is.False, "10 m beside it is not on it");
            Assert.That(StructureDeck.Carries(line, 0.0, -10.0, 4.0, out _), Is.False, "beyond its end");
        }

        [Test]
        public void APlacedDeckIsMirroredAsTheModelIs()
        {
            StructureDeck beams = AssetDefinition.Parse(Head + "[deck-a]\nnetwork = \"monorail\"\nline = [[5.0, 12.0, 0.0], [5.0, 12.0, 100.0]]\n").Decks[0];
            List<(double X, double Y, double Z)> placed = beams.Place(1000.0, 2000.0, 0.0, 3.0);
            // glTF's +x is the game's -x: facing north, the model's x = 5 lies 5 m west.
            Assert.That(placed[0].X, Is.EqualTo(995.0).Within(1e-9));
            Assert.That(placed[0].Y, Is.EqualTo(15.0).Within(1e-9));
            Assert.That(StructureDeck.Carries(placed, 995.0, 2050.0, 2.0, out double y), Is.True);
            Assert.That(y, Is.EqualTo(15.0).Within(1e-9));
        }
    }
}
