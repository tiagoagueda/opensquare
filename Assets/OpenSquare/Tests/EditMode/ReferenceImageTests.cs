using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Planning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The reference pictures under the map (issue #700): their size from the file's header,
    /// where they lie, matching two points to real size, and the save. Pure: runs in .NET too.
    /// </summary>
    public class ReferenceImageTests
    {
        /// <summary>The start of a PNG file of a size: enough for its header.</summary>
        static byte[] Png(int width, int height) => new byte[]
        {
            0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R',
            (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width,
            (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height,
        };

        static ReferenceImage Laid(ReferenceImageSet set, float width = 200f)
        {
            Assert.That(set.Add("plan.png", Png(400, 200), 100f, 50f, width, out ReferenceImage image), Is.Null);
            return image;
        }

        [Test]
        public void SizesAreReadFromPngAndJpegHeaders()
        {
            Assert.That(ReferenceImageSet.TryReadSize(Png(640, 480), out int w, out int h), Is.True);
            Assert.That((w, h), Is.EqualTo((640, 480)));
            byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xC2, 0, 11, 8, 0x01, 0x2C, 0x02, 0x58, 1, 1, 0x11, 0 };
            Assert.That(ReferenceImageSet.TryReadSize(jpeg, out w, out h), Is.True);
            Assert.That((w, h), Is.EqualTo((600, 300)));
            Assert.That(ReferenceImageSet.TryReadSize(new byte[] { 0xFF, 0xD8, 0xFF, 0xDA, 0, 2 }, out _, out _), Is.False);
            Assert.That(ReferenceImageSet.TryReadSize(new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8' }, out _, out _), Is.False);
        }

        [Test]
        public void WrongFilesAndAFifthPictureAreRefused()
        {
            var set = new ReferenceImageSet();
            Assert.That(set.Add("x", new byte[] { 1, 2, 3, 4 }, 0, 0, 100, out _), Is.Not.Null);
            Assert.That(set.Add("x", Png(ReferenceImageSet.MaxPixels + 1, 10), 0, 0, 100, out _), Is.Not.Null);
            for (int i = 0; i < ReferenceImageSet.Max; i++) Laid(set);
            Assert.That(set.Add("x", Png(10, 10), 0, 0, 100, out _), Is.Not.Null);
            Assert.That(set.Images.Count, Is.EqualTo(ReferenceImageSet.Max));
            Assert.That(set.Remove(0), Is.True);
            Assert.That(set.Remove(7), Is.False);
        }

        [Test]
        public void APictureKeepsItsShapeAndTurnsClockwise()
        {
            var set = new ReferenceImageSet();
            ReferenceImage r = Laid(set);
            Assert.That(r.Height, Is.EqualTo(100f));
            r.ToWorld(1f, 0.5f, out float x, out float z);
            Assert.That(x, Is.EqualTo(200f).Within(1e-3f), "right is east");
            r.ToWorld(0.5f, 1f, out x, out z);
            Assert.That(z, Is.EqualTo(100f).Within(1e-3f), "top is north");

            r.SetRotation(450f);
            Assert.That(r.Rotation, Is.EqualTo(90f));
            r.ToWorld(0.5f, 1f, out x, out z);
            Assert.That(x, Is.EqualTo(150f).Within(1e-3f), "the top turned to the east");
            Assert.That(z, Is.EqualTo(50f).Within(1e-3f));
            Assert.That(r.TryToImage(x - 1f, z, out float u, out float v), Is.True);
            Assert.That(u, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(v, Is.EqualTo(0.99f).Within(1e-4f));
            Assert.That(r.TryToImage(100f, -60f, out _, out _), Is.False);
        }

        [Test]
        public void TheShadersSidesPlaceThePictureAsTheMapDoes()
        {
            ReferenceImage r = Laid(new ReferenceImageSet());
            r.SetRotation(37f);
            r.ToWorld(0.2f, 0.9f, out float x, out float z);
            r.Sides(out float acrossX, out float acrossZ, out float upX, out float upZ);
            float dx = x - r.CentreX, dz = z - r.CentreZ;
            Assert.That(0.5f + dx * acrossX + dz * acrossZ, Is.EqualTo(0.2f).Within(1e-4f));
            Assert.That(0.5f + dx * upX + dz * upZ, Is.EqualTo(0.9f).Within(1e-4f));
        }

        [Test]
        public void LaterPicturesAreOnTopAndLockedOnesAreNotPickedToDrag()
        {
            var set = new ReferenceImageSet();
            Laid(set);
            ReferenceImage top = Laid(set);
            Assert.That(set.At(100f, 50f), Is.EqualTo(1));
            top.Locked = true;
            Assert.That(set.At(100f, 50f, locked: false), Is.EqualTo(0));
            top.Visible = false;
            Assert.That(set.At(100f, 50f), Is.EqualTo(0));
            Assert.That(set.At(5000f, 0f), Is.EqualTo(-1));
        }

        [Test]
        public void MatchingTwoPointsSetsRealSizeAboutTheFirst()
        {
            var set = new ReferenceImageSet();
            ReferenceImage r = Laid(set);
            // The picture's left middle and centre, 100 m apart on the ground now, are 250 m in life.
            Assert.That(r.Match(0f, 50f, 100f, 50f, 250f), Is.Null);
            Assert.That(r.Width, Is.EqualTo(500f).Within(1e-3f));
            Assert.That(r.CentreX, Is.EqualTo(250f).Within(1e-3f));
            Assert.That(r.CentreZ, Is.EqualTo(50f).Within(1e-3f));
            Assert.That(r.Match(0f, 0f, 0.1f, 0f, 10f), Is.Not.Null);
            Assert.That(r.Match(0f, 0f, 100f, 0f, -1f), Is.Not.Null);
            Assert.That(r.Match(0f, 0f, 100f, 0f, 1e9f), Is.Not.Null);
        }

        [Test]
        public void TheSaveKeepsThePicturesBytesAndPlace()
        {
            var set = new ReferenceImageSet();
            ReferenceImage r = Laid(set);
            r.SetRotation(30f);
            r.SetOpacity(0.8f);
            r.Visible = false;
            r.Locked = true;
            var stream = new MemoryStream();
            set.Write(new BinaryWriter(stream));
            stream.Position = 0;

            ReferenceImageSet read = ReferenceImageSet.Read(new BinaryReader(stream));

            Assert.That(read.Images.Count, Is.EqualTo(1));
            ReferenceImage back = read.Images[0];
            Assert.That(back.Data, Is.EqualTo(r.Data));
            Assert.That(back.Name, Is.EqualTo("plan.png"));
            Assert.That((back.PixelWidth, back.PixelHeight), Is.EqualTo((400, 200)));
            Assert.That((back.CentreX, back.CentreZ, back.Width), Is.EqualTo((100f, 50f, 200f)));
            Assert.That((back.Rotation, back.Opacity, back.Visible, back.Locked), Is.EqualTo((30f, 0.8f, false, true)));
            Assert.That(stream.Position, Is.EqualTo(stream.Length));
        }

        [Test]
        public void ADamagedSaveIsRefusedAndAWrongPictureLeftOut()
        {
            var stream = new MemoryStream();
            new BinaryWriter(stream).Write(99);
            stream.Position = 0;
            Assert.Throws<InvalidDataException>(() => ReferenceImageSet.Read(new BinaryReader(stream)));

            var set = new ReferenceImageSet();
            Laid(set).Data[1] = 0;
            stream = new MemoryStream();
            set.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var warnings = new List<string>();
            Assert.That(ReferenceImageSet.Read(new BinaryReader(stream), warnings).Images, Is.Empty);
            Assert.That(warnings.Count, Is.EqualTo(1));
        }

        [Test]
        public void EachComputersPicturesAreNeverCompared() =>
            Assert.That(DesyncHashPlan.LocalOnly, Has.Member("planning.reference"));
    }
}
