using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Terrain;
using OpenSquare.Scripting;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A trusted C# plugin for <see cref="PackageSimulationCheckTests"/> (#592).
    /// Idle unless a test arms it, so loading this assembly elsewhere
    /// (TrustedPluginsTests) does nothing.
    /// </summary>
    public sealed class CheckedTrustedPlugin : ITrustedPlugin
    {
        public static bool Armed;
        public static string FailOnLoad;
        public static bool AddFailingSystem;
        public static int Loads;

        public void OnLoad(TrustedPluginContext context)
        {
            if (!Armed) return;
            Loads++;
            if (FailOnLoad != null) throw new InvalidOperationException(FailOnLoad);
            if (AddFailingSystem) context.AddSystem<CheckedPluginFailingSystem>();
        }

        public void OnUnload()
        {
        }

        public static void Disarm()
        {
            Armed = false;
            FailOnLoad = null;
            AddFailingSystem = false;
            Loads = 0;
        }
    }

    /// <summary>A plugin's system that breaks on every tick; only ever added by <see cref="CheckedTrustedPlugin"/>.</summary>
    [DisableAutoCreation]
    public partial class CheckedPluginFailingSystem : SystemBase
    {
        protected override void OnUpdate() => throw new InvalidOperationException("a C# plugin's system broke");
    }

    /// <summary>
    /// The headless simulation tick of verified compatibility (#409): a
    /// package's content in force with the game's own packages, every game
    /// system stepped on an empty map across a new year, exceptions and
    /// failing hooks reported against the package.
    /// </summary>
    public class PackageSimulationCheckTests
    {
        const int Ticks = 20;

        List<ModPackage> m_Base;
        bool m_IgnoreFailing;

        [SetUp]
        public void SetUp()
        {
            m_IgnoreFailing = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true; // systems and plugins log their failures; the check collects them
            MapSession.Close();
            var errors = new List<string>();
            m_Base = ModPackage.OpenFolder(ModPaths.BasePackagesFolder, errors).Where(p => p.Manifest.IsCore).ToList();
            Assert.That(m_Base.Any(p => p.Id == "core.rules"), Is.True, "the game's own packages are there: " + string.Join("; ", errors));
        }

        [TearDown]
        public void TearDown()
        {
            CheckedTrustedPlugin.Disarm();
            LogAssert.ignoreFailingMessages = m_IgnoreFailing;
            m_Base.ForEach(p => p.Dispose());
            MapSession.Close();
        }

        static ModPackage Plugin(string id, string lua) =>
            ModPackage.FromMemory($"id = \"{id}\"\nversion = \"1.0.0\"\nkind = [\"lua\"]\nplugins = [\"plugins/p.lua\"]\n",
                new Dictionary<string, string> { ["plugins/p.lua"] = lua });

        [Test]
        [Category(TestCategories.Slow)]
        public void ASoundPackageRunsCleanAndNothingIsLeftLoaded()
        {
            ModPackage p = Plugin("a.sound", "return { on_new_day = function(date) game.log('day ' .. date.day) end }");
            var log = new List<string>();
            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, log);
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
            Assert.That(log.Any(l => l.StartsWith("simulation: " + Ticks + " ticks")), Is.True, string.Join("\n", log));
            Assert.That(log.Any(l => l.Contains("a.sound")), Is.True, "the package was in the load order");
            Assert.That(MapSession.HasMap, Is.False, "its map is closed");
            Assert.That(Plugins.Loaded, Is.Empty, "its plugins are unloaded");
            Assert.That(Rules.Current, Is.Null, "no ruleset stays in force");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void AHookThatFailsAtMidnightFailsTheCheck()
        {
            // Declared fine, loads fine (ModVerification passes it): it only breaks when a day starts.
            ModPackage p = Plugin("a.midnight", "return { on_new_day = function(date) error('broken at midnight') end }");
            Assert.That(ModVerification.Verify(p, null).Passed, Is.True, "the static check cannot see it");
            // PluginHookSystem logs the failing hook as an error (as in a game); the check reads it from there.
            LogAssert.Expect(LogType.Error, new Regex("broken at midnight"));
            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, new List<string>());
            Assert.That(failures.Any(f => f.Contains("broken at midnight")), Is.True, string.Join("\n", failures));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void HooksThatFailAtANewMonthOrYearFailTheCheck()
        {
            // The run crosses a new year (#592), so the month and year hooks are reached too.
            ModPackage p = Plugin("a.newyear",
                "return { on_new_month = function(date) error('broken at a new month') end, on_new_year = function(date) error('broken at a new year') end }");
            LogAssert.Expect(LogType.Error, new Regex("broken at a new"));
            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, new List<string>());
            Assert.That(failures.Any(f => f.Contains("broken at a new month")), Is.True, string.Join("\n", failures));
            Assert.That(failures.Any(f => f.Contains("broken at a new year")), Is.True, string.Join("\n", failures));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void APluginThatFailsToLoadFailsTheCheck()
        {
            ModPackage p = Plugin("a.loadfail", "return { on_load = function() error('cannot start') end }");
            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, new List<string>());
            Assert.That(failures.Any(f => f.Contains("cannot start")), Is.True, string.Join("\n", failures));
        }

        /// <summary>A package with C# code whose "assembly" is new bytes each time; <see cref="LoadThisAssembly"/> stands in for loading it.</summary>
        static ModPackage CSharpPackage(string id) => ModPackage.FromMemoryBinary(
            $"id = \"{id}\"\nversion = \"1.0.0\"\nkind = [\"csharp\"]\nassemblies = [\"bin/Checked.dll\"]\n",
            new Dictionary<string, byte[]> { ["bin/Checked.dll"] = Encoding.ASCII.GetBytes("MZ checked plugin " + Guid.NewGuid()) });

        static Assembly LoadThisAssembly(byte[] bytes) => typeof(CheckedTrustedPlugin).Assembly;

        [Test]
        [Category(TestCategories.Slow)]
        public void ACSharpPluginRunsWhenAskedAndItsFailuresCount()
        {
            Assume.That(TrustedPlugins.Supported, "this build (IL2CPP) cannot load C# plugins");
            CheckedTrustedPlugin.Armed = true;
            CheckedTrustedPlugin.AddFailingSystem = true;
            using ModPackage p = CSharpPackage("a.csharp");
            var log = new List<string>();
            LogAssert.ignoreFailingMessages = true; // the failing system logs its exception on every tick it runs

            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, log, runCSharp: true, loadAssembly: LoadThisAssembly);

            Assert.That(CheckedTrustedPlugin.Loads, Is.EqualTo(1), "its OnLoad ran once, in the run with the package only");
            Assert.That(failures.Any(f => f.Contains("a C# plugin's system broke")), Is.True, string.Join("\n",failures));
            Assert.That(log.Any(l => l.Contains("C# code run")), Is.True, string.Join("\n",log));
            Assert.That(TrustedPlugins.Loaded, Is.Empty, "unloaded afterwards");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void ACSharpPluginThatFailsToStartFailsTheCheck()
        {
            Assume.That(TrustedPlugins.Supported, "this build (IL2CPP) cannot load C# plugins");
            CheckedTrustedPlugin.Armed = true;
            CheckedTrustedPlugin.FailOnLoad = "cannot start the C# plugin";
            using ModPackage p = CSharpPackage("a.csharpfail");

            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, new List<string>(), runCSharp: true, loadAssembly: LoadThisAssembly);

            Assert.That(failures.Any(f => f.Contains("cannot start the C# plugin")), Is.True, string.Join("\n",failures));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void UnsignedCSharpIsNotRunUnasked()
        {
            CheckedTrustedPlugin.Armed = true;
            CheckedTrustedPlugin.FailOnLoad = "must not run";
            using ModPackage p = CSharpPackage("a.unsigned");
            var log = new List<string>();

            List<string> failures = PackageSimulationCheck.Run(p, m_Base, Ticks, log, loadAssembly: LoadThisAssembly);

            Assert.That(CheckedTrustedPlugin.Loads, Is.Zero, "a repository's maintainer never runs C# unasked");
            Assert.That(failures.Any(f => f.Contains("must not run")), Is.False);
            Assert.That(log.Any(l => l.Contains("C# code not run")), Is.True, string.Join("\n",log));
        }

        [Test]
        public void ItNeedsItsDependenciesAndNoOpenMap()
        {
            ModPackage needs = ModPackage.FromMemory("id = \"a.needs\"\nversion = \"1.0.0\"\n[dependencies]\n\"a.missing\" = \">=1.0\"\n");
            Assert.That(PackageSimulationCheck.Run(needs, m_Base, Ticks, new List<string>()).Any(f => f.Contains("a.missing")), Is.True);

            MapSession.Open(new TerrainMap(MapDefinition.Create(256f, 256f, 8f), new FlatHeightSource(0f)), "Someone's city");
            List<string> refused = PackageSimulationCheck.Run(Plugin("a.sound", "return {}"), m_Base, Ticks, new List<string>());
            Assert.That(refused.Count, Is.EqualTo(1));
            Assert.That(MapSession.Name, Is.EqualTo("Someone's city"), "an open map is left alone");
        }
    }
}
