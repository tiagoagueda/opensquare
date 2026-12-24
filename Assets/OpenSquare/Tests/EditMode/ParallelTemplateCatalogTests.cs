using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Networks.Parallel;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Parallel-network templates from packages (issue #708): the manifest key, the files read,
    /// ids that cannot shadow anyone's, and their place in the list. Pure: runs in .NET too.
    /// </summary>
    public class ParallelTemplateCatalogTests
    {
        const string Street = "{\"format\":1,\"id\":\"core.parallel.two-tracks\",\"name\":\"Boulevard\",\"strands\":[{\"kind\":\"road\",\"preset\":\"core.local-street\",\"offset\":0}]}";

        [SetUp]
        public void Reset() => ParallelTemplates.ResetToBuiltIn();

        [TearDown]
        public void Restore() => ParallelTemplates.ResetToBuiltIn();

        static ModPackage Package(string id, string listed, Dictionary<string, string> files) => ModPackage.FromMemory(
            $"id = \"{id}\"\nname = \"Test\"\nversion = \"1.0.0\"\ngame = \"*\"\nparallel_templates = [{listed}]\n", files);

        [Test]
        public void AFolderAndAFileAreReadAndBrokenOnesAreLeftOut()
        {
            ModPackage package = Package("ana.streets", "\"parallel/\", \"extra/avenue.json\", \"extra/missing.json\"", new Dictionary<string, string>
            {
                ["parallel/boulevard.json"] = Street,
                ["parallel/broken.json"] = "{not json",
                ["parallel/empty.json"] = "{\"id\":\"x\",\"strands\":[]}",
                ["parallel/old/kept-apart.json"] = Street,
                ["extra/avenue.json"] = Street,
                ["extra/unlisted.json"] = Street,
            });
            var errors = new List<string>();
            List<ParallelTemplate> templates = ParallelTemplateCatalog.Load(new[] { package }, errors);

            Assert.That(templates.Select(t => t.Id), Is.EqualTo(new[] { "ana.streets/boulevard", "ana.streets/avenue" }));
            Assert.That(templates[0].Name, Is.EqualTo("Boulevard"));
            Assert.That(templates[0].IsBuiltIn, Is.False, "the file's own id is not taken");
            Assert.That(templates[0].IsFromPackage, Is.True);
            Assert.That(errors.Count, Is.EqualTo(3), string.Join("\n", errors));
            Assert.That(errors.Exists(e => e.Contains("broken.json")), Is.True);
            Assert.That(errors.Exists(e => e.Contains("empty.json")), Is.True);
            Assert.That(errors.Exists(e => e.Contains("missing.json")), Is.True);
        }

        [Test]
        public void TwoFilesOfOneNameAndTooLargeOnesAreRefused()
        {
            ModPackage package = Package("ana.streets", "\"a\", \"b\"", new Dictionary<string, string>
            {
                ["a/one.json"] = Street,
                ["b/one.json"] = Street,
                ["b/large.json"] = Street + new string(' ', ParallelTemplateCatalog.MaxBytes),
            });
            var errors = new List<string>();
            Assert.That(ParallelTemplateCatalog.Load(new[] { package }, errors).Count, Is.EqualTo(1));
            Assert.That(errors.Count, Is.EqualTo(2), string.Join("\n", errors));
        }

        [Test]
        public void APackageWithoutTheKeyListsNothing()
        {
            ModPackage package = ModPackage.FromMemory("id = \"ana.none\"\nname = \"None\"\nversion = \"1.0.0\"\ngame = \"*\"\n",
                new Dictionary<string, string> { ["parallel/boulevard.json"] = Street });
            var errors = new List<string>();
            Assert.That(ParallelTemplateCatalog.Load(new[] { package }, errors), Is.Empty);
            Assert.That(errors, Is.Empty);
        }

        [Test]
        public void PackageTemplatesStandBetweenTheBuiltInsAndThePlayersAndCannotBeDeleted()
        {
            var mine = new ParallelTemplate("user.mine", "Mine", new[] { ParallelStrand.Road("core.local-street", 0.0) });
            Assert.That(ParallelTemplates.Register(mine), Is.Null);
            int builtIn = ParallelTemplates.Ids.Count - 1;
            var theirs = new ParallelTemplate("ana.streets/boulevard", "Boulevard", new[] { ParallelStrand.Road("core.local-street", 0.0) });

            ParallelTemplates.UsePackages(new[] { theirs });

            Assert.That(ParallelTemplates.Ids[builtIn], Is.EqualTo("ana.streets/boulevard"));
            Assert.That(ParallelTemplates.Ids[builtIn + 1], Is.EqualTo("user.mine"));
            Assert.That(ParallelTemplates.Remove("ana.streets/boulevard"), Is.False);
            Assert.That(ParallelTemplates.Get("ana.streets/boulevard"), Is.Not.Null);

            // The next game's packages take their place.
            ParallelTemplates.UsePackages(null);
            Assert.That(ParallelTemplates.Get("ana.streets/boulevard"), Is.Null);
            Assert.That(ParallelTemplates.Get("user.mine"), Is.Not.Null);
            Assert.That(ParallelTemplates.Remove("user.mine"), Is.True);
        }
    }
}
