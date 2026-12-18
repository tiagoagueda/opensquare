using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Simulation.Assets;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A located asset's real map frame (issue #951) as commands send it and saves keep it: a frame no real map could
    /// give, from a peer or a damaged save, is refused or dropped, never drawn.
    /// </summary>
    public class LandmarkFrameCommandTests
    {
        static PlaceAssetsCommand Place(params float[] frames) =>
            new PlaceAssetsCommand("core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal", new float2(10f, 20f), 98.33f) { Frames = frames };

        [Test]
        public void APeersFramesAreCheckedAgainstWhatARealMapGives()
        {
            Assert.That(Place(null).Validate(), Is.Null, "none, as by hand");
            Assert.That(Place(0.0004f, -0.0011f, 0.0002f, 0f).Validate(), Is.Null);
            Assert.That(Place(0.5f, 0f, 0f, 0f).Validate(), Is.Not.Null, "a model half as large again");
            Assert.That(Place(0f, 0f, -3f, 0f).Validate(), Is.Not.Null, "a shear of 70 degrees");
            Assert.That(Place(0f, 0f, 0f).Validate(), Is.Not.Null, "three numbers for one copy");
            Assert.That(Place(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f).Validate(), Is.Not.Null, "eight numbers for one copy");
            Assert.That(PlaceAssetsCommand.FramesProblem(new[] { float.NaN, 0f, 0f, 0f }, new[] { float2.zero }), Is.Not.Null);
        }

        static float4 RoundTrip(byte flag, float a, float b, float c, float d)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                w.Write(flag);
                if (flag != 0)
                {
                    w.Write(a);
                    w.Write(b);
                    w.Write(c);
                    w.Write(d);
                }
            }

            stream.Position = 0;
            using var r = new BinaryReader(stream);
            return PlacedAssetSaveSection.ReadFrame(r);
        }

        [Test]
        public void ASavedFrameIsReadBackAndAHostileOneDropped()
        {
            Assert.That(RoundTrip(0, 0, 0, 0, 0), Is.EqualTo(float4.zero));
            Assert.That(RoundTrip(1, 0.0004f, -0.0011f, 0.0002f, 0f), Is.EqualTo(new float4(0.0004f, -0.0011f, 0.0002f, 0f)));
            Assert.That(RoundTrip(1, 100f, 0f, 0f, 0f), Is.EqualTo(float4.zero), "a model a hundred times its size");
            Assert.That(RoundTrip(1, 0f, float.NaN, 0f, 0f), Is.EqualTo(float4.zero));
            Assert.That(new PlacedAsset { Frame = new float4(0.001f, 0f, 0f, 0f) }.MapFrame.Dxx, Is.EqualTo(0.001f));
            Assert.That(PlacedAssets.FrameOf(new PlacementFrame(0.2f, 0f, 0f, 0f)), Is.EqualTo(float4.zero), "kept only when plausible");
        }
    }
}
