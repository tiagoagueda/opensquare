using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace OpenSquare.Core.Reports
{
    /// <summary>
    /// Solves the report relay's proof of work (the ALTCHA format, issue #834):
    /// finds the number n, from 0 to maxnumber, whose SHA-256 of salt followed
    /// by n in decimal is the challenge, and builds the answer the relay
    /// expects. It costs the player a fraction of a second and a flood of
    /// reports a lot of computing. Tools/report-relay checks it.
    /// </summary>
    public static class AltchaSolver
    {
        public const string Algorithm = "SHA-256";

        /// <summary>The number, or -1 when none up to <paramref name="maxNumber"/> fits (or it was cancelled).</summary>
        public static long Solve(string salt, string challenge, long maxNumber, CancellationToken cancel = default)
        {
            if (string.IsNullOrEmpty(salt) || string.IsNullOrEmpty(challenge) || maxNumber < 0)
            {
                return -1;
            }

            byte[] target = FromHex(challenge);
            if (target == null || target.Length != 32)
            {
                return -1;
            }

            byte[] prefix = Encoding.UTF8.GetBytes(salt);
            var buffer = new byte[prefix.Length + 20];
            Buffer.BlockCopy(prefix, 0, buffer, 0, prefix.Length);
            using (SHA256 sha = SHA256.Create())
            {
                for (long n = 0; n <= maxNumber; n++)
                {
                    if ((n & 4095) == 0 && cancel.IsCancellationRequested)
                    {
                        return -1;
                    }

                    int length = prefix.Length + WriteDecimal(n, buffer, prefix.Length);
                    byte[] hash = sha.ComputeHash(buffer, 0, length);
                    if (Same(hash, target))
                    {
                        return n;
                    }
                }
            }

            return -1;
        }

        /// <summary>The answer sent with a report: base64 of the JSON the relay reads.</summary>
        public static string Payload(string algorithm, string challenge, long number, string salt, string signature)
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"algorithm\":").Append(Quote(algorithm))
                .Append(",\"challenge\":").Append(Quote(challenge))
                .Append(",\"number\":").Append(number.ToString(CultureInfo.InvariantCulture))
                .Append(",\"salt\":").Append(Quote(salt))
                .Append(",\"signature\":").Append(Quote(signature))
                .Append('}');
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(sb.ToString()));
        }

        /// <summary>A JSON string literal.</summary>
        public static string Quote(string value)
        {
            var sb = new StringBuilder((value?.Length ?? 0) + 2);
            sb.Append('"');
            foreach (char c in value ?? string.Empty)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }

                        break;
                }
            }

            return sb.Append('"').ToString();
        }

        static int WriteDecimal(long n, byte[] buffer, int at)
        {
            if (n == 0)
            {
                buffer[at] = (byte)'0';
                return 1;
            }

            int digits = 0;
            for (long m = n; m > 0; m /= 10)
            {
                digits++;
            }

            for (int i = digits - 1; i >= 0; i--)
            {
                buffer[at + i] = (byte)('0' + (int)(n % 10));
                n /= 10;
            }

            return digits;
        }

        static bool Same(byte[] a, byte[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        static byte[] FromHex(string hex)
        {
            if (hex.Length % 2 != 0)
            {
                return null;
            }

            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                int hi = Nibble(hex[2 * i]), lo = Nibble(hex[2 * i + 1]);
                if (hi < 0 || lo < 0)
                {
                    return null;
                }

                bytes[i] = (byte)(hi * 16 + lo);
            }

            return bytes;
        }

        static int Nibble(char c) =>
            c >= '0' && c <= '9' ? c - '0' :
            c >= 'a' && c <= 'f' ? c - 'a' + 10 :
            c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
    }
}
