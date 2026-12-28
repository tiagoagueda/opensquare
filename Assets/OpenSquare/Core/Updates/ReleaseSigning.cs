using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Updates
{
    /// <summary>
    /// The signature of a release's archive (issue #2050; docs/UPDATES.md,
    /// "Signatures"): who made the player, where its SHA-256 only says which
    /// file the release lists. Beside each archive a release has
    /// <c>&lt;archive&gt;.sig</c>, one line per signing key:
    /// <c>&lt;key's fingerprint, 64 hex digits&gt; &lt;signature, base64&gt;</c>.
    /// A signature covers <see cref="SignedText"/>, that is the version, the
    /// platform and the archive's SHA-256, so an older archive, or another
    /// system's, never passes as the new one.
    ///
    /// <para>RSA PKCS#1 v1.5 over SHA-256, as <see cref="ModSigning"/> and for
    /// its reasons, with a key of its own: a package key never signs a
    /// release, nor the other way round (the signed text's first line says
    /// what it is). The private key is kept offline by the maintainer and is
    /// no secret of the build server: <c>ossign release-sign</c> signs, and
    /// <c>Tools/ci/release_publish.py</c>, which reads <see cref="Keys"/>
    /// from this file, publishes nothing unsigned. Unity-free.</para>
    /// </summary>
    public static class ReleaseSigning
    {
        /// <summary>First line of every signed text. Another format gets another number.</summary>
        public const string Heading = "OpenSquare release 1";

        public const string Extension = ".sig";

        /// <summary>The largest signature file read.</summary>
        public const long MaxBytes = 8 * 1024;

        /// <summary>
        /// The public keys whose releases this game installs, one per line as
        /// release_publish.py reads them. To replace a key, add the new one
        /// here and sign with both until copies older than that are rare
        /// (docs/UPDATES.md).
        /// </summary>
        static readonly string[] s_Keys =
        {
            "rsa:AQAB:x0LnzDof8KbomBmUkdkG0qHIuslgv+o9U3yfKl7VNvgKZFjDNdE+ROKqBrQ4yGIKgLn71Mi1DjT/xRYUoqxKGqJuhlLV3uKoS3nO1LN1RzIhKseQq2QkYL9Xl/T6qlBhhS5/Tcq6RFrlGPwoiLZ2XmrStqUWEPsSDwPc0brdNm+HMCfarWEsvXzc3NaXDCpmQpCJWIox7jRQWZEudiY4KkbBk7GS7/7AgLWNLovdChZPWPHTMrrbdWODGNjY1l78R5N/gmCL94/PQdkAWTT0Orau4pgra2r+H9FyUOhhksGD3sm4r3Fhqfgx4qjw+wYlu7tQw2kYupw7XICmvdF1/4B7FT0ByvjvKyJZzjNuiI79Rsnf6eCj+HU9Br9DnDjPVXqDC6fFSkfA/OnFFqEe4bYFcLbvLsEwmSFYYP2AKEu/MsqvIW7//3noNil9dLVHgubXsPcBHejNFtOOEIa7Yv9boZUXjlXnVv8xZt+IgGcXjCji1lp3gyb5W99MkCuR",
        };

        public static IReadOnlyList<string> Keys { get; } = Array.AsReadOnly(s_Keys);

        static readonly Regex s_Line = new Regex(@"^([0-9a-f]{64}) ([A-Za-z0-9+/]{1,2048}={0,2})\z", RegexOptions.CultureInvariant);
        static readonly Regex s_Digest = new Regex(@"^[0-9a-f]{64}\z", RegexOptions.CultureInvariant);

        public static string SignatureName(string archiveName) => archiveName + Extension;

        /// <summary>The platform as the archives' names and the signed text write it, or null.</summary>
        public static string PlatformName(PlayerPlatform platform) =>
            platform == PlayerPlatform.WindowsX64 ? "windows-x64" : platform == PlayerPlatform.LinuxX64 ? "linux-x64" : null;

        /// <summary>
        /// What a signature covers, in UTF-8 with LF line ends. Null when the
        /// version, the platform or the SHA-256 (lower-case hex) is not one.
        /// </summary>
        public static string SignedText(string version, PlayerPlatform platform, string sha256)
        {
            ReleaseVersion v = ReleaseVersion.Parse(version);
            string system = PlatformName(platform);
            if (v == null || v.Text != version || system == null || sha256 == null || !s_Digest.IsMatch(sha256)) return null;
            return Heading + "\nversion=" + version + "\nplatform=" + system + "\nsha256=" + sha256 + "\n";
        }

        /// <summary>One line of a signature file. Throws <see cref="ModException"/> when the values are not a release's.</summary>
        public static string Sign(ModSigningKey key, string version, PlayerPlatform platform, string sha256)
        {
            string text = SignedText(version, platform, sha256);
            if (text == null) throw new ModException("a release's signature needs its version (0.1.0-alpha), windows-x64 or linux-x64, and the archive's SHA-256 in lower-case hex");
            return key.PublicKey.Fingerprint + " " + Convert.ToBase64String(key.SignHash(Hash(text))) + "\n";
        }

        /// <summary>
        /// Whether a signature file vouches for this archive: every line is
        /// well formed, and one made with a key of <paramref name="keys"/>
        /// fits. Lines of keys this game does not know are passed over (a key
        /// newer than the game); a known key's line that does not fit refuses
        /// the file. False with <paramref name="why"/> in every other case.
        /// </summary>
        public static bool Verify(string file, string version, PlayerPlatform platform, string sha256, IReadOnlyList<string> keys, out string why)
        {
            string text = SignedText(version, platform, sha256);
            if (text == null)
            {
                why = "there is no release to check the signature of";
                return false;
            }

            if (string.IsNullOrEmpty(file) || file.Length > MaxBytes)
            {
                why = "the release's signature is missing or too large";
                return false;
            }

            var known = new Dictionary<string, ModPublicKey>(StringComparer.Ordinal);
            foreach (string k in keys)
            {
                if (ModPublicKey.TryParse(k, out ModPublicKey key, out _)) known[key.Fingerprint] = key;
            }

            byte[] hash = Hash(text);
            bool signed = false;
            foreach (string raw in file.Replace("\r\n", "\n").Split('\n'))
            {
                if (raw.Length == 0) continue;
                Match m = s_Line.Match(raw);
                byte[] signature = m.Success ? Decode(m.Groups[2].Value) : null;
                if (signature == null)
                {
                    why = "the release's signature cannot be read";
                    return false;
                }

                if (!known.TryGetValue(m.Groups[1].Value, out ModPublicKey signer)) continue;
                if (!ModSigning.VerifyHash(signer, hash, signature))
                {
                    why = "the signature does not fit this version, system and file";
                    return false;
                }

                signed = true;
            }

            why = signed ? null : "the release is not signed with a key this version of the game knows";
            return signed;
        }

        static byte[] Hash(string text) => ModSigning.Sha256(new UTF8Encoding(false).GetBytes(text));

        static byte[] Decode(string base64)
        {
            try
            {
                return Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }
}
