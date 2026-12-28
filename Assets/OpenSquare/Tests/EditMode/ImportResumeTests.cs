using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// Finishing an interrupted city import (issue #1089): the plan from the
    /// recorded stage and what the loaded city holds, and a whole import that
    /// is interrupted at each stage, saved, loaded and finished, ending as an
    /// uninterrupted one does. A small model city stands in for the world.
    /// </summary>
    public class ImportResumeTests
    {
        static List<OsmBuilding> Buildings(int count) =>
            Enumerable.Range(1, count).Select(i => new OsmBuilding { Id = 1000 + i }).ToList();

        /// <summary>The city as the import leaves it: what is built, by the import's own stages.</summary>
        sealed class City
        {
            public int StreetsBuilt;
            public readonly List<ulong> Buildings = new List<ulong>();
            public int Households;
            public int Lines;
            public int Refused;

            public ImportResume.Standing Standing() =>
                new ImportResume.Standing { BuildingKeys = new HashSet<ulong>(Buildings), Households = Households, Lines = Lines };

            public override string ToString() => $"streets {StreetsBuilt}, buildings {Buildings.Count}, households {Households}, lines {Lines}";
        }

        const int Streets = 40;

        /// <summary>Runs the import's stages as <c>CityImport</c> does, stopping when <paramref name="stopAt"/> work units are done.</summary>
        static byte RunImport(City city, ImportResume.Plan plan, int stopAt, ref int done)
        {
            if (plan.Streets)
            {
                for (int i = 0; i < Streets; i++)
                {
                    if (done == stopAt) return 1;
                    done++;
                    if (i < city.StreetsBuilt) city.Refused++; // a road already there
                    else city.StreetsBuilt++;
                }
            }

            if (plan.Buildings)
            {
                foreach (OsmBuilding b in plan.BuildingsToStand)
                {
                    if (done == stopAt) return 2;
                    done++;
                    city.Buildings.Add(OsmBuildings.PlotKeyOf(b.Id));
                }
            }

            if (plan.Population)
            {
                if (done == stopAt) return 3;
                done++;
                city.Households += 25;
            }

            if (plan.Lines)
            {
                for (int i = 0; i < 6; i++)
                {
                    if (done == stopAt) return 4;
                    done++;
                    city.Lines++;
                }
            }

            return 0;
        }

        static ImportResume.Plan Everything(List<OsmBuilding> buildings) =>
            ImportResume.PlanFor(1, buildings, new ImportResume.Standing());

        [Test]
        public void TheLandmarksAreLookedAtOnlyAsFarAsTheyWereNot()
        {
            const LandmarkLooks before = LandmarkLooks.BeforeStreets, all = LandmarkLooks.BeforeStreets | LandmarkLooks.AfterStreets, none = LandmarkLooks.None;
            // A new game's import looks before its first street, and after them when any was built.
            Assert.That(ImportResume.LooksBeforeStreets(0, none), Is.True);
            Assert.That(ImportResume.LooksAfterStreets(0, before, 12), Is.True);
            Assert.That(ImportResume.LooksAfterStreets(0, before, 0), Is.False, "nothing was dug");

            // Saved before the first look was applied (while the files were read, or with it still queued in a paused game):
            // no street is in yet, so it is looked at now.
            Assert.That(ImportResume.LooksBeforeStreets(1, none), Is.True);
            Assert.That(ImportResume.LooksBeforeStreets(1, before), Is.False, "some streets join the decks already");
            Assert.That(ImportResume.LooksBeforeStreets(2, none), Is.False, "they are all in");

            // The streets were in, and the look after them was or was not applied.
            Assert.That(ImportResume.LooksAfterStreets(1, before, 0), Is.True, "all were built before the save");
            Assert.That(ImportResume.LooksAfterStreets(2, before, 0), Is.True, "it was still queued");
            for (byte stage = 2; stage <= ImportResume.LastStage; stage++)
            {
                Assert.That(ImportResume.LooksAfterStreets(stage, all, 0), Is.False, "what is below ground since is the player's");
            }

            Assert.That(ImportResume.LooksAfterStreets(1, all, 3), Is.True, "more were built");
        }

        [Test]
        public void WhatTheLinesOpenedBeforeTheSaveDugIsLookedAt()
        {
            const LandmarkLooks streets = LandmarkLooks.BeforeStreets | LandmarkLooks.AfterStreets, lines = streets | LandmarkLooks.LinesOpened;
            // Some lines are open, so the import opens none when it is finished and no look comes after them: this one is theirs.
            var standing = new ImportResume.Standing { Households = 3, Lines = 2 };
            Assert.That(ImportResume.PlanFor(4, Buildings(2), standing).Any, Is.False);
            Assert.That(ImportResume.LooksAfterStreets(4, lines, 0), Is.True);
            Assert.That(ImportResume.LooksBeforeStreets(4, lines), Is.False);
            Assert.That(ImportResume.ClashesAreThePlayers(lines), Is.False, "the save lists those that clashed as it was made");

            // With none open yet, they are opened and looked at then; what clashes now is over the player's own.
            Assert.That(ImportResume.LooksAfterStreets(4, streets, 0), Is.False);
            Assert.That(ImportResume.ClashesAreThePlayers(streets), Is.True);
            Assert.That(ImportResume.ClashesAreThePlayers(LandmarkLooks.BeforeStreets), Is.False, "the import had not looked");
        }

        [Test]
        public void OnlyStagesOneToFourCanBeFinished()
        {
            Assert.That(ImportResume.Resumable(0), Is.False);
            for (byte stage = 1; stage <= 4; stage++) Assert.That(ImportResume.Resumable(stage), Is.True);
            Assert.That(ImportResume.Resumable(5), Is.False);
            Assert.That(ImportResume.PlanFor(0, Buildings(3), null).Any, Is.False);
            Assert.That(ImportResume.PlanFor(9, Buildings(3), null).Any, Is.False);
        }

        [Test]
        public void ABuildingThatStandsIsNotStoodAgain()
        {
            List<OsmBuilding> all = Buildings(5);
            var standing = new ImportResume.Standing { BuildingKeys = new HashSet<ulong> { OsmBuildings.PlotKeyOf(1001), OsmBuildings.PlotKeyOf(1003) } };
            ImportResume.Plan plan = ImportResume.PlanFor(2, all, standing);

            Assert.That(plan.Streets, Is.False, "the streets were done");
            Assert.That(plan.BuildingsToStand.Select(b => b.Id), Is.EqualTo(new long[] { 1002, 1004, 1005 }));
            Assert.That(plan.BuildingsAlreadyStanding, Is.EqualTo(2));
            Assert.That(plan.Population, Is.True);
        }

        [Test]
        public void ARelationAndAWayWithTheSameNumberAreDifferentBuildings()
        {
            var all = new List<OsmBuilding> { new OsmBuilding { Id = 77 }, new OsmBuilding { Id = -77 } };
            var standing = new ImportResume.Standing { BuildingKeys = new HashSet<ulong> { OsmBuildings.PlotKeyOf(77) } };
            Assert.That(ImportResume.PlanFor(2, all, standing).BuildingsToStand.Select(b => b.Id), Is.EqualTo(new long[] { -77 }));
        }

        [Test]
        public void PeopleAndLinesAreNeverAddedToACityThatHasThem()
        {
            List<OsmBuilding> all = Buildings(2);
            var lived = new ImportResume.Standing { Households = 3 };
            Assert.That(ImportResume.PlanFor(3, all, lived).Population, Is.False, "settling twice would double the people");

            var lines = new ImportResume.Standing { Lines = 2 };
            Assert.That(ImportResume.PlanFor(4, all, lines).Lines, Is.False, "a real line has no identity to match, so none is opened twice");
            Assert.That(ImportResume.PlanFor(4, all, new ImportResume.Standing()).Lines, Is.True);

            // A later stage never goes back to an earlier one's work.
            ImportResume.Plan late = ImportResume.PlanFor(4, all, new ImportResume.Standing());
            Assert.That(late.Streets || late.Buildings || late.Population, Is.False);
        }

        [Test]
        public void ThePlanFromAFullStageOneIsTheWholeImport()
        {
            ImportResume.Plan plan = Everything(Buildings(4));
            Assert.That(plan.Streets && plan.Buildings && plan.Population && plan.Lines, Is.True);
            Assert.That(plan.BuildingsToStand.Count, Is.EqualTo(4));
        }

        [Test]
        public void AnImportInterruptedAnywhereAndFinishedEndsAsAWholeOneDoes()
        {
            List<OsmBuilding> buildings = Buildings(12);
            var whole = new City();
            int none = 0;
            Assert.That(RunImport(whole, Everything(buildings), -1, ref none), Is.EqualTo(0));
            int total = none;

            // Every point the import could be saved at (the stage's units are the model's).
            for (int stopAt = 0; stopAt < total; stopAt++)
            {
                var city = new City();
                int done = 0;
                byte stage = RunImport(city, Everything(buildings), stopAt, ref done);
                Assert.That(stage, Is.GreaterThan(0), $"stop at {stopAt}");

                // Saved: the header records the stage; loaded: the stage comes back.
                byte loaded = RoundTripStage(stage);
                Assert.That(loaded, Is.EqualTo(stage));
                Assert.That(ImportResume.Resumable(loaded), Is.True);

                ImportResume.Plan plan = ImportResume.PlanFor(loaded, buildings, city.Standing());
                int more = 0;
                Assert.That(RunImport(city, plan, -1, ref more), Is.EqualTo(0));

                Assert.That(city.StreetsBuilt, Is.EqualTo(whole.StreetsBuilt), $"stop at {stopAt}: {city}");
                Assert.That(city.Buildings.OrderBy(k => k), Is.EqualTo(whole.Buildings.OrderBy(k => k)), $"stop at {stopAt}");
                Assert.That(city.Buildings.Distinct().Count(), Is.EqualTo(city.Buildings.Count), $"no building twice, stop at {stopAt}");
                Assert.That(city.Households, Is.EqualTo(whole.Households), $"stop at {stopAt}");
                // Lines stopped half way stay as they were: never doubled.
                Assert.That(city.Lines, Is.LessThanOrEqualTo(whole.Lines), $"stop at {stopAt}");
            }
        }

        [Test]
        public void ALoadedStageBeyondTheLastIsTakenForNone()
        {
            Assert.That(RoundTripStage(200), Is.EqualTo(0), "the header reads a stage it does not know as none");
        }

        static byte RoundTripStage(byte stage)
        {
            var file = new SaveFile { Header = new SaveHeader { Title = "Half", ImportStage = stage } };
            using var stream = new MemoryStream();
            file.Write(stream);
            stream.Position = 0;
            return SaveFile.Read(stream).Header.ImportStage;
        }
    }
}
