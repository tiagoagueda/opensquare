using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>A real place reuses the map built under its name only when it is the same place (issue #1222).</summary>
    public class MapReuseTests
    {
        const double LisbonLat = 38.72, LisbonLon = -9.14;

        static RealPlaceRequest Lisbon(float cell = 8f, bool water = true, bool landUse = true) =>
            RealPlaceRequest.FromMenu(LisbonLat, LisbonLon, 12_000f, 8_000f, cell, water, landUse);

        // What map.json records of a map built from the request.
        static RecordedPlace Built(RealPlaceRequest r, bool recordLayers = true) => new RecordedPlace
        {
            IsRealPlace = true,
            Latitude = r.Latitude,
            Longitude = r.Longitude,
            Width = (float)System.Math.Round(r.Width / r.CellSize) * r.CellSize,
            Length = (float)System.Math.Round(r.Length / r.CellSize) * r.CellSize,
            CellSize = r.CellSize,
            Layers = recordLayers ? r.Layers.ToString() : null,
        };

        static System.Func<string, RecordedPlace> Folders(Dictionary<string, RecordedPlace> folders) =>
            name => folders.TryGetValue(name, out RecordedPlace p) ? p : null;

        [Test]
        public void TheSamePlaceIsReused()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = Built(Lisbon()) };
            MapReuseCheck check = MapReuse.Check("Lisboa", Lisbon(), Folders(folders));
            Assert.That(check.Verdict, Is.EqualTo(MapReuseVerdict.Reuse));
            Assert.That(check.FreeName, Is.EqualTo("Lisboa"));
        }

        [Test]
        public void ANameWithNoMapIsBuilt()
        {
            MapReuseCheck check = MapReuse.Check("Lisboa", Lisbon(), Folders(new Dictionary<string, RecordedPlace>()));
            Assert.That(check.Verdict, Is.EqualTo(MapReuseVerdict.Build));
            Assert.That(check.FreeName, Is.EqualTo("Lisboa"));
        }

        [Test]
        public void ANewBoxUnderTheSameNameIsNotReusedAndGetsANumber()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = Built(Lisbon()) };
            // The box moved 2 km north: another place.
            RealPlaceRequest moved = Lisbon();
            moved.Latitude += 2_000.0 / 111_320.0;
            MapReuseCheck check = MapReuse.Check("Lisboa", moved, Folders(folders));
            Assert.That(check.Verdict, Is.EqualTo(MapReuseVerdict.OtherPlace));
            Assert.That(check.Difference, Is.EqualTo(PlaceDifference.Centre));
            Assert.That(check.FreeName, Is.EqualTo("Lisboa 2"));
        }

        [Test]
        public void ADifferentSizeIsAnotherPlace()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = Built(Lisbon()) };
            RealPlaceRequest wider = Lisbon();
            wider.Width += 1_000f;
            Assert.That(MapReuse.Check("Lisboa", wider, Folders(folders)).Difference, Is.EqualTo(PlaceDifference.Size));
        }

        [Test]
        public void DifferentLayersAreAnotherPlaceButUnrecordedLayersAreNotCompared()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = Built(Lisbon()) };
            Assert.That(MapReuse.Check("Lisboa", Lisbon(water: false), Folders(folders)).Difference, Is.EqualTo(PlaceDifference.Layers));

            // A map built before the layers were recorded: compared on centre, size and grid.
            folders["Lisboa"] = Built(Lisbon(), recordLayers: false);
            Assert.That(MapReuse.Check("Lisboa", Lisbon(water: false), Folders(folders)).Verdict, Is.EqualTo(MapReuseVerdict.Reuse));
            RealPlaceRequest moved = Lisbon();
            moved.Longitude += 0.05;
            Assert.That(MapReuse.Check("Lisboa", moved, Folders(folders)).Verdict, Is.EqualTo(MapReuseVerdict.OtherPlace));
        }

        [Test]
        public void RoundingIsNotANewBox()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = Built(Lisbon()) };
            RealPlaceRequest nudged = Lisbon();
            nudged.Latitude += 1.0 / 111_320.0; // a metre
            nudged.Width += 3f;                  // rounds to the same whole cells
            Assert.That(MapReuse.Check("Lisboa", nudged, Folders(folders)).Verdict, Is.EqualTo(MapReuseVerdict.Reuse));
        }

        [Test]
        public void AMapThatIsNotARealPlaceIsNeverReused()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = RecordedPlace.NotARealPlace };
            MapReuseCheck check = MapReuse.Check("Lisboa", Lisbon(), Folders(folders));
            Assert.That(check.Verdict, Is.EqualTo(MapReuseVerdict.OtherPlace));
            Assert.That(check.Difference, Is.EqualTo(PlaceDifference.NotARealPlace));
        }

        [Test]
        public void AnotherGridHasItsOwnFolderAsBefore()
        {
            // The 8 m map is under "Lisboa"; a 4 m one is looked for under "Lisboa 4 m", which is free.
            var looked = new List<string>();
            var folders = new Dictionary<string, RecordedPlace> { ["Lisboa"] = Built(Lisbon()) };
            MapReuseCheck check = MapReuse.Check("Lisboa", Lisbon(cell: 4f), n =>
            {
                looked.Add(n);
                return folders.TryGetValue(n, out RecordedPlace p) ? p : null;
            });
            Assert.That(check.Verdict, Is.EqualTo(MapReuseVerdict.Build));
            Assert.That(looked, Has.Member("Lisboa 4 m"));
            Assert.That(looked, Has.No.Member("Lisboa"));
        }

        [Test]
        public void TheNumberedNameSkipsOtherPlacesAndFindsThisOne()
        {
            RealPlaceRequest moved = Lisbon();
            moved.Longitude += 0.1;
            RealPlaceRequest elsewhere = Lisbon();
            elsewhere.Latitude -= 0.1;
            var folders = new Dictionary<string, RecordedPlace>
            {
                ["Lisboa"] = Built(Lisbon()),
                ["Lisboa 2"] = Built(elsewhere),
                ["Lisboa 3"] = Built(moved),
            };
            // "Lisboa 3" is this very place: offered, so it opens at once.
            Assert.That(MapReuse.Check("Lisboa", moved, Folders(folders)).FreeName, Is.EqualTo("Lisboa 3"));
            // A fourth place gets "Lisboa 4"; a numbered name counts on from its number.
            RealPlaceRequest fourth = Lisbon();
            fourth.Latitude += 0.2;
            Assert.That(MapReuse.Check("Lisboa", fourth, Folders(folders)).FreeName, Is.EqualTo("Lisboa 4"));
            Assert.That(MapReuse.Check("Lisboa 2", fourth, Folders(folders)).FreeName, Is.EqualTo("Lisboa 4"));
        }

        [Test]
        public void TheSuggestionIsThePlaceNameUnlessTaken()
        {
            var folders = new Dictionary<string, RecordedPlace> { ["Porto"] = Built(Lisbon()) };
            Assert.That(MapReuse.Suggest("Lisboa", Lisbon(), Folders(folders)), Is.EqualTo("Lisboa"));
            Assert.That(MapReuse.Suggest("Porto", Lisbon(), Folders(folders)), Is.EqualTo("Porto"));
            RealPlaceRequest moved = Lisbon();
            moved.Latitude += 0.3;
            Assert.That(MapReuse.Suggest("Porto", moved, Folders(folders)), Is.EqualTo("Porto 2"));
        }

        [Test]
        public void ALongNameStaysWithinTheFolderLimit()
        {
            string longName = new string('a', GridSpacing.MaxPlaceNameLength);
            var folders = new Dictionary<string, RecordedPlace> { [longName] = RecordedPlace.NotARealPlace };
            string free = MapReuse.Check(longName, Lisbon(), Folders(folders)).FreeName;
            Assert.That(free.Length, Is.LessThanOrEqualTo(GridSpacing.MaxPlaceNameLength));
            Assert.That(free, Does.EndWith(" 2"));
        }

        [Test]
        public void CentresAcrossTheDateLineAreClose()
        {
            Assert.That(MapReuse.CentreMetres(0.0, 179.9999, 0.0, -179.9999), Is.LessThan(30.0));
        }
    }
}
