using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Counts and sizes read from saves and map files are bounded (#1071):
    /// a save opened from disk, the number layers, the politics payloads, a
    /// packaged map's plots and dams. Each test feeds the hostile bytes the
    /// scan described and checks they are refused. Pure: runs in .NET too.
    /// </summary>
    public class SaveLimitsTests
    {
        static byte[] Bytes(Action<BinaryWriter> write)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                write(w);
            }

            return stream.ToArray();
        }

        static BinaryReader Over(byte[] bytes) => new BoundedBinaryReader(new MemoryStream(bytes, writable: false));

        // ---- F81: a save from disk is inflated with a limit --------------------

        [Test]
        public void TheUnpackLimitFollowsTheFileSizeWithinAFloorAndACeiling()
        {
            Assert.That(SaveFile.UnpackLimitFor(new MemoryStream(new byte[1000])), Is.EqualTo(SaveFile.MinUnpackedLimit), "a small file is never refused for its size");
            Assert.That(SaveFile.UnpackLimitFor(new MemoryStream(new byte[1 << 20])), Is.EqualTo(256L << 20), "a multiple of the file's size");
            Assert.That(SaveFile.UnpackLimitFor(new MemoryStream(new byte[8 << 20])), Is.EqualTo(SaveFile.MaxUnpackedBytes), "never above the ceiling");
        }

        [Test]
        public void ASmallSaveThatClaimsMoreThanItsLimitIsRefused()
        {
            // 150 MiB of zeros deflate to about 150 KiB: far past 64 MiB, the limit of so small a file.
            var file = new SaveFile();
            file.Chunks.Add(new SaveChunk("test.bomb", 1, new byte[150 << 20]));
            using var stream = new MemoryStream();
            file.Write(stream, CompressionLevel.Optimal);
            Assert.That(stream.Length, Is.LessThan(1 << 20), "the file is small");
            stream.Position = 0;
            Assert.Throws<InvalidDataException>(() => SaveFile.Read(stream));
        }

        [Test]
        public void ARealSaveStillReads()
        {
            var file = new SaveFile();
            file.Chunks.Add(new SaveChunk("test.data", 1, new byte[1 << 20]));
            using var stream = new MemoryStream();
            file.Write(stream);
            stream.Position = 0;
            Assert.That(SaveFile.Read(stream).Chunks.Count, Is.EqualTo(1));
        }

        [Test]
        public void AChunkClaimingMoreBytesThanItHoldsIsRefusedWithoutAllocatingThem()
        {
            var real = new SaveFile();
            using var good = new MemoryStream();
            real.Write(good);
            byte[] preamble = good.ToArray();
            // Rebuild: preamble up to the deflate part, then a deflate stream with one chunk of length int.MaxValue.
            int headerLength = BitConverter.ToInt32(preamble, 8);
            int deflateAt = 12 + headerLength;
            using var hostile = new MemoryStream();
            hostile.Write(preamble, 0, deflateAt);
            using (var deflate = new DeflateStream(hostile, CompressionLevel.Fastest, leaveOpen: true))
            using (var bw = new BinaryWriter(deflate))
            {
                bw.Write(1);
                bw.Write("test.big");
                bw.Write(1);
                bw.Write(int.MaxValue - 7);
                bw.Write(new byte[16]);
            }

            hostile.Position = 0;
            Assert.Throws<InvalidDataException>(() => SaveFile.Read(hostile));
        }

        [Test]
        public void TheHeaderRecordsHowFarTheCityImportGot()
        {
            var file = new SaveFile { Header = new SaveHeader { Title = "Half", ImportStage = 3 } };
            using var stream = new MemoryStream();
            file.Write(stream);
            stream.Position = 0;
            Assert.That(SaveFile.Read(stream).Header.ImportStage, Is.EqualTo(3));

            var done = new SaveFile { Header = new SaveHeader { Title = "Whole" } };
            using var other = new MemoryStream();
            done.Write(other);
            other.Position = 0;
            Assert.That(SaveFile.Read(other).Header.ImportStage, Is.EqualTo(0));
        }

        static SaveHeader HeaderOf(SaveHeader header, Func<byte[], byte[]> change = null)
        {
            using var stream = new MemoryStream();
            new SaveFile { Header = header }.Write(stream);
            byte[] bytes = stream.ToArray();
            return SaveFile.Read(new MemoryStream(change == null ? bytes : change(bytes))).Header;
        }

        [Test]
        public void AnInterruptedImportsSaveKnowsTheLandmarksTheNewGamePlaced()
        {
            SaveHeader back = HeaderOf(new SaveHeader { ImportStage = 1, ImportLandmarks = new[] { 3, 7, 12 }, ImportLooks = LandmarkLooks.BeforeStreets });
            Assert.That(back.ImportStage, Is.EqualTo(1));
            Assert.That(back.ImportLandmarks, Is.EqualTo(new[] { 3, 7, 12 }));
            Assert.That(back.ImportLooks, Is.EqualTo(LandmarkLooks.BeforeStreets), "and which looks over them were done");
            Assert.That(HeaderOf(new SaveHeader { ImportStage = 4, ImportLooks = LandmarkLooks.All }).ImportLooks & LandmarkLooks.LinesOpened, Is.EqualTo(LandmarkLooks.LinesOpened), "and that lines were open that nothing had looked at");
            Assert.That(HeaderOf(new SaveHeader { ImportStage = 1, ImportLooks = (LandmarkLooks)0xFF }).ImportLooks, Is.EqualTo(LandmarkLooks.All), "what no build writes is dropped");
            Assert.That(HeaderOf(new SaveHeader { ImportLooks = LandmarkLooks.All }).ImportLooks, Is.EqualTo(LandmarkLooks.None), "no import is open");
            Assert.That(HeaderOf(new SaveHeader { ImportLandmarks = new[] { 3 } }).ImportLandmarks, Is.Empty, "no import is open");
            Assert.That(HeaderOf(new SaveHeader { ImportStage = 1, ImportLandmarks = new int[SaveHeader.MaxImportLandmarks + 1] }).ImportLandmarks, Is.Empty);

            // A header that ends after the stage, as an older build wrote it: the stage stands and no landmark is known.
            const int later = 4 + 1; // their count and the looks
            SaveHeader older = HeaderOf(new SaveHeader { ImportStage = 2 }, bytes =>
            {
                int length = BitConverter.ToInt32(bytes, 8);
                var cut = new byte[bytes.Length - later];
                Array.Copy(bytes, cut, 12 + length - later);
                Array.Copy(bytes, 12 + length, cut, 12 + length - later, bytes.Length - 12 - length);
                BitConverter.GetBytes(length - later).CopyTo(cut, 8);
                return cut;
            });
            Assert.That(older.ImportStage, Is.EqualTo(2));
            Assert.That(older.ImportLandmarks, Is.Empty);
            Assert.That(older.ImportLooks, Is.EqualTo(LandmarkLooks.None));
        }

        // ---- F79: number layers --------------------------------------------------

        static NumberLayerSet Set() => new NumberLayerSet(-1000f, -600f, 2000f, 1200f, 8f);

        [Test]
        public void AHugeLayerCountIsRefusedBeforeAnyLayerIsMade()
        {
            NumberLayerSet set = Set();
            byte[] hostile = Bytes(w => { w.Write(300_000); w.Write(new byte[64]); });
            Assert.Throws<InvalidDataException>(() => set.Read(Over(hostile)));
            Assert.That(set.Count, Is.EqualTo(0));
        }

        [Test]
        public void MoreLayersThanTheCapAreRefusedEvenWhenTheBytesHoldThem()
        {
            int count = NumberLayerSet.MaxLayers + 1;
            byte[] hostile = Bytes(w =>
            {
                w.Write(count);
                for (int i = 0; i < count; i++)
                {
                    var layer = new NumberLayer("layer " + i, NumberLayerKind.Saved, -1000f, -600f, 2000f, 1200f, 8f, 1);
                    layer.Write(w);
                }
            });
            Assert.Throws<InvalidDataException>(() => Set().Read(Over(hostile)));
        }

        [Test]
        public void ALayerSavedBeforeStillReadsBack()
        {
            NumberLayerSet source = Set();
            NumberLayer layer = source.GetOrCreate("test.saved", NumberLayerKind.Saved, 1);
            layer.Set(10, 10, 5f);
            byte[] bytes = Bytes(w => source.Write(w));
            NumberLayerSet target = Set();
            target.Read(Over(bytes));
            Assert.That(target.Get("test.saved").Get(10, 10), Is.EqualTo(5f).Within(1e-3f));
        }

        // ---- F55: politics payloads ----------------------------------------------

        [Test]
        public void APayloadLengthTheBytesCannotHoldIsRefused()
        {
            byte[] hostile = Bytes(w => { w.Write("some.payload"); w.Write(0x7FFFFFC7); });
            BinaryReader r = Over(hostile);
            Assert.Throws<InvalidDataException>(() => ProposalPayloads.Read(r, out _));
        }

        // ---- F89: plots.bin -------------------------------------------------------

        static string Folder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-limits-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        static void WritePlots(string folder, Action<BinaryWriter> body)
        {
            using FileStream file = File.Create(Path.Combine(folder, RealPlots.FileName));
            using var deflate = new DeflateStream(file, CompressionLevel.Fastest);
            using var w = new BinaryWriter(deflate);
            w.Write(0x4C50534Fu);
            w.Write(1);
            body(w);
        }

        [Test]
        public void APlotsFileWithAHugePlotCountIsRefused()
        {
            string folder = Folder();
            try
            {
                WritePlots(folder, w => { w.Write(0); w.Write(300_000_000); w.Write(new byte[64]); });
                Assert.Throws<InvalidDataException>(() => RealPlots.Load(folder));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void APlotWithAHugeRingIsRefusedWithoutAllocatingIt()
        {
            string folder = Folder();
            try
            {
                WritePlots(folder, w =>
                {
                    w.Write(0);
                    w.Write(1);
                    w.Write(1L);
                    w.Write((byte)0);
                    for (int i = 0; i < 7; i++) w.Write(0f);
                    w.Write(0x3FFFFFFF);
                });
                Assert.Throws<InvalidDataException>(() => RealPlots.Load(folder));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void APlotsFileThatEndsTooEarlyIsRefusedAsDamaged()
        {
            string folder = Folder();
            try
            {
                WritePlots(folder, w => { w.Write(0); w.Write(5); w.Write(1L); });
                Assert.Throws<InvalidDataException>(() => RealPlots.Load(folder));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void PlotsWrittenByTheGameReadBack()
        {
            string folder = Folder();
            try
            {
                var plot = new RealPlot { Id = 7, Area = 100f, Ring = new[] { 0f, 0f, 10f, 0f, 10f, 10f, 0f, 10f } };
                RealPlots.Write(Path.Combine(folder, RealPlots.FileName), new[] { plot }, new[] { "note" });
                var read = RealPlots.Load(folder, out var attributions);
                Assert.That(read.Count, Is.EqualTo(1));
                Assert.That(read[0].Ring.Length, Is.EqualTo(8));
                Assert.That(attributions, Is.EqualTo(new[] { "note" }));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // ---- F90: dams.bin --------------------------------------------------------

        static byte[] Dams(Action<BinaryWriter> body) => Bytes(w =>
        {
            w.Write(0x4D44534Fu);
            w.Write(2);
            body(w);
        });

        [Test]
        public void ADamsFileWithAHugeSiteCountIsRefused()
        {
            byte[] hostile = Dams(w => { w.Write(0x0FFFFFFF); w.Write(0L); });
            Assert.Throws<InvalidDataException>(() => OsmDams.Read(new MemoryStream(hostile)));
        }

        [Test]
        public void ADamWallWithAHugePointCountOrFewerThanTwoPointsIsRefused()
        {
            byte[] huge = Dams(w => { w.Write(1); w.Write(1L); w.Write("dam"); w.Write(""); w.Write(0x1FFFFFFF); });
            Assert.Throws<InvalidDataException>(() => OsmDams.Read(new MemoryStream(huge)));
            byte[] none = Dams(w => { w.Write(1); w.Write(1L); w.Write("dam"); w.Write(""); w.Write(0); w.Write(new byte[64]); });
            Assert.Throws<InvalidDataException>(() => OsmDams.Read(new MemoryStream(none)));
        }

        [Test]
        public void DamsWrittenByTheGameReadBack()
        {
            var site = new MapDamSite { OsmId = 5, Kind = "dam", Name = "Alqueva", Xs = new[] { 0f, 50f }, Zs = new[] { 0f, 10f }, ReservoirId = 9, FullLevel = 100f, FlowX = 0f, FlowZ = 1f };
            using var stream = new MemoryStream();
            OsmDams.Write(stream, new[] { site });
            stream.Position = 0;
            var sites = OsmDams.Read(stream);
            Assert.That(sites.Count, Is.EqualTo(1));
            Assert.That(sites[0].Xs.Length, Is.EqualTo(2));
        }

        [Test]
        public void AWallTooLongToPlotIsLeftAsALakeInsteadOfFreezingTheGame()
        {
            int n = 3000;
            var xs = new float[n];
            var zs = new float[n];
            for (int i = 0; i < n; i++)
            {
                xs[i] = i * 1.3f;
                zs[i] = (i % 2) * 3900f;
            }

            var site = new MapDamSite { OsmId = 1, Kind = "dam", Xs = xs, Zs = zs, ReservoirId = 1, FullLevel = 50f, FlowX = 0f, FlowZ = 1f };
            DamPlan plan = OsmDams.Plan(site, 4001, 4001, 0f, 0f, 1f, (i, j) => 0f, null);
            Assert.That(plan.Reason, Is.Not.Null.And.Not.Empty);
        }
    }
}
