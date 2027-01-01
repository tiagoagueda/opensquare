using System.Collections.Generic;
using System.IO;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>What the freight terminal tests (#1363) share: the shipped files as data, the base game's goods, and terminals in one line.</summary>
    static class FreightFixtures
    {
        static GoodsCatalog s_Goods;

        /// <summary>The base game's goods and industries, from core.economy.</summary>
        public static GoodsCatalog Goods => s_Goods ??= ReadGoods();

        /// <summary>The same, read anew: for who adds its goods to another catalogue, which numbers them again.</summary>
        public static GoodsCatalog ReadGoods()
        {
            var catalog = new GoodsCatalog();
            GoodsContentReader.Read(catalog, Plain(Run(Path.Combine(Packages, "core.economy", "economy", "goods.lua")), "goods.lua"), "goods.lua");
            return catalog;
        }

        public static GoodDef Good(string id) => Goods.Good(id) ?? throw new AssertionException($"no good '{id}'");

        /// <summary>A good that is not in the base game.</summary>
        public static GoodDef Made(string id, CargoClass cargo, UnClass un = UnClass.None, bool boxed = false) =>
            new GoodDef { Id = id, Name = id, Cargo = cargo, UnClass = un, Containerised = boxed, WorldPriceCents = 1_000 };

        /// <summary>One table of the shipped default ruleset (the others may hold functions).</summary>
        public static IDictionary<string, object> DefaultRules(string key)
        {
            Assert.That(Run(Path.Combine(Packages, "core.rules", "rulesets", "default.lua")).TryRead(out LuaTable root), Is.True);
            return Plain(root[key], key);
        }

        /// <summary>A Lua table written in a test, as plain data.</summary>
        public static IDictionary<string, object> LuaText(string table) =>
            Plain(LuaState.Create().DoStringAsync("return " + table, "test").AsTask().GetAwaiter().GetResult()[0], "test");

        static LuaValue Run(string path)
        {
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            state.OpenStringLibrary();
            state.OpenTableLibrary();
            state.OpenMathLibrary();
            return state.DoStringAsync(File.ReadAllText(path), Path.GetFileName(path)).AsTask().GetAwaiter().GetResult()[0];
        }

        static IDictionary<string, object> Plain(LuaValue value, string where)
        {
            var table = LuaData.ToTree(value, where) as IDictionary<string, object>;
            Assert.That(table, Is.Not.Null, $"{where} is no table");
            return table;
        }

        public static string Packages
        {
            get
            {
                foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
                {
                    for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                    {
                        string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                        if (Directory.Exists(candidate)) return candidate;
                    }
                }

                Assert.Fail("Assets/StreamingAssets/Packages not found");
                return null;
            }
        }

        // ---- terminals -----------------------------------------------------------------

        /// <summary>A connected terminal with a gate and one loading track.</summary>
        public static TerminalModel Terminal(long key, MapPoint gate, float track, params TerminalPlace[] places)
        {
            var t = new TerminalModel { Key = key, Number = (int)key, Gate = gate, GateLanes = 1, Connected = true, RampConnected = true };
            t.Tracks.Add(new TerminalTrack { Role = FreightTrackRole.Loading, Length = track, HasPlace = true });
            t.Places.AddRange(places);
            return t;
        }

        public static TerminalPlace Place(LoadingPlaceKind kind, int positions = 1, PlaceFlags flags = PlaceFlags.None, TankProduct product = TankProduct.None) =>
            new TerminalPlace { Kind = kind, Positions = positions, Flags = flags, Product = product };

        public static TerminalStore Store(FreightStorageKind kind, long tonnes, PlaceFlags flags = PlaceFlags.None, TankProduct product = TankProduct.None) =>
            new TerminalStore { Kind = kind, CapKg = tonnes * 1_000, Flags = flags, Product = product };

        /// <summary>The game's own rules, with every kind of place and store and every flag switched on.</summary>
        public static FreightPlaceRules AllKinds()
        {
            FreightPlaceRules rules = FreightPlaceRules.Default();
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn) rules.Of(kind).Enabled = true;
            foreach (FreightStorageKind kind in FreightPlaceRules.Stores) rules.Of(kind).Enabled = true;
            rules.EnabledFlags = (PlaceFlags)255;
            return rules;
        }

        /// <summary>The game's own rules again, for tests that change them.</summary>
        public static void ResetRules()
        {
            FreightTrackRules.Set(null);
            FreightPlaceRules.Set(null);
            FreightPartCosts.Set(null);
        }
    }
}
