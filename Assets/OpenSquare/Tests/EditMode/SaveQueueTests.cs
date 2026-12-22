using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Saving;

namespace OpenSquare.Tests
{
    /// <summary>Save files written off the main thread (#798): order, waiting, failures. Plain C#.</summary>
    public class SaveQueueTests
    {
        [Test]
        public void WritesRunOffTheCallersThreadOneAtATimeInOrder()
        {
            var queue = new SaveQueue();
            var order = new List<int>();
            var threads = new List<int>();
            int running = 0, most = 0;
            for (int i = 0; i < 5; i++)
            {
                int n = i;
                queue.Enqueue("slot", () =>
                {
                    int now = Interlocked.Increment(ref running);
                    lock (order)
                    {
                        most = Math.Max(most, now);
                        order.Add(n);
                        threads.Add(Thread.CurrentThread.ManagedThreadId);
                    }

                    Thread.Sleep(5);
                    Interlocked.Decrement(ref running);
                });
            }

            Assert.That(queue.Wait(timeoutMs: 10_000), Is.True);
            Assert.That(order, Is.EqualTo(new[] { 0, 1, 2, 3, 4 }), "in the order queued");
            Assert.That(most, Is.EqualTo(1), "never two at once");
            Assert.That(threads, Has.No.Member(Thread.CurrentThread.ManagedThreadId), "not on the caller's thread");
            Assert.That(queue.Pending, Is.EqualTo(0));
            IReadOnlyList<SaveQueue.Job> done = queue.TakeFinished();
            Assert.That(done.Count, Is.EqualTo(5));
            Assert.That(done.All(j => j.Done && j.Error == null));
            Assert.That(queue.TakeFinished(), Is.Empty, "each told once");
        }

        [Test]
        public void TheCallerGoesOnWhileTheWriteRunsAndCanWaitForIt()
        {
            var queue = new SaveQueue();
            using var gate = new ManualResetEventSlim(false);
            SaveQueue.Job job = queue.Enqueue("slot", () => gate.Wait(10_000), tag: "city");
            Assert.That(job.Done, Is.False, "the caller is not held up");
            Assert.That(queue.Pending, Is.EqualTo(1));
            Assert.That(queue.Wait(job, timeoutMs: 50), Is.False, "still writing");
            gate.Set();
            Assert.That(queue.Wait(job, timeoutMs: 10_000), Is.True);
            Assert.That(job.Done && job.Tag as string == "city");
        }

        [Test]
        public void AFailedWriteIsReportedAndTheNextStillRuns()
        {
            var queue = new SaveQueue();
            SaveQueue.Job bad = queue.Enqueue("a", () => throw new IOException("disk full"));
            bool second = false;
            SaveQueue.Job good = queue.Enqueue("b", () => second = true);
            Assert.That(queue.Wait(timeoutMs: 10_000), Is.True);
            Assert.That(bad.Error, Is.InstanceOf<IOException>());
            Assert.That(bad.Error.Message, Is.EqualTo("disk full"));
            Assert.That(good.Error, Is.Null);
            Assert.That(second, Is.True);
            Assert.That(queue.TakeFinished(), Is.EqualTo(new[] { bad, good }));
        }

        /// <summary>A real save written by the queue reads back whole; the file the queue wrote is the one a load opens.</summary>
        [Test]
        public void ASaveWrittenByTheQueueReadsBack()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-savequeue-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(folder, "city" + SaveFile.Extension);
                var file = new SaveFile { Header = new SaveHeader { Title = "City", GameVersion = "0.1.0", CityId = "c1" } };
                file.Chunks.Add(new SaveChunk("test.chunk", 1, new byte[] { 1, 2, 3 }));
                var queue = new SaveQueue();
                SaveQueue.Job job = queue.Enqueue(path, () => file.WriteFile(path));
                Assert.That(queue.Wait(job, 10_000), Is.True);
                Assert.That(job.Error, Is.Null);
                SaveFile back = SaveFile.ReadFile(path);
                Assert.That(back.Header.Title, Is.EqualTo("City"));
                Assert.That(back.Chunks[0].Data, Is.EqualTo(new byte[] { 1, 2, 3 }));
                Assert.That(File.Exists(path + ".tmp"), Is.False, "the temporary file was swapped in");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
