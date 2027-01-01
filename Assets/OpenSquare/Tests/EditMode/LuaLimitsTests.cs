using System.Collections.Generic;
using System.Diagnostics;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What one entry into Lua may use (issues #510, #511, #512, #513):
    /// the instruction budget that pcall and coroutines cannot get around,
    /// the wall-clock watchdog, the budgeted built-ins (string.rep, format,
    /// table.concat and the pattern functions on <see cref="LuaPattern"/>),
    /// allowances per tick and sortedpairs' order. Needs only the
    /// interpreter, so it runs in Unity and in plain .NET.
    /// </summary>
    public class LuaLimitsTests
    {
        sealed class Vm
        {
            public readonly LuaState State;

            // No watchdog: a slow machine must not fail a test that is not about time (#1685); those that are set their own limit.
            public readonly LuaBudget Budget = new LuaBudget { WallClockMs = 0 };

            readonly bool m_Safe;

            public Vm(bool safe = true)
            {
                m_Safe = safe;
                State = LuaState.Create();
                State.OpenBasicLibrary();
                State.OpenStringLibrary();
                State.OpenTableLibrary();
                State.OpenMathLibrary();
                State.OpenCoroutineLibrary();
                if (safe)
                {
                    // As LuaSandbox does: the budgeted built-ins, then the probe after each '..'.
                    LuaSafeLibrary.Install(State.Environment, Budget);
                    LuaConcatGuard.Install(State, State.Environment["string"].Read<LuaTable>(), Budget);
                }

                Budget.Attach(State);
            }

            public LuaValue[] Run(string source, long limit = long.MaxValue) =>
                Budget.Run("test", "chunk", ct => m_Safe
                    ? LuaConcatGuard.DoStringAsync(State, source, "chunk", ct)
                    : State.DoStringAsync(source, "chunk", ct), limit);

            public string Show(string source) => string.Join("|", System.Array.ConvertAll(Run(source), v => v.ToString()));
        }

        static ScriptException Stopped(Vm lua, string source, LuaStop why)
        {
            var watch = Stopwatch.StartNew();
            var e = Assert.Throws<ScriptException>(() => lua.Run(source));
            Assert.That(e.Stop, Is.EqualTo(why), e.Message);
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(20_000), "stopped in good time");
            return e;
        }

        // ---- #510: pcall, xpcall and coroutines cannot keep a script going ----

        [TestCase("while true do end")]
        [TestCase("while true do pcall(function() while true do end end) end")]
        [TestCase("while true do xpcall(function() while true do end end, function(m) return m end) end")]
        [TestCase("while true do coroutine.resume(coroutine.create(function() while true do end end)) end")]
        [TestCase("local co = coroutine.wrap(function() while true do end end) co()")]
        [TestCase("local co = coroutine.create(function() while true do coroutine.yield() end end) while true do coroutine.resume(co) end")]
        [TestCase("while true do pcall(coroutine.wrap(function() while true do end end)) end")]
        public void RunawayLoopsStopWhateverCatchesTheError(string source)
        {
            var lua = new Vm();
            lua.Budget.InstructionBudget = 200_000;
            lua.Budget.WallClockMs = 0; // the instruction count alone must stop it
            ScriptException e = Stopped(lua, source, LuaStop.Instructions);
            Assert.That(e.Message, Does.Contain("200000 instructions"));
            Assert.That(lua.Show("x = (x or 0) + 1 return 1 + 1, pcall(error, 'e')"), Is.EqualTo("2|false|e"), "the state works afterwards");
        }

        [Test]
        public void TheWatchdogStopsWhatTheCountsMiss()
        {
            var lua = new Vm();
            lua.Budget.InstructionBudget = int.MaxValue;
            lua.Budget.WallClockMs = 50;
            ScriptException e = Stopped(lua, "while true do pcall(function() while true do end end) end", LuaStop.WallClock);
            Assert.That(e.Message, Does.Contain("50 ms"));
        }

        [Test]
        public void AnEntryMayBeGivenLessThanItsBudget()
        {
            var lua = new Vm();
            var e = Assert.Throws<ScriptException>(() => lua.Run("for i = 1, 1e6 do end", 20_000));
            Assert.That(e.Stop, Is.EqualTo(LuaStop.Instructions));
            Assert.That(e.Message, Does.Contain("had left"));
            Assert.That(lua.Budget.LastUsed, Is.LessThanOrEqualTo(20_000));

            lua.Run("return 1");
            Assert.That(lua.Budget.LastUsed, Is.EqualTo(LuaBudget.EntryCost), "a tiny entry still costs something");
            lua.Run("for i = 1, 100000 do end");
            Assert.That(lua.Budget.LastUsed, Is.GreaterThan(100_000));
        }

        [Test]
        public void AllowancesRenewEachPeriod()
        {
            long tick = 1;
            var a = new LuaAllowance(1000, () => tick);
            Assert.That(a.Left, Is.EqualTo(1000));
            a.Spend(600);
            a.Spend(600);
            Assert.That(a.Left, Is.EqualTo(0), "never below nothing");
            tick = 2;
            Assert.That(a.Left, Is.EqualTo(1000), "a new tick, a new allowance");
        }

        // ---- #511: built-ins are budgeted ----

        [TestCase("return string.find(string.rep('a', 40), string.rep('a*', 40) .. 'b')")]
        [TestCase("return pcall(string.find, string.rep('a', 40), string.rep('a*', 40) .. 'b')")]
        [TestCase("return string.match(string.rep('a', 30), string.rep('a-', 30) .. 'b')")]
        [TestCase("return string.gsub(string.rep('a', 30), string.rep('a*', 30) .. 'b', 'x')")]
        [TestCase("for w in string.gmatch(string.rep('a', 30), string.rep('a*', 30) .. 'b') do end")]
        public void PatternBacktrackingIsBudgeted(string source)
        {
            var lua = new Vm();
            lua.Budget.WallClockMs = 0;
            Stopped(lua, source, LuaStop.Instructions);
        }

        // #1048: a '[...]' set as long as the subject was read for every position at no charge.
        const string LongSet = "local s = string.rep('b', 2^20) local p = '[' .. string.rep('a', 2^20 - 4) .. ']' "; // room for '%f' or one more item

        [TestCase(LongSet + "return string.find(s, p)")]
        [TestCase(LongSet + "return string.match(s, p .. 'x')")]
        [TestCase(LongSet + "return string.gsub(s, p, '')")]
        [TestCase(LongSet + "return string.find(s, '%f' .. p)")]
        [TestCase(LongSet + "for i = 1, 4 do pcall(string.find, s, p) end")]
        public void LongBracketSetsAreBudgeted(string source)
        {
            var lua = new Vm();
            lua.Budget.WallClockMs = 0; // the step count alone must stop it
            Stopped(lua, source, LuaStop.Instructions);
        }

        [Test]
        public void TheWatchdogStopsALongMatch()
        {
            var lua = new Vm();
            lua.Budget.InstructionBudget = int.MaxValue;
            lua.Budget.WallClockMs = 50;
            ScriptException e = Stopped(lua, LongSet + "return string.find(s, p)", LuaStop.WallClock);
            Assert.That(e.Message, Does.Contain("50 ms"));
        }

        [Test]
        public void BracketSetsStillMatch()
        {
            var lua = new Vm();
            Assert.That(lua.Show("return string.find('hello_world 42', '[%w_]+')"), Is.EqualTo("1|11"));
            Assert.That(lua.Show("return string.match('key = value', '^([^=%s]+)%s*=%s*(.-)$')"), Is.EqualTo("key|value"));
            Assert.That(lua.Show("return string.find('a]b', '[]]')"), Is.EqualTo("2|2"));
            Assert.That(lua.Show("return string.gsub('THE (quick) fox', '%f[%a]%a+', 'w')"), Is.EqualTo("w (w) w|3"));
        }

        [TestCase("return string.rep('x', 2^30)", "rep")]
        [TestCase("return ('ab'):rep(2^20)", "rep")]
        [TestCase("return string.rep('x', 2^19, string.rep('y', 4))", "rep")]
        [TestCase("local t = {} for i = 1, 300 do t[i] = string.rep('x', 4000) end return table.concat(t)", "concat")]
        [TestCase("local t = {} for i = 1, 3 do t[i] = 'x' end return table.concat(t, string.rep(',', 600000))", "concat")]
        [TestCase("return string.gsub(string.rep('x', 400000), 'x', 'xxxx')", "gsub")]
        [TestCase("return string.format('%s%s', string.rep('x', 400000), string.rep('x', 400000))", "format")]
        public void HugeStringsAreRefused(string source, string function)
        {
            var lua = new Vm();
            var e = Assert.Throws<ScriptException>(() => lua.Run(source));
            Assert.That(e.Stop, Is.EqualTo(LuaStop.None), "refused before the work, as an ordinary error");
            Assert.That(e.Message, Does.Contain(function).And.Contain("at most"));
        }

        [Test]
        public void ManyLargeStringsRunOutOfCharacters()
        {
            var lua = new Vm();
            lua.Budget.WallClockMs = 0;
            Stopped(lua, "for i = 1, 100 do local s = string.rep('x', 500000) end", LuaStop.Characters);
        }

        [Test]
        public void TheBudgetedFunctionsAnswerAsTheInterpretersOwn()
        {
            string[] cases =
            {
                "return string.find('hello world', 'o w')",
                "return string.find('hello', 'l+')",
                "return string.find('hello', 'l', 1, true)",
                "return string.find('a.b', '.', 1, true)",
                "return string.find('abc', '', 10)",
                "return string.find('abc', '', 4)",
                "return string.find('aaa', 'a', -10)",
                "return string.find('aaa', 'a', -1)",
                "return string.find('THE (quick) fox', '%((%a+)%)')",
                "return string.find('key = value', '(%w+)%s*=%s*(%w+)')",
                "return string.find('abc', '^b')",
                "return string.find('abc', '^a')",
                "return string.find('abc', 'c$')",
                "return string.find('a$c', '$c')",
                "return string.find('[x]', '[]]')",
                "return string.find('a-b', '[%-]')",
                "return string.find('f(a(b)c)', '%b()')",
                "return string.find('THE end', '%f[%a]%a+', 2)",
                "return string.find('x', '[^%a]')",
                "return string.find('12ab', '[a-z]+')",
                "return string.match('key=val', '(%w+)=(%w+)')",
                "return string.match('  trim me  ', '^%s*(.-)%s*$')",
                "return string.match('hello', '()ll()')",
                "return string.match('abab', '(ab)%1')",
                "return string.match('2026-11-28', '(%d+)-(%d+)-(%d+)')",
                "return string.match('nothing', 'x')",
                "return string.match('abc', '.-b')",
                "return string.match('abc', 'a?b')",
                "return string.match('bc', 'a?b')",
                "return string.match('x = 1.5e3', '[+-]?%d+%.?%d*[eE]?%d*')",
                "return string.match('tab\\there', '%c')",
                "return string.match('_x', '%w')",
                "return string.match('A1!', '%p')",
                "return string.match('ff', '%x+')",
                "return string.match('ab', '%u')",
                "return string.match('ab', '%U+')",
                "return string.gsub('hello world', 'o', '0')",
                "return string.gsub('hello world', 'o', '0', 1)",
                "return string.gsub('hello world', '(o)', '[%1]')",
                "return string.gsub('abc', '%w', '%0%0')",
                "return string.gsub('abc', '', '-')",
                "return string.gsub('abc', '^', '>')",
                "return string.gsub('hello world', '%w+', { hello = 'HI' })",
                "return string.gsub('hello world', '%w+', function(w) return w:upper() end)",
                "return string.gsub('hello', 'l', function() return nil end)",
                "return string.gsub('a1b2', '%d', function(d) return d * 2 end)",
                "return string.gsub('abc', '()', '%1')",
                "return string.gsub('100%', '%%', ' percent')",
                "local t = {} for k, v in string.gmatch('a=1, b=2', '(%w+)=(%w+)') do t[#t + 1] = k .. v end return table.concat(t, ',')",
                "local t = {} for w in string.gmatch('one two  three', '%a+') do t[#t + 1] = w end return table.concat(t, '/')",
                "local n = 0 for w in string.gmatch('abc', '') do n = n + 1 end return n",
                "local n = 0 for w in string.gmatch('^a ^a', '^a') do n = n + 1 end return n",
                "return string.rep('ab', 3, ',')",
                "return string.rep('ab', 0)",
                "return string.rep('ab', -1)",
                "return table.concat({ 1, 2, 'x' }, '-')",
                "return table.concat({ 'a', 'b', 'c' }, ',', 2)",
                "return table.concat({ 'a', 'b', 'c' }, ',', 2, 3)",
                "return table.concat({})",
                "return string.format('%5.1f|%d|%s|%x', 3.14159, 42, 'hi', 255)",
                "return pcall(string.find, 'a', '%')",
                "return pcall(string.find, 'a', '[a')",
                "return pcall(string.gsub, 'abc', 'b', '%2')",
                "return pcall(string.find, 'a', '(a')",
                "return pcall(string.rep)",
                "return pcall(table.concat, { 1, {}, 3 })",
            };

            var own = new Vm(safe: false);
            var safe = new Vm();
            foreach (string c in cases)
            {
                string expected = Outcome(own, c), actual = Outcome(safe, c);
                if (expected.StartsWith("false|") && actual.StartsWith("false|"))
                {
                    continue; // both refuse; the wording may differ
                }

                Assert.That(actual, Is.EqualTo(expected), c);
            }
        }

        static string Outcome(Vm lua, string source)
        {
            try
            {
                return lua.Show(source);
            }
            catch (ScriptException)
            {
                return "error";
            }
        }

        [Test]
        public void ClassesAreAsciiOnEveryMachine()
        {
            var lua = new Vm();
            Assert.That(lua.Show("return string.find('é', '%a')"), Is.EqualTo("nil"), "as in the C locale");
            Assert.That(lua.Show("return string.find('aé', '%a+')"), Is.EqualTo("1|1"));
            Assert.That(lua.Show("return string.find('é', 'é')"), Is.EqualTo("1|1"), "a literal still matches");
        }

        // ---- #511: strings built with '..' are bounded too ----

        [TestCase("local s = 'x' for i = 1, 40 do s = s .. s end return #s")]
        [TestCase("s = 'x' for i = 1, 40 do s = s .. s end return #s")]
        [TestCase("local t = { 'x' } for i = 1, 40 do t[1] = t[1] .. t[1] end return #t[1]")]
        [TestCase("local function twice(s) return s .. s end local s = 'x' for i = 1, 40 do s = twice(s) end return #s")]
        [TestCase("local s = 'x' s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s s = s..s return #s")]
        [TestCase("local s = string.rep('x', 600000) return #(s .. 'a' .. s)")]
        public void ConcatenationIsBounded(string source)
        {
            var lua = new Vm();
            var watch = Stopwatch.StartNew();
            var e = Assert.Throws<ScriptException>(() => lua.Run(source));
            Assert.That(e.Message, Does.Contain("'..'").And.Contain("at most"));
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(10_000));
        }

        [Test]
        public void ALoopOfCaughtConcatenationsStillStops()
        {
            var lua = new Vm();
            lua.Budget.WallClockMs = 0;
            Stopped(lua, "while true do pcall(function() local s = 'x' for i = 1, 40 do s = s .. s end end) end", LuaStop.Instructions);
        }

        [Test]
        public void ProbedCodeRunsAsBefore()
        {
            string[] cases =
            {
                "local s = '' for i = 1, 100 do s = s .. i end return #s, s:sub(1, 12)",
                "local t = {} for i = 1, 10 do if i % 2 == 0 then t[#t + 1] = 'a' .. i else t[#t + 1] = i .. 'b' end end return table.concat(t, ',')",
                "local function f(...) local a, b = ... return a .. '-' .. b, select('#', ...) end return f('x', 'y', 'z')",
                "local n = 0 while true do n = n + 1 local s = 'n' .. n if n > 5 then break end end return n",
                "local out = '' for k, v in ipairs({ 'a', 'b', 'c' }) do out = out .. k .. v end return out",
                "local i = 0 repeat i = i + 1 local x = i .. '' until #x > 1 return i",
                "local function mk(p) return function(s) return p .. s end end return mk('pre')('fix'), mk('a')('b')",
                "local ok, err = pcall(function() return nil .. 'x' end) return ok, (err:find('concatenate') ~= nil)",
                "local mt = { __concat = function(a, b) return 'meta' end } local t = setmetatable({}, mt) return t .. 'x', 'x' .. t",
                "return ('abc'):upper(), ('abc'):len(), ('x'):rep(3), #('a' .. 'b' .. 'c' .. 'd')",
                "return 1 .. 2, 1.5 .. ''",
                "local co = coroutine.wrap(function(a) local b = coroutine.yield(a .. '1') return b .. '2' end) return co('x'), co('y')",
            };

            var own = new Vm(safe: false);
            var safe = new Vm();
            foreach (string c in cases)
            {
                Assert.That(Outcome(safe, c), Is.EqualTo(Outcome(own, c)), c);
            }
        }

        [Test]
        public void TheStringMetatableIsHidden()
        {
            var lua = new Vm();
            Assert.That(lua.Show("return getmetatable('')"), Is.EqualTo("false"), "so the probe cannot be undone");
        }

        // ---- #511: what a state holds is estimated, the same way every time ----

        [Test]
        public void MemoryEstimatesGrowWithWhatTheStateHolds()
        {
            var lua = new Vm();
            long empty = LuaMemory.Estimate(lua.State);
            Assert.That(empty, Is.LessThan(1 << 20), "the libraries alone are small");

            for (int i = 0; i < 5; i++) lua.Run("big = big or {} local n = #big for i = 1, 200000 do big[n + i] = i end");
            long full = LuaMemory.Estimate(lua.State);
            Assert.That(full, Is.GreaterThan(30L << 20), "a million slots");
            Assert.That(LuaMemory.Estimate(lua.State), Is.EqualTo(full), "the same state, the same estimate");
            Assert.That(LuaMemory.Estimate(lua.State, 1 << 20), Is.GreaterThan(1 << 20).And.LessThan(full), "stops past the cap");

            lua.Run("local keep = {} for i = 1, 1000 do keep[i] = string.rep('y', 100) end shared = { keep, keep, keep }");
            long shared = LuaMemory.Estimate(lua.State) - full;
            Assert.That(shared, Is.LessThan(1000L * 300), "a table held three times counts once");
            lua.Run("local up = {} for i = 1, 100000 do up[i] = i end function holder() return up end");
            Assert.That(LuaMemory.Estimate(lua.State) - full - shared, Is.GreaterThan(3_000_000), "upvalues count");
        }

        // ---- #1064: host work and short coroutines are charged too ----

        [Test]
        public void ShortCoroutinesAreCounted()
        {
            // F32: every body ends before the hook would fire in its own coroutine.
            var lua = new Vm();
            lua.Budget.InstructionBudget = 200_000;
            lua.Budget.WallClockMs = 0; // the count alone must stop it
            Stopped(lua, @"
                local function leaf() for i = 1, 300 do end end
                local function n1() for i = 1, 140 do coroutine.wrap(leaf)() end end
                local function n2() for i = 1, 140 do coroutine.wrap(n1)() end end
                local function n3() for i = 1, 140 do coroutine.wrap(n2)() end end
                coroutine.wrap(n3)()", LuaStop.Instructions);
            Stopped(lua, "for i = 1, 1e9 do coroutine.resume(coroutine.create(function() end)) end", LuaStop.Instructions);
        }

        [Test]
        public void SortedPairsChargesItsSort()
        {
            // F43: a big table sorted again and again, a few instructions a call.
            var lua = new Vm();
            lua.Budget.WallClockMs = 0;
            Stopped(lua, "local big = {} for i = 1, 200000 do big[i] = i end for i = 1, 100000 do sortedpairs(big) end", LuaStop.Instructions);
        }

        [TestCase("local s = string.rep('x', 2^20) local t = {} for i = 1, 1000000 do t[i] = s:sub(2) end")]
        [TestCase("local s = string.rep('x', 2^20) for i = 1, 1000000 do local u = s:upper() end")]
        [TestCase("local s = string.rep('x', 2^20) for i = 1, 1000000 do local u = s:reverse() end")]
        [TestCase("local s = string.rep('x', 2^16) local t = {} for i = 1, 1000000 do t[i] = { s:byte(1, -1) } end")]
        [TestCase("local big = {} for i = 1, 100000 do big[i] = i end local t = {} for i = 1, 1000000 do t[i] = { table.unpack(big) } end")]
        [TestCase("local big = {} for i = 1, 100000 do big[i] = i end for i = 1, 1000000 do table.insert(big, 1, i) table.remove(big, 1) end")]
        [TestCase("local big = {} for i = 1, 100000 do big[i] = -i end for i = 1, 1000000 do table.sort(big) end")]
        public void TheInterpretersOwnCopiesAreCharged(string source)
        {
            // F51: each call copies a megabyte for a few instructions.
            var lua = new Vm();
            lua.Budget.WallClockMs = 0;
            var watch = Stopwatch.StartNew();
            var e = Assert.Throws<ScriptException>(() => lua.Run(source));
            Assert.That(e.Stop, Is.EqualTo(LuaStop.Instructions).Or.EqualTo(LuaStop.Characters), e.Message);
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(20_000), "stopped in good time");
        }

        [Test]
        public void UnpackRefusesAHugeRange()
        {
            var lua = new Vm();
            var e = Assert.Throws<ScriptException>(() => lua.Run("return table.unpack({}, 1, 1e8)"));
            Assert.That(e.Message, Does.Contain("unpack"));
            var watch = Stopwatch.StartNew();
            Outcome(lua, "return select('#', table.unpack(setmetatable({}, { __len = function() return 1e8 end })))");
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(5_000), "a lying __len cannot make it push 10^8 values");
        }

        [Test]
        public void FormatSeesWhatTostringReturns()
        {
            // F74: %s of a table whose __tostring returns a megabyte.
            var lua = new Vm();
            var e = Assert.Throws<ScriptException>(() => lua.Run(@"
                local big = string.rep('x', 2^20)
                local o = setmetatable({}, { __tostring = function() return big end })
                local a = {} for i = 1, 200 do a[i] = o end
                return string.format(string.rep('%s', 200), table.unpack(a))"));
            Assert.That(e.Message, Does.Contain("format").And.Contain("at most"));
            Assert.That(lua.Show("return string.format('<%s>', setmetatable({}, { __tostring = function() return 'me' end }))"), Is.EqualTo("<me>"));
        }

        [Test]
        public void KeptIteratorsCountInTheEstimate()
        {
            // F44: iterators that pin a fresh 2 MB string or a big key list.
            var lua = new Vm();
            long empty = LuaMemory.Estimate(lua.State);
            lua.Run("keep = {} for i = 1, 8 do keep[#keep + 1] = string.gmatch(string.rep('x', 2^20 - i), 'x') end");
            Assert.That(LuaMemory.Estimate(lua.State) - empty, Is.GreaterThan(8L << 20), "eight 2 MB subjects");
            long before = LuaMemory.Estimate(lua.State);
            lua.Run("local big = {} for i = 1, 100000 do big['k' .. i] = i end held = sortedpairs(big)");
            Assert.That(LuaMemory.Estimate(lua.State) - before, Is.GreaterThan(3_000_000), "the table and its keys");
        }

        [Test]
        public void ALongEntryIsMeasuredWhileItRuns()
        {
            // F51: memory was measured only after the entry.
            var lua = new Vm();
            lua.Budget.MemoryCap = 4 << 20;
            lua.Budget.WallClockMs = 0;
            ScriptException e = Stopped(lua, "local t = {} for i = 1, 4000000 do t[i] = i end", LuaStop.Memory);
            Assert.That(e.Message, Does.Contain("MB"));
            Assert.That(lua.Show("return 1"), Is.EqualTo("1"), "the state still answers; its owner rebuilds it");
            lua.Run("local t = {} for i = 1, 100000 do t[i] = i end");
        }

        [Test]
        public void TheChargedBuiltInsAnswerAsTheInterpretersOwn()
        {
            string[] cases =
            {
                "return ('hello'):sub(2, 3), ('hello'):sub(-3), ('hello'):sub(0), ('hello'):sub(4, 2), ('hello'):sub(-100, 100), string.sub(12345, 2, 3)",
                "return ('Hi'):upper(), ('Hi'):lower(), ('abc'):reverse()",
                "return ('abc'):byte(), ('abc'):byte(1, -1), ('abc'):byte(10), ('abc'):byte(-1)",
                "return string.char(72, 105)",
                "return table.unpack({ 1, 2, 3 }), table.unpack({ 1, 2, 3 }, 2), table.unpack({ 1, 2, 3 }, 2, 3)",
                "local t = table.pack(1, nil, 3) return t.n, t[1], t[3]",
                "local t = { 1, 2, 3 } table.insert(t, 4) table.insert(t, 1, 0) return table.concat(t, ',')",
                "local t = { 1, 2, 3 } local a = table.remove(t) local b = table.remove(t, 1) return a, b, table.concat(t, ',')",
                "local t = { 3, 1, 2 } table.sort(t) local u = { 'b', 'c', 'a' } table.sort(u, function(x, y) return x > y end) return table.concat(t, ','), table.concat(u, ',')",
                "local co = coroutine.create(function(a) local b = coroutine.yield(a + 1) return b * 2 end) local _, x = coroutine.resume(co, 1) local _, y = coroutine.resume(co, 5) return x, y, coroutine.status(co)",
                "return pcall(string.sub)",
                "return pcall(table.insert, {}, 'x', 1)",
            };

            var own = new Vm(safe: false);
            var safe = new Vm();
            foreach (string c in cases)
            {
                string expected = Outcome(own, c), actual = Outcome(safe, c);
                if (expected.StartsWith("false|") && actual.StartsWith("false|"))
                {
                    continue; // both refuse; the wording may differ
                }

                Assert.That(actual, Is.EqualTo(expected), c);
            }
        }

        // ---- #513: sortedpairs has a fixed order for every key it accepts ----

        [Test]
        public void SortedPairsOrdersNumbersStringsThenBooleans()
        {
            var lua = new Vm();
            string order = lua.Show(@"
                local t = { [true] = 1, [false] = 2, b = 3, a = 4, [10] = 5, [2] = 6, [-1.5] = 7 }
                local out = {}
                for k, v in sortedpairs(t) do out[#out + 1] = tostring(k) end
                return table.concat(out, ',')");
            Assert.That(order, Is.EqualTo("-1.5,2,10,a,b,false,true"));
        }

        [TestCase("{ [{}] = 1 }", "table")]
        [TestCase("{ [print] = 1 }", "function")]
        public void SortedPairsRefusesKeysWithNoFixedOrder(string table, string kind)
        {
            var lua = new Vm();
            var e = Assert.Throws<ScriptException>(() => lua.Run($"for k in sortedpairs({table}) do end"));
            Assert.That(e.Message, Does.Contain("sortedpairs").And.Contain(kind));
        }

        [Test]
        public void KeysCompareInSortedPairsOrder()
        {
            var keys = new List<LuaValue> { "b", true, 3.0, false, "a", -1.0 };
            keys.Sort(LuaSafeLibrary.CompareKeys);
            Assert.That(string.Join(",", keys.ConvertAll(k => k.ToString())), Is.EqualTo("-1,3,a,b,false,true"));
        }
    }
}
