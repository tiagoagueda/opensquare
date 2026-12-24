using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Planning
{
    /// <summary>
    /// A plan or old map picture laid on the ground to trace (issue #700): the picture's
    /// bytes and where it lies. The picture's bottom left corner is (0, 0) of its own
    /// coordinates and, unturned, its right is the map's east (+x) and its top north (+z),
    /// so it reads as on paper seen from above.
    /// </summary>
    public sealed class ReferenceImage
    {
        public const float MinWidth = 10f, MaxWidth = 20000f;
        public const float MinOpacity = 0.05f, MaxOpacity = 1f;

        /// <summary>The furthest the picture's middle may be from the map's middle, metres.</summary>
        public const float MaxCentre = 20000f;

        /// <summary>The file's name, shown on mouse-over only.</summary>
        public string Name = string.Empty;

        /// <summary>The PNG or JPEG file, kept inside the save.</summary>
        public byte[] Data;

        public int PixelWidth, PixelHeight;

        public float CentreX, CentreZ;

        /// <summary>How wide the picture lies on the ground, metres; its height follows its shape.</summary>
        public float Width = 500f;

        /// <summary>Degrees turned clockwise seen from above, 0 to 360.</summary>
        public float Rotation;

        public float Opacity = 0.5f;
        public bool Visible = true;

        /// <summary>A locked picture cannot be dragged about.</summary>
        public bool Locked;

        public float Height => PixelWidth > 0 ? Width * PixelHeight / PixelWidth : Width;

        public void MoveTo(float x, float z)
        {
            CentreX = Clamp(x, -MaxCentre, MaxCentre, CentreX);
            CentreZ = Clamp(z, -MaxCentre, MaxCentre, CentreZ);
        }

        public void SetWidth(float metres) => Width = Clamp(metres, MinWidth, MaxWidth, Width);

        public void SetOpacity(float opacity) => Opacity = Clamp(opacity, MinOpacity, MaxOpacity, Opacity);

        public void SetRotation(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees)) return;
            float r = degrees % 360f;
            Rotation = r < 0f ? r + 360f : r;
        }

        static float Clamp(float v, float min, float max, float otherwise) =>
            float.IsNaN(v) ? otherwise : v < min ? min : v > max ? max : v;

        /// <summary>The map position of a point of the picture, (0, 0) its bottom left and (1, 1) its top right.</summary>
        public void ToWorld(float u, float v, out float x, out float z)
        {
            double a = Rotation * Math.PI / 180.0;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            double right = (u - 0.5) * Width, up = (v - 0.5) * Height;
            x = (float)(CentreX + right * cos + up * sin);
            z = (float)(CentreZ - right * sin + up * cos);
        }

        /// <summary>The point of the picture at a map position; false when the position is off the picture.</summary>
        public bool TryToImage(float x, float z, out float u, out float v)
        {
            double a = Rotation * Math.PI / 180.0;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            double dx = x - CentreX, dz = z - CentreZ;
            double right = dx * cos - dz * sin, up = dx * sin + dz * cos;
            u = (float)(right / Width + 0.5);
            v = (float)(up / Height + 0.5);
            return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
        }

        /// <summary>
        /// The picture's sides as the shader takes them: a map position's place across the picture is 0.5 plus its
        /// offset from the middle along (<paramref name="acrossX"/>, <paramref name="acrossZ"/>), and up it likewise.
        /// </summary>
        public void Sides(out float acrossX, out float acrossZ, out float upX, out float upZ)
        {
            double a = Rotation * Math.PI / 180.0;
            double cos = Math.Cos(a), sin = Math.Sin(a);
            acrossX = (float)(cos / Width);
            acrossZ = (float)(-sin / Width);
            upX = (float)(sin / Height);
            upZ = (float)(cos / Height);
        }

        /// <summary>
        /// Sets the picture to real size from two points on it: the map positions a and b are
        /// really <paramref name="metres"/> apart, so the picture grows or shrinks about a, which
        /// stays where it is. Returns why not (English, translatable), or null.
        /// </summary>
        public string Match(float ax, float az, float bx, float bz, float metres)
        {
            double dx = bx - ax, dz = bz - az;
            double now = Math.Sqrt(dx * dx + dz * dz);
            if (!(now >= 1.0)) return Translations.Mark("Pick two points further apart.");
            if (!(metres > 0f) || float.IsInfinity(metres)) return Translations.Mark("Type the real distance in metres.");
            double k = metres / now;
            double width = Width * k;
            if (!(width >= MinWidth && width <= MaxWidth)) return Translations.Mark("That would make the picture too small or too large.");
            Width = (float)width;
            MoveTo((float)(ax + (CentreX - ax) * k), (float)(az + (CentreZ - az) * k));
            return null;
        }
    }

    /// <summary>
    /// The reference pictures of a city (issue #700): at most <see cref="Max"/>, each kept
    /// inside the save, bytes and all. Unity-free, tested in .NET (<c>ReferenceImageTests</c>).
    /// </summary>
    public sealed class ReferenceImageSet
    {
        public const int Max = 4;

        /// <summary>The largest picture file, and the most pixels a side.</summary>
        public const int MaxBytes = 16 * 1024 * 1024;

        public const int MaxPixels = 4096;
        public const int MaxNameChars = 80;

        readonly List<ReferenceImage> m_Images = new List<ReferenceImage>();

        /// <summary>In the order added; a later one lies over an earlier one.</summary>
        public IReadOnlyList<ReferenceImage> Images => m_Images;

        /// <summary>Lays a new picture with its middle at (x, z). Returns why not (English, translatable), or null.</summary>
        public string Add(string name, byte[] data, float x, float z, float width, out ReferenceImage image)
        {
            image = null;
            if (m_Images.Count >= Max) return Translations.Mark("There are four reference pictures already: remove one first.");
            string problem = Check(data, out int w, out int h);
            if (problem != null) return problem;
            var added = new ReferenceImage { Name = CleanName(name), Data = data, PixelWidth = w, PixelHeight = h };
            added.MoveTo(x, z);
            added.SetWidth(width);
            m_Images.Add(added);
            image = added;
            return null;
        }

        public bool Remove(int index)
        {
            if (index < 0 || index >= m_Images.Count) return false;
            m_Images.RemoveAt(index);
            return true;
        }

        /// <summary>The topmost visible picture at a map position, or -1; locked ones count only when asked.</summary>
        public int At(float x, float z, bool locked = true)
        {
            for (int i = m_Images.Count - 1; i >= 0; i--)
            {
                ReferenceImage r = m_Images[i];
                if (r.Visible && (locked || !r.Locked) && r.TryToImage(x, z, out _, out _)) return i;
            }

            return -1;
        }

        /// <summary>Why a file cannot be a reference picture (English, translatable), or null with its size in pixels.</summary>
        public static string Check(byte[] data, out int width, out int height)
        {
            width = height = 0;
            if (data == null || data.Length == 0 || !TryReadSize(data, out width, out height)) return Translations.Mark("That is not a PNG or JPEG picture.");
            if (data.Length > MaxBytes) return Translations.Mark("The picture file is larger than 16 MB.");
            if (width > MaxPixels || height > MaxPixels) return Translations.Mark("The picture is larger than 4096 pixels a side.");
            return null;
        }

        /// <summary>A picture's size from its PNG or JPEG header, without decoding it.</summary>
        public static bool TryReadSize(byte[] d, out int width, out int height)
        {
            width = height = 0;
            if (d == null || d.Length < 4) return false;
            if (d.Length >= 24 && d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G' && d[4] == 13 && d[5] == 10 && d[6] == 26 && d[7] == 10
                && d[12] == 'I' && d[13] == 'H' && d[14] == 'D' && d[15] == 'R')
            {
                width = (d[16] << 24) | (d[17] << 16) | (d[18] << 8) | d[19];
                height = (d[20] << 24) | (d[21] << 16) | (d[22] << 8) | d[23];
                return width > 0 && height > 0;
            }

            if (d[0] != 0xFF || d[1] != 0xD8) return false;
            int at = 2;
            while (at + 3 < d.Length)
            {
                if (d[at] != 0xFF) return false;
                byte marker = d[at + 1];
                if (marker == 0xFF) // padding before a marker
                {
                    at++;
                    continue;
                }

                if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8))
                {
                    at += 2;
                    continue;
                }

                if (marker == 0xD9 || marker == 0xDA) return false; // the end, or the pixels, before any size
                int length = (d[at + 2] << 8) | d[at + 3];
                if (length < 2) return false;
                if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                {
                    if (at + 8 >= d.Length) return false;
                    height = (d[at + 5] << 8) | d[at + 6];
                    width = (d[at + 7] << 8) | d[at + 8];
                    return width > 0 && height > 0;
                }

                at += 2 + length;
            }

            return false;
        }

        static string CleanName(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in name ?? string.Empty)
            {
                if (sb.Length >= MaxNameChars) break;
                if (!char.IsControl(c) && !char.IsSurrogate(c)) sb.Append(c);
            }

            return sb.ToString().Trim();
        }

        // ------------------------------------------------------------ save

        /// <summary>The layout of save section <c>planning.reference</c>, version 1.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(m_Images.Count);
            foreach (ReferenceImage r in m_Images)
            {
                w.Write(r.Name ?? string.Empty);
                w.Write(r.CentreX);
                w.Write(r.CentreZ);
                w.Write(r.Width);
                w.Write(r.Rotation);
                w.Write(r.Opacity);
                w.Write(r.Visible);
                w.Write(r.Locked);
                w.Write(r.Data.Length);
                w.Write(r.Data);
            }
        }

        /// <summary>Reads <see cref="Write"/>'s layout. The bytes may be another player's: a picture that does not pass <see cref="Check"/> is left out.</summary>
        public static ReferenceImageSet Read(BinaryReader r, List<string> warnings = null)
        {
            var set = new ReferenceImageSet();
            int count = BoundedRead.Count(r, 30, Max, "the reference pictures");
            for (int i = 0; i < count; i++)
            {
                string name = BoundedRead.String(r, MaxNameChars * 4);
                float x = r.ReadSingle(), z = r.ReadSingle(), width = r.ReadSingle(), rotation = r.ReadSingle(), opacity = r.ReadSingle();
                bool visible = r.ReadBoolean(), locked = r.ReadBoolean();
                int length = r.ReadInt32();
                if (length < 0 || length > MaxBytes) throw new InvalidDataException("A reference picture in the save has an impossible length.");
                byte[] data = BoundedRead.Bytes(r, length, MaxBytes);
                string problem = set.Add(name, data, x, z, width, out ReferenceImage image);
                if (problem != null)
                {
                    warnings?.Add($"A reference picture was left out: {problem}");
                    continue;
                }

                image.SetRotation(rotation);
                image.SetOpacity(opacity);
                image.Visible = visible;
                image.Locked = locked;
            }

            return set;
        }
    }
}
