using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Core.Utilities;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Lua's <c>{}</c> is read as an empty list wherever a content file wants a
    /// list (#2102), and every shipped services file is read by the game's own
    /// reader.
    /// </summary>
    public class EmptyListContentTests
    {
        [Test]
        public void ServicesReadAnEmptyTableAsAnEmptyList()
        {
            var registry = new ServiceRegistry();
            ServiceContentReader.Read(registry, FreightFixtures.LuaText("{ categories = { { id = 'a' } } }"), "first.lua");
            ServiceContentReader.Read(registry, FreightFixtures.LuaText(
                "{ categories = {}, services = { { id = 'a.b', category = 'a', assets = {}, warning = { senses = {}, sirens = 500 } } } }"), "t.lua");
            Assert.That(registry.Find("a.b"), Is.Not.Null);
            Assert.That(registry.Find("a.b").AssetIds, Is.Empty);

            ServiceContentReader.Read(new ServiceRegistry(), FreightFixtures.LuaText("{ services = {} }"), "t.lua");
            Assert.Throws<ServiceContentReader.ContentException>(() =>
                ServiceContentReader.Read(new ServiceRegistry(), FreightFixtures.LuaText("{ categories = { id = 'a' } }"), "t.lua"));
        }

        [Test]
        public void GoodsAndFiscalProfilesReadAnEmptyTableAsAnEmptyList()
        {
            GoodsContentReader.Read(new GoodsCatalog(), FreightFixtures.LuaText("{ goods = {}, industries = {} }"), "t.lua");
            Assert.That(GoodsContentReader.ReadFiscal(new Dictionary<string, object>(), "t.lua"), Is.Empty);
            Assert.Throws<GoodsContentReader.ContentException>(() =>
                GoodsContentReader.Read(new GoodsCatalog(), FreightFixtures.LuaText("{ goods = { id = 'a' } }"), "t.lua"));
        }

        [Test]
        public void UtilitiesReadAnEmptyTableAsAnEmptyList()
        {
            UtilityContentReader.Read(new UtilityTypeSet(), FreightFixtures.LuaText("{ lines = {}, facilities = {}, galleries = {} }"), "t.lua");
            Assert.Throws<UtilityContentReader.ContentException>(() =>
                UtilityContentReader.Read(new UtilityTypeSet(), FreightFixtures.LuaText("{ lines = { id = 'a' } }"), "t.lua"));
        }

        [Test]
        public void GovernanceReadsAnEmptyTableAsAnEmptyList()
        {
            var table = new DataTable(FreightFixtures.LuaText("{ none = {}, named = { id = 'a' } }").ToDictionary(p => p.Key, p => p.Value), "t.lua");
            Assert.That(table.List("none"), Is.Empty);
            Assert.That(table.Strings("none"), Is.Empty);
            Assert.Throws<GovernanceException>(() => table.List("named"));
        }

        [Test]
        public void EveryShippedServicesFileIsReadByTheGamesReader()
        {
            List<string> files = Directory.GetDirectories(FreightFixtures.Packages)
                .Select(p => Path.Combine(p, "services"))
                .Where(Directory.Exists)
                .SelectMany(p => Directory.GetFiles(p, "*.lua"))
                // One registry, as in a game: core.europe-services first, whose categories the other packs use.
                .OrderByDescending(p => p.Replace('\\', '/').Contains("/core.europe-services/"))
                .ThenBy(p => p, StringComparer.Ordinal)
                .ToList();
            Assert.That(files, Is.Not.Empty);

            var registry = new ServiceRegistry();
            var errors = new List<string>();
            foreach (string file in files)
            {
                try
                {
                    LuaState state = LuaState.Create();
                    state.OpenBasicLibrary();
                    state.OpenStringLibrary();
                    state.OpenTableLibrary();
                    state.OpenMathLibrary();
                    LuaValue returned = state.DoStringAsync(File.ReadAllText(file), Path.GetFileName(file)).AsTask().GetAwaiter().GetResult()[0];
                    var root = LuaData.ToTree(returned, file) as IDictionary<string, object>;
                    ServiceContentReader.Read(registry, root, file);
                }
                catch (ServiceContentReader.ContentException e)
                {
                    errors.Add(e.Message);
                }
            }

            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }
    }
}
