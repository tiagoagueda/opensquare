#!/usr/bin/env python3
"""Tests of the analyzer in Tools/ci/tuple-equality (docs/CI.md, "Tuples in tests"). Needs the .NET SDK, no network.

    python3 Tools/ci/test_tuple_equality.py

It compiles a small file of assertions with the analyzer, in a temporary folder: the lines marked "wrong"
must be reported, and no others.
"""

import os
import re
import shutil
import subprocess
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.dirname(os.path.dirname(HERE))

PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../analyzer/TupleEquality.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
  </ItemGroup>
</Project>
"""

# The part of NUnit the samples use, in the shape of Unity's version: constraints take plain objects.
NUNIT = """
namespace NUnit.Framework
{
    public class Constraint
    {
        public Constraint EqualTo(object expected) => this;
        public Constraint EquivalentTo(System.Collections.IEnumerable expected) => this;
    }
    public static class Is
    {
        public static Constraint Not => new Constraint();
        public static Constraint EqualTo(object expected) => new Constraint();
        public static Constraint EquivalentTo(System.Collections.IEnumerable expected) => new Constraint();
    }
    public static class Has
    {
        public static Constraint Count => new Constraint();
        public static Constraint Length => new Constraint();
        public static Constraint Member(object expected) => new Constraint();
    }
    public delegate T ActualValueDelegate<T>();
    public static class Assert
    {
        public static void That<T>(T actual, Constraint expression) { }
        public static void That<T>(ActualValueDelegate<T> actual, Constraint expression) { }
        public static void AreEqual(object expected, object actual) { }
    }
}
"""

SAMPLES = """
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

class Stand { }

class Samples
{
    const long Kg = 5;

    void All(Stand stand, int whole, long mass, byte small, List<(long, int)> list, (long, int)? maybe, object any)
    {
        Assert.That((whole, mass), Is.EqualTo((5, 5)));                                          // wrong: long and int
        Assert.That((true, small), Is.EqualTo((true, 1)));                                       // wrong: byte and int
        Assert.That((stand, true), Is.EqualTo(((object)null, true)));                            // wrong: Stand and object
        Assert.That(list, Is.EqualTo(new[] { (5, 5) }));                                         // wrong: in a list
        Assert.That(maybe, Is.EqualTo((5, 5)));                                                  // wrong: nullable
        Assert.That(((whole, mass), 1), Is.Not.EqualTo(((5, 5), 1)));                            // wrong: a tuple in a tuple
        Assert.That(list.Select(x => (x.Item1, new[] { x.Item2 })), Is.EquivalentTo(new[] { (Kg, new[] { 1 }) })); // wrong: an array
        Assert.That(() => (whole, mass), Is.EqualTo((5, 5)));                                    // wrong: what a delegate returns
        Assert.That((whole, mass), Is.EqualTo((5, 5L, 5)));                                      // wrong: three elements
        Assert.That(whole, Is.EqualTo((5, 5)));                                                  // wrong: no tuple
        Assert.AreEqual((1, 2), (mass, 2));                                                      // wrong: AreEqual

        Assert.That((whole, mass), Is.EqualTo((5, 5L)));
        Assert.That((stand, mass), Is.EqualTo(((Stand)null, Kg)));
        Assert.That(maybe, Is.EqualTo((5L, 5)));
        Assert.That(maybe, Is.EqualTo(null));
        Assert.That(any, Is.EqualTo((5, 5)));
        Assert.That(list, Has.Count.EqualTo(0));
        Assert.That(list.ToArray(), Has.Length.EqualTo(0));
        Assert.That(list, Has.Member((Kg, 5)));
        Assert.That(list, Is.EqualTo(new[] { (Kg, 5) }));
        Assert.That(((int[])null, 1), Is.EqualTo(((int[])null, 1)));
        Assert.That(() => (whole, mass), Is.EqualTo((5, Kg)));
        Assert.That(mass, Is.EqualTo(5));
        Assert.AreEqual((1L, 2), (mass, 2));
    }
}
"""


def reported(output, name):
    """The lines of the file the analyzer reported, and its messages by line."""
    found = re.findall(re.escape(name) + r"\((\d+),\d+\): error OSTUPLE: (.*?)(?: \[[^\]]*\])?\r?$", output, re.M)
    return {int(line): message for line, message in found}


class TupleEqualityTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.folder = tempfile.mkdtemp()
        # A copy of its own: the solution's build may be compiling the analyzer right now.
        shutil.copytree(os.path.join(HERE, "tuple-equality"), os.path.join(cls.folder, "analyzer"),
                        ignore=shutil.ignore_patterns("bin", "obj"))
        shutil.copy(os.path.join(REPO_ROOT, "global.json"), cls.folder)
        samples = os.path.join(cls.folder, "samples")
        os.mkdir(samples)
        for name, text in (("Samples.csproj", PROJECT), ("NUnit.cs", NUNIT), ("Samples.cs", SAMPLES)):
            with open(os.path.join(samples, name), "w", encoding="utf-8", newline="\n") as f:
                f.write(text)
        run = subprocess.run(["dotnet", "build", "Samples.csproj", "-nologo"], cwd=samples, stdout=subprocess.PIPE,
                             stderr=subprocess.STDOUT, encoding="utf-8", errors="replace", check=False)
        cls.output = run.stdout

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.folder, ignore_errors=True)

    def test_the_wrong_lines_are_reported_and_no_others(self):
        wrong = [i for i, line in enumerate(SAMPLES.split("\n"), 1) if "// wrong" in line]
        self.assertEqual(sorted(reported(self.output, "Samples.cs")), wrong, self.output)

    def test_nothing_else_fails(self):
        others = [line for line in self.output.splitlines() if re.search(r": error (?!OSTUPLE)|warning (AD|CS8032|CS9057)", line)]
        self.assertEqual(others, [])

    def test_the_message_names_the_element_and_both_types(self):
        first = next(i for i, line in enumerate(SAMPLES.split("\n"), 1) if "// wrong" in line)
        self.assertIn("element 2 is long, expected int", reported(self.output, "Samples.cs").get(first, self.output))


if __name__ == "__main__":
    unittest.main()
