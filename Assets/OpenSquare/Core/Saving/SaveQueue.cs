using System;
using System.Collections.Generic;
using System.Threading;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// Writes save files on a thread of their own (#798), so an autosave of a
    /// big city does not stop the game while it is packed and written. The
    /// city is still captured on the main thread, between ticks (that reads
    /// the simulation); only the writing waits here. Writes run one at a time
    /// in the order they were queued, so two saves to one slot never cross.
    /// The main thread hears how each went through <see cref="TakeFinished"/>.
    /// Plain C#, no Unity.
    /// </summary>
    public sealed class SaveQueue
    {
        /// <summary>One queued write: its file, and once done, how it went.</summary>
        public sealed class Job
        {
            internal Action Work;

            /// <summary>The file the save goes to.</summary>
            public string Path { get; internal set; }

            /// <summary>Anything the caller wants back with the result (the city's id, whether it was an autosave).</summary>
            public object Tag { get; internal set; }

            /// <summary>Why the write failed; null when it worked (or has not run yet).</summary>
            public Exception Error { get; internal set; }

            /// <summary>True once the write has run, well or not.</summary>
            public bool Done => m_Done;

            internal volatile bool m_Done;
        }

        readonly object m_Lock = new object();
        readonly Queue<Job> m_Waiting = new Queue<Job>();
        readonly List<Job> m_Finished = new List<Job>();
        Thread m_Thread;
        Job m_Running;

        /// <summary>Writes queued or running.</summary>
        public int Pending
        {
            get
            {
                lock (m_Lock) return m_Waiting.Count + (m_Running != null ? 1 : 0);
            }
        }

        /// <summary>
        /// Queues <paramref name="work"/> (the writing of the save to
        /// <paramref name="path"/>) to run on the writer thread after those
        /// already queued. It must not touch the simulation or Unity objects.
        /// </summary>
        public Job Enqueue(string path, Action work, object tag = null)
        {
            if (work == null) throw new ArgumentNullException(nameof(work));
            var job = new Job { Path = path, Work = work, Tag = tag };
            lock (m_Lock)
            {
                m_Waiting.Enqueue(job);
                if (m_Thread == null)
                {
                    m_Thread = new Thread(Run) { IsBackground = true, Name = "OpenSquare saves" };
                    m_Thread.Start();
                }
                else
                {
                    Monitor.PulseAll(m_Lock);
                }
            }

            return job;
        }

        /// <summary>
        /// Waits until <paramref name="job"/> has run, or until every queued
        /// write has when it is null: before a save is read or listed, and
        /// before the game quits. False when <paramref name="timeoutMs"/> ran
        /// out first (-1: no limit).
        /// </summary>
        public bool Wait(Job job = null, int timeoutMs = -1)
        {
            DateTime until = timeoutMs < 0 ? DateTime.MaxValue : DateTime.UtcNow.AddMilliseconds(timeoutMs);
            lock (m_Lock)
            {
                while (job != null ? !job.Done : m_Waiting.Count > 0 || m_Running != null)
                {
                    if (timeoutMs < 0)
                    {
                        Monitor.Wait(m_Lock);
                        continue;
                    }

                    TimeSpan left = until - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) return false;
                    Monitor.Wait(m_Lock, left);
                }
            }

            return true;
        }

        /// <summary>The writes finished since the last call, in the order they ran; for the main thread (each frame: nothing allocated when none).</summary>
        public IReadOnlyList<Job> TakeFinished()
        {
            lock (m_Lock)
            {
                if (m_Finished.Count == 0) return Array.Empty<Job>();
                var done = m_Finished.ToArray();
                m_Finished.Clear();
                return done;
            }
        }

        void Run()
        {
            while (true)
            {
                Job job;
                lock (m_Lock)
                {
                    while (m_Waiting.Count == 0) Monitor.Wait(m_Lock);
                    job = m_Running = m_Waiting.Dequeue();
                }

                try
                {
                    job.Work();
                }
                catch (Exception e)
                {
                    job.Error = e;
                }

                lock (m_Lock)
                {
                    job.Work = null; // the captured city can go
                    job.m_Done = true;
                    m_Running = null;
                    m_Finished.Add(job);
                    Monitor.PulseAll(m_Lock);
                }
            }
        }
    }
}
