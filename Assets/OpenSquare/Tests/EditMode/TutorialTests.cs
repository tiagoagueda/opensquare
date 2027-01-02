using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Tutorials;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tutorials (docs/TUTORIALS.md): the TOML format in packages, a run
    /// through its steps, what a step lights up, the player's progress, and
    /// the game's own first tutorial. Unity-free.
    /// </summary>
    public class TutorialTests
    {
        const string Manifest = "id = \"tiago.lessons\"\nversion = \"1.0.0\"\ntutorials = [\"tutorials/basics.toml\"]\n";

        const string Basics =
            "name = \"Basics\"\ndescription = \"The first steps.\"\norder = 5\n\n" +
            "[hello]\ntitle = \"Hello\"\ntext = \"Read this.\"\n\n" +
            "[tool]\ntext = \"Pick the road.\"\nhighlight = \"road.straight\"\ntool = \"road.straight\"\n\n" +
            "[roads]\ntext = \"Lay two roads.\"\nhighlight = [\"road.straight\", \"road.curved\"]\ncondition = \"roads_built >= 2\"\n\n" +
            "[town]\ntext = \"Grow.\"\ncondition = \"population >= 50 and powered_buildings > 0\"\n";

        static Func<string, double?> Stats(params (string name, double value)[] values)
        {
            var d = values.ToDictionary(v => v.name, v => v.value);
            return name => d.TryGetValue(name, out double v) ? v : (double?)null;
        }

        static TutorialCatalog Catalog(string file = Basics, List<string> errors = null, string manifest = Manifest)
        {
            using ModPackage package = ModPackage.FromMemory(manifest, new Dictionary<string, string> { ["tutorials/basics.toml"] = file });
            return TutorialCatalog.Build(new[] { package }, errors ?? new List<string>());
        }

        [Test]
        public void ATutorialFileReadsItsStepsInOrder()
        {
            var errors = new List<string>();
            TutorialCatalog catalog = Catalog(errors: errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Tutorial t = catalog.Find("tiago.lessons/basics");
            Assert.That(t, Is.Not.Null);
            Assert.That(t.Name, Is.EqualTo("Basics"));
            Assert.That(t.Description, Is.EqualTo("The first steps."));
            Assert.That(t.Order, Is.EqualTo(5));
            Assert.That(t.Icon, Is.EqualTo(Tutorial.DefaultIcon));
            Assert.That(t.Steps.Select(s => s.Id), Is.EqualTo(new[] { "hello", "tool", "roads", "town" }));

            Assert.That(t.Steps[0].Manual, Is.True);
            Assert.That(t.Steps[0].Title, Is.EqualTo("Hello"));
            Assert.That(t.Steps[1].Tool, Is.EqualTo("road.straight"));
            Assert.That(t.Steps[1].Highlight, Is.EqualTo(new[] { "road.straight" }));
            Assert.That(t.Steps[2].Highlight, Is.EqualTo(new[] { "road.straight", "road.curved" }));
            Assert.That(t.Steps[3].Condition.Stats, Is.EquivalentTo(new[] { "population", "powered_buildings" }));
            Assert.That(Tutorial.IdOf("tutorials/sub/first-town.toml"), Is.EqualTo("first-town"));
        }

        [Test]
        public void BrokenTutorialsAreReportedAndLeftOut()
        {
            void Broken(string file, string expected)
            {
                var errors = new List<string>();
                TutorialCatalog catalog = Catalog(file, errors);
                Assert.That(catalog.Count, Is.Zero, file);
                Assert.That(errors, Has.Count.EqualTo(1), file);
                Assert.That(errors[0], Does.Contain(expected), file);
            }

            Broken("description = \"x\"\n[a]\ntext = \"t\"\n", "needs a \"name\"");
            Broken("name = \"x\"\n", "has no steps");
            Broken("name = \"x\"\n[a]\ntitle = \"t\"\n", "needs a \"text\"");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\ncondition = \"population is big\"\n", "condition");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\nhighlight = 3\n", "highlight");
            Broken("name = \"x\"\n[\"Bad Step\"]\ntext = \"t\"\n", "step id");
            Broken("name = \"x\"\norder = \"first\"\n[a]\ntext = \"t\"\n", "order");

            var missing = new List<string>();
            using (ModPackage package = ModPackage.FromMemory(Manifest, new Dictionary<string, string>()))
            {
                Assert.That(TutorialCatalog.Build(new[] { package }, missing).Count, Is.Zero);
            }

            Assert.That(missing.Single(), Does.Contain("not in the package"));
        }

        [Test]
        public void TheCatalogPutsLowerOrdersFirst()
        {
            const string manifest = "id = \"tiago.lessons\"\nversion = \"1.0.0\"\ntutorials = [\"tutorials/late.toml\", \"tutorials/early.toml\", \"tutorials/plain.toml\"]\n";
            using ModPackage package = ModPackage.FromMemory(manifest, new Dictionary<string, string>
            {
                ["tutorials/late.toml"] = "name = \"Late\"\norder = 50\n[a]\ntext = \"t\"\n",
                ["tutorials/early.toml"] = "name = \"Early\"\norder = 1\n[a]\ntext = \"t\"\n",
                ["tutorials/plain.toml"] = "name = \"Plain\"\n[a]\ntext = \"t\"\n",
            });
            var errors = new List<string>();
            TutorialCatalog catalog = TutorialCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty);
            Assert.That(catalog.All.Select(t => t.Id), Is.EqualTo(new[] { "early", "late", "plain" }));
        }

        [Test]
        public void ARunMovesOnWhenEachStepIsDone()
        {
            Tutorial t = Catalog().All[0];
            var run = new TutorialRun(t);
            int changes = 0;
            run.Changed += _ => changes++;
            Func<string, double?> city = Stats(("population", 10), ("powered_buildings", 0));

            // A step the player reads waits for Next.
            Assert.That(run.Check(city), Is.Zero);
            Assert.That(run.Current.Id, Is.EqualTo("hello"));
            run.Next();
            Assert.That(run.Current.Id, Is.EqualTo("tool"));

            // A tool step waits for that tool.
            run.ToolTurnedOn("road.curved");
            Assert.That(run.Check(city), Is.Zero);
            run.ToolTurnedOn("road.straight");
            Assert.That(run.Check(city), Is.EqualTo(1));
            Assert.That(run.Current.Id, Is.EqualTo("roads"));

            // Counted statistics read zero, not "unmeasured", before anything is done.
            Assert.That(run.Read("roads_built", city), Is.EqualTo(0));
            run.Count(TutorialStats.RoadsBuilt);
            Assert.That(run.Check(city), Is.Zero);
            run.Count(TutorialStats.RoadsBuilt);
            Assert.That(run.Check(city), Is.EqualTo(1));

            // The city's statistics.
            Assert.That(run.Check(Stats(("population", 60), ("powered_buildings", 0))), Is.Zero);
            Assert.That(run.Check(Stats(("population", 60), ("powered_buildings", 3))), Is.EqualTo(1));
            Assert.That(run.Finished, Is.True);
            Assert.That(run.Running, Is.False);
            Assert.That(run.Current, Is.Null);
            Assert.That(changes, Is.EqualTo(4));
        }

        [Test]
        public void APlayerAheadOfTheTutorialPassesSeveralStepsAtOnce()
        {
            Tutorial t = Catalog().All[0];
            var run = new TutorialRun(t, startStep: 1);
            run.Count(TutorialStats.RoadsBuilt, 5);
            run.ToolTurnedOn("road.straight");
            Assert.That(run.Check(Stats(("population", 100), ("powered_buildings", 1))), Is.EqualTo(3));
            Assert.That(run.Finished, Is.True);
        }

        [Test]
        public void SkipRestartAndEnd()
        {
            Tutorial t = Catalog().All[0];
            var run = new TutorialRun(t);
            run.Next();
            run.Next(); // skips the tool step
            Assert.That(run.Current.Id, Is.EqualTo("roads"));
            run.Count(TutorialStats.RoadsBuilt);

            run.Restart();
            Assert.That(run.StepIndex, Is.Zero);
            Assert.That(run.CountOf(TutorialStats.RoadsBuilt), Is.Zero);

            run.Abandon();
            Assert.That(run.Abandoned, Is.True);
            Assert.That(run.Running, Is.False);
            run.Next();
            Assert.That(run.StepIndex, Is.Zero, "an ended tutorial does not move");

            run.Restart();
            Assert.That(run.Running, Is.True);
        }

        [Test]
        public void HighlightsMatchIdsPrefixesAndZoneGroups()
        {
            Func<string, string> groups = id => id == "habitacional" ? "residential" : id == "uxc" ? "commercial" : null;
            Assert.That(TutorialHighlight.Matches("road.straight", "road.straight"), Is.True);
            Assert.That(TutorialHighlight.Matches("road.straight", "road.curved"), Is.False);
            Assert.That(TutorialHighlight.Matches("power.*", "power.road"), Is.True);
            Assert.That(TutorialHighlight.Matches("power.*", "water.road"), Is.False);
            Assert.That(TutorialHighlight.Matches("zone:residential", "zoning.zone.habitacional", groups), Is.True);
            Assert.That(TutorialHighlight.Matches("zone:residential", "zoning.zone.uxc", groups), Is.False);
            Assert.That(TutorialHighlight.Matches("zone:residential", "zoning.zone.habitacional"), Is.False, "no zones known");
            Assert.That(TutorialHighlight.Matches(null, "x"), Is.False);

            TutorialStep step = Catalog().All[0].Steps[2];
            Assert.That(TutorialHighlight.Any(step, "road.curved"), Is.True);
            Assert.That(TutorialHighlight.Any(step, "overlays"), Is.False);
            Assert.That(TutorialHighlight.Any(null, "road.curved"), Is.False);
        }

        [Test]
        public void ProgressIsKeptForThePlayer()
        {
            Tutorial t = Catalog().All[0];
            var profile = new TutorialProfile();
            Assert.That(profile.Get(t.FullId).State, Is.EqualTo(TutorialState.NotStarted));

            var run = new TutorialRun(t);
            run.Next();
            var when = new DateTime(2026, 11, 28, 10, 15, 0, DateTimeKind.Utc);
            profile.Record(run, when);
            TutorialProgress p = profile.Get(t.FullId);
            Assert.That(p.State, Is.EqualTo(TutorialState.Started));
            Assert.That(p.Step, Is.EqualTo(1));
            Assert.That(p.Steps, Is.EqualTo(4));

            string toml = profile.ToToml();
            Assert.That(toml, Does.Contain("[\"tiago.lessons/basics\"]"));
            TutorialProfile read = TutorialProfile.Parse(toml);
            Assert.That(read.Get(t.FullId).Step, Is.EqualTo(1));
            Assert.That(read.Get(t.FullId).State, Is.EqualTo(TutorialState.Started));
            Assert.That(read.Get(t.FullId).UpdatedUtc, Is.EqualTo(when));

            // Finished stays finished, even when played again and ended early.
            run.Next();
            run.Next();
            run.Next();
            profile.Record(run, when);
            Assert.That(profile.Get(t.FullId).State, Is.EqualTo(TutorialState.Finished));
            var again = new TutorialRun(t);
            again.Abandon();
            profile.Record(again, when);
            Assert.That(profile.Get(t.FullId).State, Is.EqualTo(TutorialState.Finished));
            Assert.That(TutorialProfile.Parse(profile.ToToml()).Get(t.FullId).State, Is.EqualTo(TutorialState.Finished));
        }

        [Test]
        public void AnUnreadableProgressFileIsKeptAside()
        {
            string folder = Path.Combine(Path.GetTempPath(), "OpenSquare.TutorialTests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, TutorialProfile.FileName);
                Assert.That(TutorialProfile.Load(path).Count, Is.Zero, "a missing file is an empty profile");

                File.WriteAllText(path, "[\"a/b\"\nstate = ");
                var errors = new List<string>();
                TutorialProfile profile = TutorialProfile.Load(path, errors);
                Assert.That(errors, Is.Not.Empty);
                Assert.That(File.Exists(path + ".bad"), Is.True);

                profile.Record(new TutorialProgress("a/b", TutorialState.Abandoned, 2, 5, DateTime.UtcNow));
                profile.Save();
                TutorialProgress read = TutorialProfile.Load(path).Get("a/b");
                Assert.That(read.State, Is.EqualTo(TutorialState.Abandoned));
                Assert.That(read.Step, Is.EqualTo(2));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // ---------- Places, hints, lessons and the new step triggers (#642, #643) ----------

        const string Lesson =
            "name = \"Budget\"\nlesson = true\npanel = \"economy.budget\"\nneeds = \"population >= 300\"\n\n" +
            "[open]\ntext = \"Open the budget.\"\nopen = \"economy.budget\"\nhint = \"The coin on the status bar.\"\nicon = \"coins\"\nhighlight = \"#status.money\"\n\n" +
            "[line]\ntext = \"Draw a line.\"\ncommand = \"AddBusLineCommand\"\nplace = \"river\"\ncamera = true\n\n" +
            "[again]\ntext = \"And another.\"\ncommand = \"AddBusLineCommand\"\nplace = [120, -40.5]\n\n" +
            "[end]\ntext = \"Done.\"\n";

        [Test]
        public void LessonsAndTheNewStepKeysRead()
        {
            var errors = new List<string>();
            Tutorial t = Catalog(Lesson, errors).All.Single();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(t.Lesson, Is.True);
            Assert.That(t.Panel, Is.EqualTo("economy.budget"));
            Assert.That(t.Needs.Stats, Is.EqualTo(new[] { "population" }));

            TutorialStep open = t.Steps[0];
            Assert.That(open.Open, Is.EqualTo("economy.budget"));
            Assert.That(open.Hint, Is.EqualTo("The coin on the status bar."));
            Assert.That(open.Icon, Is.EqualTo("coins"));
            Assert.That(open.Manual, Is.False, "waits for the panel");
            Assert.That(open.Place, Is.Null);

            TutorialStep line = t.Steps[1];
            Assert.That(line.Command, Is.EqualTo("AddBusLineCommand"));
            Assert.That(line.Place.Name, Is.EqualTo(TutorialPlaces.River));
            Assert.That(line.Camera, Is.True);
            Assert.That(t.Steps[2].Place.IsPoint, Is.True);
            Assert.That(t.Steps[2].Place.Point, Is.EqualTo(new TutorialPoint(120f, -40.5f)));
            Assert.That(t.Steps[2].Camera, Is.False);
            Assert.That(t.Steps[3].Manual, Is.True);
            Assert.That(t.Steps[3].Hint, Is.Empty);

            TutorialCatalog catalog = Catalog(Lesson);
            Assert.That(catalog.LessonFor("economy.budget"), Is.SameAs(catalog.All[0]));
            Assert.That(catalog.LessonFor("politics"), Is.Null);
            Assert.That(catalog.Lessons.Count(), Is.EqualTo(1));
            Assert.That(catalog.Tutorials, Is.Empty);
            Assert.That(Catalog().Tutorials.Count(), Is.EqualTo(1), "a tutorial is not a lesson");
        }

        [Test]
        public void BrokenLessonKeysAreReported()
        {
            void Broken(string file, string expected, Func<string, bool> isCommand = null)
            {
                var errors = new List<string>();
                using ModPackage package = ModPackage.FromMemory(Manifest, new Dictionary<string, string> { ["tutorials/basics.toml"] = file });
                Assert.That(TutorialCatalog.Build(new[] { package }, errors, isCommand).Count, Is.Zero, file);
                Assert.That(errors, Has.Count.EqualTo(1), file);
                Assert.That(errors[0], Does.Contain(expected), file);
            }

            Broken("name = \"x\"\n[a]\ntext = \"t\"\nplace = \"volcano\"\n", "not a place the game knows");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\nplace = [1]\n", "\"place\"");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\nplace = [1, 900000]\n", "\"place\"");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\ncamera = true\n", "needs a \"place\"");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\ncamera = \"yes\"\n", "true or false");
            Broken("name = \"x\"\nlesson = 1\n[a]\ntext = \"t\"\n", "true or false");
            Broken("name = \"x\"\nneeds = \"lots of people\"\n[a]\ntext = \"t\"\n", "needs");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\ncommand = \"Add Bus\"\n", "type name");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\ncommand = \"AddBusLinCommand\"\n", "no command called AddBusLinCommand",
                name => name == "AddBusLineCommand");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\nopen = \" \"\n", "\"open\"");
            Broken("name = \"x\"\n[a]\ntext = \"t\"\nhint = 4\n", "\"hint\"");

            // A known command reads.
            var fine = new List<string>();
            using ModPackage ok = ModPackage.FromMemory(Manifest, new Dictionary<string, string> { ["tutorials/basics.toml"] = "name = \"x\"\n[a]\ntext = \"t\"\ncommand = \"AddBusLineCommand\"\n" });
            Assert.That(TutorialCatalog.Build(new[] { ok }, fine, name => name == "AddBusLineCommand").Count, Is.EqualTo(1));
        }

        [Test]
        public void OpenAndCommandStepsWaitForThePanelAndTheCommands()
        {
            Tutorial t = Catalog(Lesson).All[0];
            var run = new TutorialRun(t);
            Func<string, double?> city = Stats(("population", 400));

            run.PanelOpen("politics");
            Assert.That(run.Check(city), Is.Zero, "another panel");
            run.PanelOpen("economy.budget");
            Assert.That(run.Check(city), Is.EqualTo(1));
            Assert.That(run.Current.Id, Is.EqualTo("line"));

            // A command of another type does not count; the first line passes this step only.
            run.CommandApplied("SetTaxRateCommand");
            Assert.That(run.Check(city), Is.Zero);
            run.CommandApplied("AddBusLineCommand");
            Assert.That(run.Check(city), Is.EqualTo(1));
            Assert.That(run.Current.Id, Is.EqualTo("again"), "the second line step needs a second line");
            run.CommandApplied("AddBusLineCommand");
            Assert.That(run.Check(city), Is.EqualTo(1));
            Assert.That(run.Current.Id, Is.EqualTo("end"));

            // A player ahead: two lines drawn before the line steps pass both at once.
            var ahead = new TutorialRun(t, startStep: 1);
            ahead.CommandApplied("AddBusLineCommand");
            ahead.CommandApplied("AddBusLineCommand");
            Assert.That(ahead.Check(city), Is.EqualTo(2));

            // The open flag is the step's own: open before a later open step does not carry over.
            var fresh = new TutorialRun(t);
            fresh.Next();
            fresh.PanelOpen("economy.budget");
            Assert.That(fresh.Check(city), Is.Zero);
        }

        sealed class Refusable
        {
            public string Reason { get; set; }
        }

        sealed class RefusableField
        {
            public string Reason;
        }

        sealed class Silent
        {
            public int Reason { get; set; }
        }

        [Test]
        public void OnlyTheLocalPlayersAppliedCommandsCount()
        {
            Assert.That(TutorialCommands.Counts(0, 0), Is.True);
            Assert.That(TutorialCommands.Counts(1, 0), Is.False, "another player's command, in a shared game");
            Assert.That(TutorialCommands.Counts(-2, 0), Is.False, "the rules'");
            Assert.That(TutorialCommands.Counts(-1, 0), Is.False, "the AI's");
            Assert.That(TutorialCommands.Counts(2, 2), Is.True, "player 2 at this machine");

            Assert.That(TutorialCommands.Refused(new Refusable()), Is.False);
            Assert.That(TutorialCommands.Refused(new Refusable { Reason = "Not enough money" }), Is.True);
            Assert.That(TutorialCommands.Refused(new Refusable { Reason = string.Empty }), Is.False);
            Assert.That(TutorialCommands.Refused(new RefusableField { Reason = "No" }), Is.True);
            Assert.That(TutorialCommands.Refused(new Silent { Reason = 3 }), Is.False, "a Reason that is not text is not a refusal");
            Assert.That(TutorialCommands.Refused(new object()), Is.False, "a type without a Reason counts as applied");
            Assert.That(TutorialCommands.Refused(null), Is.True);
            Assert.That(TutorialCommands.CountOf("AddBusLineCommand"), Is.EqualTo("command:AddBusLineCommand"));
        }

        sealed class Facts : ITutorialPlaceFacts
        {
            public readonly Dictionary<string, TutorialPoint> Known = new Dictionary<string, TutorialPoint>();
            public List<TutorialPoint[]> Lines = new List<TutorialPoint[]>();

            public TutorialPoint? Find(string name) => Known.TryGetValue(name, out TutorialPoint p) ? p : (TutorialPoint?)null;

            public IReadOnlyList<TutorialPoint[]> Rivers => Lines;
        }

        [Test]
        public void PlacesResolveFromTheCitysFacts()
        {
            var facts = new Facts();
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.At(5, 6), facts), Is.EqualTo(new TutorialPoint(5, 6)));
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.Named("start"), facts), Is.EqualTo(TutorialPlaces.Centre), "no road out: the map's centre");
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.Named("river"), facts), Is.Null, "no river on this map: no pointer");
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.Named("power-in"), facts), Is.Null);
            Assert.That(TutorialPlaces.Resolve(null, facts), Is.Null);

            // The river's nearest point to the start, on a segment, not only at its points.
            facts.Known["start"] = new TutorialPoint(100, 0);
            facts.Lines.Add(new[] { new TutorialPoint(-1000, 300), new TutorialPoint(1000, 300) });
            facts.Lines.Add(new[] { new TutorialPoint(900, -900), new TutorialPoint(900, 900) });
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.Named("start"), facts), Is.EqualTo(new TutorialPoint(100, 0)));
            // Float arithmetic: the projection lands within a hair of (100, 300), not on it, under Mono.
            TutorialPoint? river = TutorialPlaces.Resolve(TutorialPlace.Named("river"), facts);
            Assert.That(river.HasValue, Is.True);
            Assert.That(river.Value.X, Is.EqualTo(100f).Within(0.01f));
            Assert.That(river.Value.Z, Is.EqualTo(300f).Within(0.01f));
            facts.Known["unpowered"] = new TutorialPoint(7, 8);
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.Named("unpowered"), facts), Is.EqualTo(new TutorialPoint(7, 8)));

            Assert.That(TutorialPlaces.NearestOnSegment(new TutorialPoint(0, 0), new TutorialPoint(10, 0), new TutorialPoint(-5, 3)), Is.EqualTo(new TutorialPoint(0, 0)));
            Assert.That(TutorialPlaces.NearestOnLines(new List<TutorialPoint[]> { new[] { new TutorialPoint(4, 4) }, null, new TutorialPoint[0] }, new TutorialPoint(0, 0)),
                Is.EqualTo(new TutorialPoint(4, 4)));

            // Beside a road heading north (+z): its right is east (+x); the zoned side is passed over.
            var mid = new TutorialPoint(0, 0);
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => false), Is.EqualTo(new TutorialPoint(20, 0)));
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => x > 0), Is.EqualTo(new TutorialPoint(-20, 0)));
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => true), Is.EqualTo(new TutorialPoint(20, 0)), "both zoned: the right");
            Assert.That(TutorialPlaces.Beside(mid, 0, 0, null), Is.Null);
        }

        [Test]
        public void NeedsGiveTheComparisonThatFails()
        {
            Tutorial lesson = Catalog(Lesson).All[0];
            Assert.That(TutorialNeeds.Unmet(lesson, Stats(("population", 400))), Is.Null);
            OpenSquare.Core.Achievements.Comparison? unmet = TutorialNeeds.Unmet(lesson, Stats(("population", 100)));
            Assert.That(unmet.HasValue, Is.True);
            Assert.That(unmet.Value.Stat, Is.EqualTo("population"));
            Assert.That(unmet.Value.Value, Is.EqualTo(300));
            Assert.That(TutorialNeeds.Unmet(lesson, Stats()), Is.Not.Null, "unmeasured fails");
            Assert.That(TutorialNeeds.Unmet(Catalog().All[0], Stats()), Is.Null, "a tutorial without needs");
        }

        [Test]
        public void ATutorialComesBackFromASaveForThePlayerWhoSavedIt()
        {
            TutorialCatalog catalog = Catalog(Lesson);
            var run = new TutorialRun(catalog.All[0]);
            run.PanelOpen("economy.budget");
            run.Check(Stats());
            run.CommandApplied("AddBusLineCommand");
            run.Count(TutorialStats.RoadsBuilt, 3);
            run.Check(Stats());
            Assert.That(run.StepIndex, Is.EqualTo(2));

            byte[] bytes = Bytes(TutorialSaveState.Of(run, player: 3));
            TutorialSaveState read = Read(bytes);
            Assert.That(read.FullId, Is.EqualTo("tiago.lessons/basics"));
            Assert.That(read.Step, Is.EqualTo(2));
            Assert.That(read.Player, Is.EqualTo(3));
            Assert.That(read.Ended, Is.False);
            Assert.That(Bytes(read), Is.EqualTo(bytes), "a loaded state saves to the same bytes");

            TutorialRun back = read.ToRun(catalog, localPlayer: 3);
            Assert.That(back.StepIndex, Is.EqualTo(2));
            Assert.That(back.Running, Is.True);
            Assert.That(back.CountOf(TutorialStats.RoadsBuilt), Is.EqualTo(3));
            back.CommandApplied("AddBusLineCommand");
            Assert.That(back.Check(Stats()), Is.EqualTo(1), "the line counted before the save still counts");

            Assert.That(read.ToRun(catalog, localPlayer: 0), Is.Null, "a joiner starts without the saver's tutorial");
            Assert.That(read.ToRun(Catalog(), localPlayer: 3), Is.Not.Null.And.Property("StepIndex").EqualTo(2), "same id, still four steps");
            Assert.That(read.ToRun(TutorialCatalog.Empty, localPlayer: 3), Is.Null, "no longer installed");

            // Fewer steps now than the step saved: dropped quietly.
            const string shorter = "name = \"Budget\"\n[a]\ntext = \"t\"\n";
            Assert.That(read.ToRun(Catalog(shorter), localPlayer: 3), Is.Null);

            // Ended, then taken up again.
            run.Abandon();
            TutorialRun ended = Read(Bytes(TutorialSaveState.Of(run, 0))).ToRun(catalog, 0);
            Assert.That(ended.Abandoned, Is.True);
            ended.Resume();
            Assert.That(ended.Running, Is.True);
            Assert.That(ended.StepIndex, Is.EqualTo(2));

            // Nothing kept: none, or a finished one.
            Assert.That(Read(Bytes(null)), Is.Null);
            Assert.That(TutorialSaveState.Of(null, 0), Is.Null);
            var done = new TutorialRun(catalog.All[0], startStep: 4);
            Assert.That(TutorialSaveState.Of(done, 0), Is.Null);
        }

        [Test]
        public void ADamagedTutorialSectionIsRefused()
        {
            // A huge count of counts.
            byte[] hostile = Write(w =>
            {
                w.Write(true);
                w.Write("a/b");
                w.Write(0);
                w.Write(false);
                w.Write(0);
                w.Write(int.MaxValue);
            });
            Assert.Throws<InvalidDataException>(() => Read(hostile));

            // A count of counts the bytes cannot hold.
            byte[] longer = Write(w =>
            {
                w.Write(true);
                w.Write("a/b");
                w.Write(0);
                w.Write(false);
                w.Write(0);
                w.Write(200);
            });
            Assert.Throws<InvalidDataException>(() => Read(longer));

            // A name longer than the bytes left.
            byte[] name = Write(w =>
            {
                w.Write(true);
                w.Write((byte)0xFF);
                w.Write((byte)0xFF);
                w.Write((byte)0xFF);
                w.Write((byte)0x7F);
            });
            Assert.Throws<InvalidDataException>(() => Read(name));

            // A negative step or count.
            Assert.Throws<InvalidDataException>(() => Read(Write(w =>
            {
                w.Write(true);
                w.Write("a/b");
                w.Write(-1);
                w.Write(false);
                w.Write(0);
                w.Write(0);
            })));
            Assert.Throws<InvalidDataException>(() => Read(Write(w =>
            {
                w.Write(true);
                w.Write("a/b");
                w.Write(0);
                w.Write(false);
                w.Write(0);
                w.Write(1);
                w.Write("roads_built");
                w.Write(-5L);
            })));

            // A newer layout.
            Assert.Throws<InvalidDataException>(() => TutorialSaveState.Read(new BinaryReader(new MemoryStream(Bytes(null))), TutorialSaveState.Layout + 1));

            // A huge step reads, and is dropped when brought back.
            TutorialSaveState far = Read(Write(w =>
            {
                w.Write(true);
                w.Write("tiago.lessons/basics");
                w.Write(int.MaxValue);
                w.Write(false);
                w.Write(0);
                w.Write(0);
                w.Write(0); // no streets
                w.Write(false); // not put aside
                w.Write("gone"); // the step's id
                w.Write(false); // judged
            }));
            Assert.That(far.ToRun(Catalog(), 0), Is.Null);
        }

        // ---------- Skipped steps, keys, places, counting and access (#1998) ----------

        [Test]
        public void AStepIsLeftOutWhenTheCityHasWhatItTeaches()
        {
            const string file = "name = \"x\"\n[a]\ntext = \"t\"\n" +
                "[b]\ntext = \"Build a connection.\"\nskip_if = \"power_sources >= 1\"\ncondition = \"power_sources >= 1\"\n" +
                "[c]\ntext = \"Read.\"\nskip_if = \"unpowered_buildings < 1\"\n[d]\ntext = \"End.\"\nplan = true\n";
            Tutorial t = Catalog(file).All.Single();
            Assert.That(t.Steps[1].SkipIf.Stats, Is.EqualTo(new[] { "power_sources" }));
            Assert.That(t.Steps[3].ShowPlan, Is.True);
            Assert.That(t.Steps[0].ShowPlan, Is.False);

            var run = new TutorialRun(t);
            run.Next();
            Assert.That(run.Check(Stats(("power_sources", 1), ("unpowered_buildings", 0))), Is.EqualTo(2), "both left out, one to read too");
            Assert.That(run.Current.Id, Is.EqualTo("d"));

            // Judged once, as the step begins: what holds later does not take a step to read away.
            var later = new TutorialRun(t, startStep: 2);
            Assert.That(later.Check(Stats(("unpowered_buildings", 3))), Is.Zero);
            Assert.That(later.Check(Stats(("unpowered_buildings", 0))), Is.Zero);
            Assert.That(later.Current.Id, Is.EqualTo("c"));

            // A statistic not yet known, just after a load: the card waits with the step, and leaves it out once it is known.
            var unknown = new TutorialRun(t, startStep: 2);
            Assert.That(unknown.Check(Stats()), Is.Zero);
            Assert.That(unknown.Deciding, Is.True);
            Assert.That(unknown.Check(Stats(("unpowered_buildings", 0))), Is.EqualTo(1));
            Assert.That(unknown.Current.Id, Is.EqualTo("d"));

            // One that stays unknown does not hold the lesson up: the step shows, and then stays.
            var never = new TutorialRun(t, startStep: 2);
            for (int i = 0; i < TutorialRun.MaxSkipWaits; i++)
            {
                Assert.That(never.Deciding, Is.True);
                Assert.That(never.Check(Stats()), Is.Zero);
            }

            Assert.That(never.Deciding, Is.False);
            Assert.That(never.Check(Stats(("unpowered_buildings", 0))), Is.Zero);
            Assert.That(never.Current.Id, Is.EqualTo("c"));

            var errors = new List<string>();
            Catalog("name = \"x\"\n[a]\ntext = \"t\"\nskip_if = \"when dark\"\n", errors);
            Assert.That(errors.Single(), Does.Contain("skip_if"));
        }

        [Test]
        public void AConditionIsNotJudgedWhileAnUnknownFigureCouldDecideIt()
        {
            AchievementCondition both = AchievementCondition.Parse("a <= 0 and b >= 1"), either = AchievementCondition.Parse("a <= 0 or b >= 1");
            Assert.That(both.Judge(Stats(("a", 0))), Is.Null);
            Assert.That(both.Judge(Stats(("a", 3))), Is.False, "whatever b is");
            Assert.That(both.Judge(Stats(("a", 0), ("b", 1))), Is.True);
            Assert.That(either.Judge(Stats(("a", 0))), Is.True);
            Assert.That(either.Judge(Stats(("a", 3))), Is.Null);
            Assert.That(either.Judge(Stats(("a", 3), ("b", 0))), Is.False);
        }

        [Test]
        public void AStepBeingReadStaysAfterALoadAndOneNotJudgedIsJudged()
        {
            TutorialCatalog catalog = Catalog("name = \"x\"\n[a]\ntext = \"t\"\nskip_if = \"unpowered_buildings < 1\"\n[b]\ntext = \"t\"\n");
            Func<string, double?> healthy = Stats(("unpowered_buildings", 0));
            var run = new TutorialRun(catalog.All.Single());
            run.Check(Stats());
            TutorialRun waiting = Read(Bytes(TutorialSaveState.Of(run, 0))).ToRun(catalog, 0);
            Assert.That(waiting.Deciding, Is.True);
            Assert.That(waiting.Check(healthy), Is.EqualTo(1));

            run.Check(Stats(("unpowered_buildings", 2)));
            TutorialRun reading = Read(Bytes(TutorialSaveState.Of(run, 0))).ToRun(catalog, 0);
            Assert.That(reading.Deciding, Is.False);
            Assert.That(reading.Check(healthy), Is.Zero, "the step on screen when it was saved");
        }

        [Test]
        public void AStepIsFoundByItsIdAfterStepsWereAdded()
        {
            const string head = "name = \"Budget\"\n", b = "[b]\ntext = \"t\"\n", c = "[c]\ntext = \"t\"\n";
            var run = new TutorialRun(Catalog(head + b + c).All.Single(), startStep: 1);
            TutorialSaveState read = Read(Bytes(TutorialSaveState.Of(run, 0)));
            Assert.That(read.ToRun(Catalog(head + "[new]\ntext = \"t\"\n" + b + "[more]\ntext = \"t\"\n" + c), 0).Current.Id, Is.EqualTo("c"));
            Assert.That(read.ToRun(Catalog(head + b + "[other]\ntext = \"t\"\n"), 0).Current.Id, Is.EqualTo("other"), "the step is gone: by its number");
        }

        [Test]
        public void OnlyWhatIsDoneWhileALessonRunsCounts()
        {
            var log = new TutorialLog();
            log.SkipTo(5);
            Assert.That(log.Take(0, 7, running: true), Is.EqualTo(5), "two more since it began");
            Assert.That(log.Take(0, 7, running: true), Is.EqualTo(7), "read once");

            // Ended or finished: what is built then is passed over, and Restart or Resume counts from there.
            Assert.That(log.Take(0, 20, running: false), Is.EqualTo(20));
            Assert.That(log.Take(0, 21, running: true), Is.EqualTo(20));

            Assert.That(log.Take(30, 40, running: true), Is.EqualTo(30), "the oldest the log still keeps");
            Assert.That(log.Take(0, 3, running: true), Is.EqualTo(3), "cleared: nothing of the new log");
            Assert.That(log.Take(0, 4, running: true), Is.EqualTo(3));
        }

        [Test]
        public void PathsAreNotCountedAsStreets()
        {
            var run = new TutorialRun(Catalog().All[0], startStep: 2);
            run.StreetBuilt(Line(1), RoadPresets.Get(RoadPresets.LocalStreet));
            for (int i = 2; i < 5; i++) run.StreetBuilt(Line(i), RoadPresets.Get(RoadPresets.Footpath));
            Assert.That(run.CountOf(TutorialStats.RoadsBuilt), Is.EqualTo(1));
            Assert.That(run.LastStreet.Points[0].Z, Is.EqualTo(1f), "homes are not zoned beside a path");
            run.StreetBuilt(Line(5), RoadPresets.Get(RoadPresets.PedestrianStreet));
            run.StreetBuilt(Line(6));
            Assert.That(run.CountOf(TutorialStats.RoadsBuilt), Is.EqualTo(3), "a walking street, and the road tool's own");
        }

        [Test]
        public void AStepLeftOutOrSkippedNeedsNoCommand()
        {
            const string file = "name = \"x\"\n[a]\ntext = \"t\"\ncommand = \"AddBusLineCommand\"\nskip_if = \"homes >= 1\"\n" +
                "[b]\ntext = \"t\"\ncommand = \"AddBusLineCommand\"\n[c]\ntext = \"t\"\ncommand = \"AddBusLineCommand\"\n[d]\ntext = \"t\"\n";
            TutorialCatalog catalog = Catalog(file);
            var run = new TutorialRun(catalog.All.Single());
            run.Check(Stats(("homes", 1)));
            Assert.That(run.Current.Id, Is.EqualTo("b"));
            run.CommandApplied("AddBusLineCommand");
            Assert.That(run.Check(Stats()), Is.EqualTo(1), "one line, for the first step that asks for one");
            Assert.That(run.Check(Stats()), Is.Zero);

            var skipped = new TutorialRun(catalog.All.Single(), startStep: 1);
            skipped.Next();
            skipped.CommandApplied("AddBusLineCommand");
            Assert.That(skipped.Check(Stats()), Is.EqualTo(1));

            // A save from before layout 4 still counts the line of a step already done.
            byte[] old = Write(w =>
            {
                w.Write(true);
                w.Write(catalog.All.Single().FullId);
                w.Write(1);
                w.Write(false);
                w.Write(0);
                w.Write(1);
                w.Write("command:AddBusLineCommand");
                w.Write(1L);
            });
            using var r = new BinaryReader(new MemoryStream(old));
            Assert.That(TutorialSaveState.Read(r, layout: 1).ToRun(catalog, 0).Check(Stats()), Is.Zero);
        }

        [Test]
        public void KeyPlaceholdersAreCheckedAndPrintTheKeyInForce()
        {
            foreach (string bad in new[] { "text = \"Press {key:road.strait}.\"", "text = \"t\"\nhint = \"{key:}\"", "text = \"t\"\ntitle = \"{key:road.straight\"" })
            {
                var errors = new List<string>();
                Assert.That(Catalog("name = \"x\"\n[a]\n" + bad + "\n", errors).Count, Is.Zero, bad);
                Assert.That(errors.Single(), Does.Contain("{key:"), bad);
            }

            const string text = "Press {key:road.straight}, then {key:camera.zoomIn}; {0} and {key:no.such}.";
            KeyBindings kept = KeyBindings.Current;
            try
            {
                KeyBindings.Current = new KeyBindings();
                Assert.That(TutorialText.Expand(text), Is.EqualTo("Press 1, then =; {0} and {key:no.such}."));
                Assert.That(KeyBindings.Current.Rebind(KeyIds.RoadStraight, new KeyChord("J")), Is.True);
                Assert.That(TutorialText.Expand("{key:road.straight}"), Is.EqualTo("J"));
                Assert.That(TutorialText.Expand("{key:camera.panUp}", id => "Z"), Is.EqualTo("Z"));
            }
            finally
            {
                KeyBindings.Current = kept;
            }
        }

        [Test]
        public void TheZonePointerKeepsToLandTheZoneMayBePaintedOn()
        {
            var mid = new TutorialPoint(0, 0);
            var right = new TutorialPoint(20, 0);
            var left = new TutorialPoint(-20, 0);
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => false, allowed: (x, z) => x < 0), Is.EqualTo(left), "shops are planned on the right");
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => x < 0, allowed: (x, z) => x < 0), Is.EqualTo(left), "zoned, but the only side");
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => x > 0, allowed: (x, z) => true), Is.EqualTo(left));
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => true, allowed: (x, z) => true), Is.EqualTo(right));
            Assert.That(TutorialPlaces.Beside(mid, 0, 1, (x, z) => false, allowed: (x, z) => false), Is.Null);

            var facts = new Facts();
            facts.Known["zone-here-jobs"] = new TutorialPoint(1, 2);
            Assert.That(TutorialPlaces.Resolve(TutorialPlace.Named("zone-here-jobs"), facts), Is.EqualTo(new TutorialPoint(1, 2)));
            Assert.That(Catalog("name = \"x\"\n[a]\ntext = \"t\"\nplace = \"zone-here-jobs\"\n").Count, Is.EqualTo(1));
        }

        [Test]
        public void TheCrossPutsALessonAsideAndItsButtonBringsItBack()
        {
            Tutorial t = Catalog("name = \"x\"\n[tool]\ntext = \"t\"\ntool = \"road.straight\"\n" +
                "[roads]\ntext = \"t\"\ncondition = \"roads_built >= 1\"\n[read]\ntext = \"t\"\nskip_if = \"power_sources >= 1\"\n[end]\ntext = \"t\"\n").All.Single();
            var run = new TutorialRun(t);
            int changes = 0;
            run.Changed += _ => changes++;
            Assert.That(run.CardUp && run.HoldsCorner && !run.CanResume, Is.True);

            run.PutAside();
            Assert.That(run.Folded, Is.True);
            Assert.That(run.Running, Is.True, "put aside, not ended");
            Assert.That(run.Abandoned, Is.False);
            Assert.That(run.CardUp, Is.False);
            Assert.That(run.HoldsCorner, Is.True, "its button is there");
            Assert.That(run.CanResume, Is.True);
            Assert.That(changes, Is.EqualTo(1));
            run.PutAside();
            Assert.That(changes, Is.EqualTo(1), "already aside");

            // What the player does meanwhile counts, but no step goes by unseen.
            run.ToolTurnedOn("road.straight");
            run.StreetBuilt(Line(1));
            Assert.That(run.Check(Stats(("power_sources", 1))), Is.Zero);
            Assert.That(run.Current.Id, Is.EqualTo("tool"));

            run.Resume();
            Assert.That(run.CardUp, Is.True);
            Assert.That(run.Check(Stats(("power_sources", 1))), Is.EqualTo(3), "both done, one left out");
            Assert.That(run.Current.Id, Is.EqualTo("end"));

            // Ended from aside or not, the corner is free; finished, once its card is closed.
            run.PutAside();
            run.Abandon();
            Assert.That(run.Folded || run.CardUp || run.HoldsCorner, Is.False);
            run.Resume();
            run.Next();
            Assert.That(run.Finished && run.CardUp && run.HoldsCorner, Is.True);
            run.PutAside();
            Assert.That(run.CardUp || run.HoldsCorner || run.CanResume, Is.False);
            run.Restart();
            Assert.That(run.CardUp, Is.True);
        }

        [Test]
        public void ALessonPutAsideOrEndedComesBackSoFromASave()
        {
            TutorialCatalog catalog = Catalog();
            var run = new TutorialRun(catalog.All[0], startStep: 1);
            run.PutAside();
            TutorialSaveState read = Read(Bytes(TutorialSaveState.Of(run, 0)));
            TutorialRun back = read.ToRun(catalog, 0);
            Assert.That(back.Folded && back.HoldsCorner && !back.CardUp, Is.True);
            Assert.That(back.StepIndex, Is.EqualTo(1));

            run.Abandon();
            back = Read(Bytes(TutorialSaveState.Of(run, 0))).ToRun(catalog, 0);
            Assert.That(back.Abandoned && back.CanResume, Is.True);
            Assert.That(back.Folded || back.HoldsCorner, Is.False, "an ended lesson leaves the corner to the goals");
        }

        [Test]
        public void AStepMayShowTheCamerasKeys()
        {
            Tutorial t = Catalog("name = \"x\"\n[a]\ntext = \"t\"\ncamera_keys = true\n[b]\ntext = \"t\"\n").All.Single();
            Assert.That(t.Steps.Select(s => s.CameraKeys), Is.EqualTo(new[] { true, false }));
        }

        static List<TutorialPoint> Line(float z) => new List<TutorialPoint> { new TutorialPoint(1, z), new TutorialPoint(3, z), new TutorialPoint(5, z), new TutorialPoint(7, z) };

        [Test]
        public void AStreetUndoneOrPulledDownIsTakenOffTheCount()
        {
            var run = new TutorialRun(Catalog().All[0], startStep: 2);
            run.StreetBuilt(Line(10));
            run.StreetBuilt(Line(20));
            run.DropRemovedStreets(p => p.Z == 10);
            Assert.That(run.CountOf(TutorialStats.RoadsBuilt), Is.EqualTo(1));
            Assert.That(run.Check(Stats()), Is.Zero, "one street, not two");
            Assert.That(run.LastStreet.TryMiddle(out TutorialPoint middle, out float dirX, out float dirZ), Is.True);
            Assert.That(middle, Is.EqualTo(new TutorialPoint(4, 10)));
            Assert.That(dirX, Is.EqualTo(2f));
            Assert.That(dirZ, Is.EqualTo(0f));

            // Part of a street left keeps it.
            run.DropRemovedStreets(p => p.X == 7);
            Assert.That(run.CountOf(TutorialStats.RoadsBuilt), Is.EqualTo(1));
            run.DropRemovedStreets(p => false);
            Assert.That(run.CountOf(TutorialStats.RoadsBuilt), Is.Zero);
            Assert.That(run.LastStreet, Is.Null);

            // A grid gives one street for each of its lines: a small one is enough.
            for (int i = 0; i < 4; i++) run.StreetBuilt(Line(i));
            Assert.That(run.Check(Stats()), Is.EqualTo(1));

            run.Restart();
            Assert.That(run.Streets, Is.Empty);

            // A long road keeps three of its pieces.
            var longRoad = new List<TutorialPoint>();
            for (int i = 0; i < 10; i++) longRoad.AddRange(Line(i));
            Assert.That(new TutorialStreet(longRoad).Points.Select(p => p.Z).Distinct(), Is.EqualTo(new[] { 0f, 5f, 9f }));
        }

        [Test]
        public void ABareStreetCountsBoughtFreeOrImportedButNotTheMapsOwnRoad()
        {
            var mapRoad = new List<TutorialPoint> { new TutorialPoint(0, 0), new TutorialPoint(500, 0), new TutorialPoint(900, 400) };
            TutorialPoint[] onIt = { new TutorialPoint(450, 1), new TutorialPoint(500, 0), new TutorialPoint(600, 100) };
            TutorialPoint[] across = { new TutorialPoint(300, -50), new TutorialPoint(300, 0), new TutorialPoint(300, 50) };
            Assert.That(TutorialStreets.Counts(0, mapRoad, onIt), Is.False, "the map's own");
            Assert.That(TutorialStreets.Counts(0, mapRoad, across), Is.True, "built free, or imported");
            Assert.That(TutorialStreets.Counts(-1, mapRoad, across), Is.True, "of an older save");
            Assert.That(TutorialStreets.Counts(500, mapRoad, onIt), Is.True, "bought");
            Assert.That(TutorialStreets.Counts(0, new TutorialPoint[0], onIt), Is.True, "a map that starts with no road");
            Assert.That(TutorialStreets.Counts(0, null, across), Is.Null, "not known yet");
            Assert.That(TutorialStreets.Counts(500, null, across), Is.True);

            Assert.That(TutorialStreets.IsStreet(RoadClass.Local, true, 12f), Is.True);
            Assert.That(TutorialStreets.IsStreet(RoadClass.Local, false, 5f), Is.False, "track");
            Assert.That(TutorialStreets.IsStreet(RoadClass.Motorway, true, 30f), Is.False);
            Assert.That(TutorialStreets.IsStreet(RoadClass.Footway, false, 10f), Is.True, "a walking street");
            Assert.That(TutorialStreets.IsStreet(RoadClass.Footway, false, 2f), Is.False, "a path");
        }

        [Test]
        public void StreetsComeBackFromASaveAndAnOlderSaveStillLoads()
        {
            TutorialCatalog catalog = Catalog();
            var run = new TutorialRun(catalog.All[0], startStep: 2);
            run.StreetBuilt(Line(10));
            byte[] bytes = Bytes(TutorialSaveState.Of(run, 0));
            TutorialSaveState read = Read(bytes);
            Assert.That(Bytes(read), Is.EqualTo(bytes));
            TutorialRun back = read.ToRun(catalog, 0);
            back.DropRemovedStreets(p => false);
            Assert.That(back.CountOf(TutorialStats.RoadsBuilt), Is.Zero);

            // Layout 1 had no streets: the count stays as saved, whatever stands.
            byte[] old = Write(w =>
            {
                w.Write(true);
                w.Write("tiago.lessons/basics");
                w.Write(2);
                w.Write(false);
                w.Write(0);
                w.Write(1);
                w.Write("roads_built");
                w.Write(1L);
            });
            using var r = new BinaryReader(new MemoryStream(old));
            TutorialRun older = TutorialSaveState.Read(r, layout: 1).ToRun(catalog, 0);
            older.DropRemovedStreets(p => false);
            Assert.That(older.CountOf(TutorialStats.RoadsBuilt), Is.EqualTo(1));
            older.StreetBuilt(Line(1));
            Assert.That(older.Check(Stats()), Is.EqualTo(1));

            // A street with more points than one keeps is refused.
            Assert.Throws<InvalidDataException>(() => Read(Write(w =>
            {
                w.Write(true);
                w.Write("a/b");
                w.Write(0);
                w.Write(false);
                w.Write(0);
                w.Write(0);
                w.Write(1);
                w.Write(1000);
            })));
        }

        [Test]
        public void ALessonSaysWhatIsLockedOrNotTheOfficesToGive()
        {
            const string file = "name = \"Bus\"\nlesson = true\n[depot]\ntext = \"t\"\nhighlight = \"transport.bus.depot\"\n" +
                "[either]\ntext = \"t\"\nhighlight = [\"power.plant\", \"power.connection\", \"politics.panel\"]\n" +
                "[tax]\ntext = \"t\"\ncommand = \"SetTaxRateCommand\"\n";
            Tutorial t = Catalog(file).All.Single();
            var features = new Dictionary<string, string> { ["transport.bus.depot"] = "transport.bus", ["power.plant"] = "big", ["power.connection"] = "" };
            Func<string, string> featureOf = id => features.TryGetValue(id, out string f) ? f : null;

            Assert.That(TutorialAccess.LockedFeature(t, featureOf, f => false), Is.EqualTo("transport.bus"));
            Assert.That(TutorialAccess.LockedFeature(t, featureOf, f => f == "transport.bus"), Is.Null, "one of the tools a step lights is enough");

            Func<string, string> permissionOf = c => c == "SetTaxRateCommand" ? "finance.taxes" : null;
            Assert.That(TutorialAccess.MissingPermission(t, permissionOf, p => false), Is.EqualTo("finance.taxes"));
            Assert.That(TutorialAccess.MissingPermission(t, permissionOf, p => true), Is.Null);

            // A refused change of tax does not pass its step.
            var run = new TutorialRun(t, startStep: 2);
            Assert.That(TutorialCommands.Refused(new Refusable { Reason = "The state sets this rate." }), Is.True);
            Assert.That(run.Check(Stats()), Is.Zero);
        }

        static byte[] Write(Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                write(w);
            }

            return stream.ToArray();
        }

        static byte[] Bytes(TutorialSaveState state) => Write(w => TutorialSaveState.Write(w, state));

        static TutorialSaveState Read(byte[] bytes)
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            return TutorialSaveState.Read(r);
        }

        [Test]
        public void TheGamesFirstTutorialReads()
        {
            string folder = null;
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null && folder == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", "core.tutorials");
                    if (Directory.Exists(candidate))
                    {
                        folder = candidate;
                    }
                }
            }

            Assert.That(folder, Is.Not.Null, "core.tutorials not found");
            using ModPackage package = ModPackage.Open(folder);
            Assert.That(package.Manifest.IsCore, Is.True);
            var errors = new List<string>();
            TutorialCatalog catalog = TutorialCatalog.Build(new[] { package }, errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Tutorial first = catalog.Find("core.tutorials/first-town");
            Assert.That(first, Is.Not.Null);
            Assert.That(first.Steps.Count, Is.GreaterThanOrEqualTo(5));
            Assert.That(first.Steps[0].Manual, Is.True, "it opens with a welcome to read");
            Assert.That(first.Steps.Last().Manual, Is.True, "it ends with a step to read");

            // Every statistic is one the tutorials or the game measure (rule statistics are listed in Scripting/RuleStats.cs).
            var known = new HashSet<string>(TutorialStats.Names) { "population", "buildings", "homes", "jobs", "money" };
            Assert.That(first.Steps.Where(s => s.Condition != null).SelectMany(s => s.Condition.Stats).Where(s => !known.Contains(s)), Is.Empty);

            // It teaches roads, zoning, electricity and water: each lit up by some step.
            string[] lit = first.Steps.SelectMany(s => s.Highlight).ToArray();
            Assert.That(lit, Has.Member("road.straight"));
            Assert.That(lit, Has.Member("zone:residential"));
            Assert.That(lit.Any(h => h.StartsWith("power.", StringComparison.Ordinal)), Is.True);
            Assert.That(lit.Any(h => h.StartsWith("water.", StringComparison.Ordinal)), Is.True);

            // It points at the map: the streets start at the road out, homes beside the last street (#642).
            Assert.That(first.Steps.Where(s => s.Place != null).Select(s => s.Place.Name), Has.Member(TutorialPlaces.Start));
            Assert.That(first.Steps.Where(s => s.Place != null).Select(s => s.Place.Name), Has.Member(TutorialPlaces.ZoneHere));
            Assert.That(first.Steps.Count(s => s.Hint.Length > 0), Is.GreaterThanOrEqualTo(3), "hints on the steps players stall on");
            Assert.That(first.Lesson, Is.False);

            // What the electricity and water steps do in different towns (#1998). A new generated map has its
            // sources and its transformer, and nothing fed yet: the player reads only about the streets.
            var town = new Dictionary<string, double>
            {
                ["power_sources"] = 1, ["power_transformers"] = 1, ["water_sources"] = 1,
                ["streets_without_power"] = 0, ["streets_without_water"] = 0,
                ["powered_buildings"] = 0, ["watered_buildings"] = 0,
            };
            Assert.That(StepsShown(first, town), Is.EqualTo(new[] { "power-lines", "water-mains" }));

            // A healthy town: nothing to do.
            town["powered_buildings"] = town["watered_buildings"] = 20;
            Assert.That(StepsShown(first, town), Is.Empty);

            // A real place with no connections: each one is asked for and waited on.
            town["power_sources"] = town["power_transformers"] = town["water_sources"] = 0;
            town["powered_buildings"] = town["watered_buildings"] = 0;
            town["streets_without_power"] = town["streets_without_water"] = 5;
            Assert.That(StepsShown(first, town), Is.EqualTo(new[] { "power-source", "transformer", "power-lines", "water-source", "water-mains" }));

            // A save from before its two newest steps comes back at the step it was at.
            byte[] old = Write(w =>
            {
                w.Write(true);
                w.Write(first.FullId);
                w.Write(9);
                w.Write(false);
                w.Write(0);
                w.Write(0);
            });
            using var r = new BinaryReader(new MemoryStream(old));
            Assert.That(TutorialSaveState.Read(r, layout: 1).ToRun(catalog, 0).Current.Id, Is.EqualTo("time"));
        }

        // The electricity and water steps that stop and show in a city with these figures (Next pressed on each).
        static string[] StepsShown(Tutorial tutorial, Dictionary<string, double> city)
        {
            int from = tutorial.Steps.ToList().FindIndex(s => s.Id == "power-source");
            var run = new TutorialRun(tutorial, from);
            var shown = new List<string>();
            Func<string, double?> read = name => city.TryGetValue(name, out double v) ? v : (double?)null;
            run.Check(read);
            while (run.Running && run.Current.Id != "time")
            {
                shown.Add(run.Current.Id);
                run.Next();
                run.Check(read);
            }

            return shown.ToArray();
        }
    }
}
