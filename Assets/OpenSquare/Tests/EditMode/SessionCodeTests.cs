using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A game's picture code (#1165): 6 pictures from a set of 256 (#1164), drawn by
    /// the cryptographic generator, read back from any form a player pastes,
    /// and the same password on the host and the joiner. Plain C#.
    /// </summary>
    public class SessionCodeTests
    {
        [Test]
        public void ACodeHasFortyEightBits()
        {
            Assert.That(SessionCode.Length, Is.EqualTo(6));
            Assert.That(SessionCode.SetSize, Is.EqualTo(256));
            Assert.That(SessionCode.Bits, Is.EqualTo(48).Within(1e-9), "6 pictures from 256: 48 bits; with SPAKE2 (#1164) only one guess per connection counts");
            Assert.That(SessionCode.Pictures.Count, Is.EqualTo(SessionCode.SetSize));
        }

        [Test]
        public void TheSetHasDistinctPicturesEachWithAName()
        {
            IReadOnlyList<SessionCode.Picture> set = SessionCode.Pictures;
            Assert.That(set.Select(p => p.Name).Distinct().Count(), Is.EqualTo(set.Count), "distinct names");
            Assert.That(set.Select(p => p.CodePoint).Distinct().Count(), Is.EqualTo(set.Count), "distinct pictures");
            foreach (SessionCode.Picture p in set)
            {
                Assert.That(p.Name, Does.Match("^[a-z]{3,12}$"), "a short English word: " + p.Name);
                Assert.That(p.CodePoint, Is.GreaterThanOrEqualTo(0x2300), p.Name + " is an emoji");

                // No flags (regional indicators) and no skin tones.
                Assert.That(p.CodePoint, Is.Not.InRange(0x1F1E6, 0x1F1FF), p.Name);
                Assert.That(p.CodePoint, Is.Not.InRange(0x1F3FB, 0x1F3FF), p.Name);
            }
        }

        [Test]
        public void NoNameReadsAsTwoOthers()
        {
            // Names run together ("dogcat") must read one way only.
            var names = new HashSet<string>(SessionCode.Pictures.Select(p => p.Name));
            foreach (string a in names)
            {
                for (int cut = 1; cut < a.Length; cut++)
                {
                    Assert.That(names.Contains(a.Substring(0, cut)) && names.Contains(a.Substring(cut)), Is.False, a);
                }
            }
        }

        [Test]
        public void DrawnCodesUseTheWholeSetEvenly()
        {
            var counts = new int[SessionCode.SetSize];
            using (var rng = RandomNumberGenerator.Create())
            {
                for (int n = 0; n < 4000; n++)
                {
                    int[] code = SessionCode.Draw(rng);
                    Assert.That(SessionCode.IsCode(code), Is.True);
                    foreach (int i in code)
                    {
                        counts[i]++;
                    }
                }
            }

            // 24,000 draws, about 94 a picture on average: every one comes up, none far off.
            Assert.That(counts.Min(), Is.GreaterThan(40));
            Assert.That(counts.Max(), Is.LessThan(160));
            Assert.That(SessionCode.Draw(), Is.Not.EqualTo(SessionCode.Draw()), "two codes differ");
        }

        [Test]
        public void ACodeRoundTripsThroughEveryForm()
        {
            using (var rng = RandomNumberGenerator.Create())
            {
                for (int n = 0; n < 500; n++)
                {
                    int[] code = SessionCode.Draw(rng);
                    string password = SessionCode.ToPassword(code);
                    Assert.That(password.Length, Is.LessThanOrEqualTo(LockstepSession.MaxPasswordChars));
                    Assert.That(LockstepSession.CleanSecret(password), Is.EqualTo(password), "the canonical form survives cleaning");

                    string names = SessionCode.ToNames(code);
                    string emoji = SessionCode.ToEmoji(code);
                    foreach (string text in new[]
                    {
                        password, password.ToUpperInvariant(), names, names.ToUpperInvariant(), "  " + names.Replace(" ", ",  ") + " ",
                        names.Replace(" ", ""), emoji, emoji.Replace(" ", ""), emoji.Replace(" ", "️ "),
                    })
                    {
                        Assert.That(SessionCode.TryParse(text, out int[] back), Is.True, text);
                        Assert.That(back, Is.EqualTo(code), text);
                        Assert.That(SessionCode.Normalise(text), Is.EqualTo(password), text);
                    }
                }
            }
        }

        [Test]
        public void NamesAndEmojiMayBeMixed()
        {
            int[] code = { 0, 1, 2, 3, 4, 5 };
            IReadOnlyList<SessionCode.Picture> set = SessionCode.Pictures;
            string mixed = set[0].Name + set[1].Emoji + " " + set[2].Name.ToUpperInvariant() + " - " + set[3].Emoji + set[4].Name + "\n" + set[5].Emoji;
            Assert.That(SessionCode.TryParse(mixed, out int[] back), Is.True, mixed);
            Assert.That(back, Is.EqualTo(code));
        }

        [Test]
        public void TranslatedNamesAreReadToo()
        {
            int[] code = { 10, 20, 30, 40, 50, 60 };
            Func<string, string> shout = english => "Le " + english.ToUpperInvariant() + "é";
            string text = SessionCode.ToNames(code, shout);
            Assert.That(SessionCode.TryParse(text, out _), Is.False, "not without the language");
            Assert.That(SessionCode.TryParse(text, out int[] back, shout), Is.True, text);
            Assert.That(back, Is.EqualTo(code));
            Assert.That(SessionCode.TryParse(SessionCode.ToNames(code), out int[] english, shout), Is.True, "English still reads");
            Assert.That(english, Is.EqualTo(code));
        }

        [Test]
        public void AnythingElseIsATypedPassword()
        {
            IReadOnlyList<SessionCode.Picture> set = SessionCode.Pictures;
            string fewer = string.Join(" ", set.Take(SessionCode.Length - 1).Select(p => p.Name));
            string more = string.Join(" ", set.Take(SessionCode.Length + 1).Select(p => p.Name));
            string eight = string.Join(" ", set.Take(8).Select(p => p.Name));
            foreach (string text in new[] { "", "   ", "open sesame", fewer, more, eight, fewer + " unicornz", fewer + " 7", "pictures:00", "pictures:zz0000000000", "pictures:0000000000000000", fewer + " ☕☕", null })
            {
                Assert.That(SessionCode.TryParse(text, out int[] code), Is.False, text ?? "null");
                Assert.That(code, Is.Null);
                Assert.That(SessionCode.Normalise(text), Is.EqualTo(text ?? ""), "left as typed");
            }

            Assert.That(SessionCode.TryParse(new string('a', SessionCode.MaxTextChars + 1), out _), Is.False, "long text is no code");
            Assert.Throws<ArgumentException>(() => SessionCode.ToPassword(new[] { 1, 2, 3 }));
            Assert.Throws<ArgumentException>(() => SessionCode.ToPassword(new[] { 0, 0, 0, 0, 0, 256 }));
        }

        [Test]
        public void TheHostAndTheJoinerProveTheSamePassword()
        {
            // The host draws a code; a joiner types its names: both prove its canonical form.
            int[] code = SessionCode.Draw();
            string host = SessionCode.ToPassword(code);
            string joiner = LockstepSession.CleanSecret(SessionCode.Normalise(" " + SessionCode.ToNames(code).ToUpperInvariant() + " "));
            Assert.That(joiner, Is.EqualTo(host));
            byte[] salt = new byte[Spake2.SaltBytes];
            byte[] aad = LockstepSession.PasswordAad(Enumerable.Repeat((byte)3, 32).ToArray());
            var a = new Spake2.Exchange(LockstepSession.JoinerSecret(joiner, salt));
            var b = new Spake2.Exchange(LockstepSession.CoordinatorSecret(host, salt));
            Assert.That(a.TryFinish(b.Share, aad, out Spake2.Keys ka), Is.True);
            Assert.That(b.TryFinish(a.Share, aad, out Spake2.Keys kb), Is.True);
            Assert.That(ka.ConfirmA, Is.EqualTo(kb.ConfirmA), "SPAKE2 agrees (#1164)");
        }
    }
}
