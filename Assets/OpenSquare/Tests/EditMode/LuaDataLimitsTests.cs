using System.Collections.Generic;
using System.Diagnostics;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Turning a returned Lua table into .NET data happens after the script,
    /// outside its budget, so it has its own (#1064): a table shared at every
    /// level must not be copied 2^levels times. Needs only the interpreter,
    /// so it runs in Unity and in plain .NET.
    /// </summary>
    public class LuaDataLimitsTests
    {
        static LuaValue Run(string source)
        {
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            state.OpenStringLibrary();
            state.OpenTableLibrary();
            return state.DoStringAsync(source, "chunk").AsTask().GetAwaiter().GetResult()[0];
        }

        const string Doubled = "local t = { x = 1 } for i = 1, 31 do t = { a = t, b = t } end return t";

        [Test]
        public void AGovernanceTableSharedAtEveryLevelIsRefused()
        {
            // F25: about 130 instructions in Lua, 2^32 tables for the converter.
            LuaTable table = Run(Doubled).Read<LuaTable>();
            var watch = Stopwatch.StartNew();
            var e = Assert.Throws<GovernanceException>(() => LuaData.ToTable(table, "a.mod: governance/x.lua"));
            Assert.That(e.Message, Does.Contain("a.mod: governance/x.lua").And.Contain(LuaData.MaxValues.ToString()));
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(5_000));
        }

        [Test]
        public void AContentTableSharedAtEveryLevelIsRefused()
        {
            // F54: a goods, service or utility file returning { goods = t }.
            LuaValue value = Run("local t = {} for i = 1, 30 do t = { a = t, b = t } end return { goods = t }");
            var watch = Stopwatch.StartNew();
            var e = Assert.Throws<ScriptException>(() => LuaData.ToTree(value, "a.mod: economy/goods.lua"));
            Assert.That(e.Message, Does.Contain("a.mod: economy/goods.lua").And.Contain(LuaData.MaxValues.ToString()));
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(5_000));
        }

        [Test]
        public void ATableUsedInAFewPlacesStillReads()
        {
            // An honest file may reuse a table: each place gets its own copy.
            LuaValue value = Run("local d = { cost = 5, tags = { 'a', 'b' } } return { one = d, two = d, list = { d, d, d } }");
            var root = (IDictionary<string, object>)LuaData.ToTree(value, "shared");
            Assert.That(((IDictionary<string, object>)root["two"])["cost"], Is.EqualTo(5.0));
            Assert.That(((IList<object>)root["list"]).Count, Is.EqualTo(3));
            DataTable t = LuaData.ToTable(Run("local d = { cost = 5 } return { one = d, two = d }").Read<LuaTable>(), "shared");
            Assert.That(t.Keys, Has.Member("two"));
        }

        [Test]
        public void ALimitCountsEveryValue()
        {
            LuaValue value = Run("local t = {} for i = 1, 50 do t[i] = i end return t");
            Assert.That(((IList<object>)LuaData.ToTree(value, "list", 51)).Count, Is.EqualTo(50), "the table and its fifty numbers");
            Assert.Throws<ScriptException>(() => LuaData.ToTree(value, "list", 50));
        }

        [Test]
        public void MessagesCutLongKeysShort()
        {
            LuaTable table = Run("local k = string.rep('k', 100000) return { [k] = { [k] = print } }").Read<LuaTable>();
            var e = Assert.Throws<GovernanceException>(() => LuaData.ToTable(table, "long"));
            Assert.That(e.Message.Length, Is.LessThan(400), "a key in a message is at most 64 characters");
            Assert.That(e.Message, Does.Contain("function"));
        }
    }
}
