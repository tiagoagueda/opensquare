using System;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Pictures;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The ids of the rendered glyphs (issue #469): every icon has a safe, unique one, and the vector stays the fallback.</summary>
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
        public void WithNothingShippedTheVectorIconIsDrawn()
        {
            // No package ships a glyph yet, so every kind that has a Lucide icon keeps it.
            foreach (IconKind kind in Icon.Lucide.Keys) Assert.That(GlyphPictures.Get(GlyphPictures.IdOf(kind), null), Is.Null, kind.ToString());
        }
    }
}
