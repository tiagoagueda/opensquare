using System;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Pictures;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The rendered glyphs (issue #469): every icon has a safe, unique id of its own and a glyph core.pictures ships at every size.</summary>
    public class GlyphPicturesTests
    {
        [Test]
        public void EveryIconKindHasASafeUniqueGlyphId()
        {
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (IconKind kind in Enum.GetValues(typeof(IconKind)))
            {
                if (kind == IconKind.None)
                {
                    Assert.That(GlyphPictures.IdOf(kind), Is.Null);
                    continue;
                }

                string id = GlyphPictures.IdOf(kind);
                Assert.That(PictureIds.TryParse(id, out string pictureKind, out string key), Is.True, kind.ToString());
                Assert.That(pictureKind, Is.EqualTo(PictureIds.GlyphKind));
                Assert.That(seen.Add(id), Is.True, kind + " shares its glyph id");
                Assert.That(key, Is.EqualTo(key.ToLowerInvariant()), kind.ToString());
            }
        }

        [Test]
        public void GlyphKeysSplitWordsWithDashes()
        {
            Assert.That(GlyphPictures.IdOf(IconKind.Close), Is.EqualTo("glyph:close"));
            Assert.That(GlyphPictures.IdOf(IconKind.ThumbsUp), Is.EqualTo("glyph:thumbs-up"));
            Assert.That(GlyphPictures.IdOf(IconKind.CloudSun), Is.EqualTo("glyph:cloud-sun"));
            Assert.That(GlyphPictures.IdOf(GameIcons.BridgeArch), Is.EqualTo("glyph:os-bridge-arch"));
            Assert.That(GlyphPictures.IdOf("a b"), Is.Null, "a name that is no safe key has no glyph");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryIconKindAndGameIconHasAGlyphAtEverySize()
        {
            var missing = new System.Collections.Generic.List<string>();
            foreach (IconKind kind in Enum.GetValues(typeof(IconKind)))
            {
                if (kind == IconKind.None) continue;
                foreach (int size in GlyphNames.Sizes)
                {
                    if (!GlyphPictures.Candidates(kind, null).Any(n => CorePicturesTests.HasGlyph(n, size))) missing.Add(size + " " + kind);
                }
            }

            foreach (System.Reflection.FieldInfo field in typeof(GameIcons).GetFields())
            {
                string name = (string)field.GetValue(null);
                foreach (int size in GlyphNames.Sizes)
                {
                    if (!CorePicturesTests.HasGlyph(name, size)) missing.Add(size + " " + name);
                }
            }

            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void AKindLooksForItsOwnGlyphThenItsNameThenWhatThatIsAnotherNameOf()
        {
            Assert.That(GlyphPictures.Candidates(IconKind.Demolish, null).ToArray(), Is.EqualTo(new[] { "demolish", "trash-2", "remove" }));
            Assert.That(GlyphPictures.Candidates(IconKind.None, "trees").ToArray(), Is.EqualTo(new[] { "trees" }));
            Assert.That(GlyphPictures.NameOf(IconKind.Speed2), Is.EqualTo("speed2"));
        }

        [Test]
        public void AKindsWordUsedAsANameDrawsTheKindsGlyph()
        {
            Assert.That(GlyphPictures.Candidates(IconKind.None, "transport"), Has.Member("bus"));
            Assert.That(GlyphPictures.Candidates(IconKind.None, "electric"), Has.Member("zap"));
            Assert.That(CorePicturesTests.HasGlyph("bus") && CorePicturesTests.HasGlyph("zap"), Is.True);
        }
    }
}
