using System.Collections.Generic;
using OpenSquare.Core.Rendering;
using UnityEngine;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// Instances of one mesh that stand still, drawn instanced chunk by chunk (issue #1124):
    /// sorted once into map chunks and regions (<see cref="InstanceChunks"/>), with each
    /// batch's bounds worked out then, not every frame. Each frame only the chunks in a
    /// camera's view are drawn, a far region as a whole in a few batches, and nothing
    /// farther than the distance asked for. Unity culls each batch by its bounds too, so a
    /// chunk out of a shadow cascade is not drawn into it.
    /// </summary>
    public sealed class ChunkedInstances
    {
        const int Batch = 1023;

        /// <summary>Nearer than this to the camera a region is drawn chunk by chunk, metres; farther, whole.</summary>
        public const float RegionFrom = 2000f;

        struct Run
        {
            public int Start, Count;
            public Bounds Bounds;
        }

        struct Group
        {
            public Bounds Bounds;
            public int FirstRun, RunCount;
        }

        readonly InstanceChunks m_Chunks = new InstanceChunks();
        readonly List<float> m_X = new List<float>(), m_Z = new List<float>();
        readonly List<(int start, int count)> m_Split = new List<(int start, int count)>();
        Matrix4x4[] m_Matrices = System.Array.Empty<Matrix4x4>();
        readonly List<Run> m_Runs = new List<Run>();
        readonly List<Group> m_ChunkGroups = new List<Group>();
        readonly List<Group> m_RegionGroups = new List<Group>();
        readonly List<(int firstChunk, int chunkCount)> m_RegionChunks = new List<(int, int)>();

        /// <summary>How many instances it holds.</summary>
        public int Count { get; private set; }

        /// <summary>How many batches it drew in the last <see cref="Draw"/> (for the timings and tests).</summary>
        public int BatchesDrawn { get; private set; }

        /// <summary>
        /// Takes these instances of <paramref name="mesh"/> (its bounds size each batch's), sorted
        /// into chunks by where each stands. The list is copied: the caller may clear it.
        /// </summary>
        public void Set(Mesh mesh, List<Matrix4x4> matrices)
        {
            Count = matrices.Count;
            m_X.Clear();
            m_Z.Clear();
            foreach (Matrix4x4 m in matrices)
            {
                m_X.Add(m.m03);
                m_Z.Add(m.m23);
            }

            m_Chunks.Group(m_X, m_Z, Count);
            if (m_Matrices.Length != Count) m_Matrices = new Matrix4x4[Count];
            int[] order = m_Chunks.Order;
            for (int i = 0; i < Count; i++) m_Matrices[i] = matrices[order[i]];

            m_Runs.Clear();
            m_ChunkGroups.Clear();
            m_RegionGroups.Clear();
            m_RegionChunks.Clear();
            if (mesh == null) return;
            foreach (InstanceChunks.Chunk chunk in m_Chunks.Chunks) m_ChunkGroups.Add(MakeGroup(mesh, chunk.Start, chunk.Count));
            foreach (InstanceChunks.Region region in m_Chunks.Regions)
            {
                m_RegionGroups.Add(MakeGroup(mesh, region.Start, region.Count));
                m_RegionChunks.Add((region.FirstChunk, region.ChunkCount));
            }
        }

        /// <summary>Empties it.</summary>
        public void Clear()
        {
            Count = 0;
            m_Runs.Clear();
            m_ChunkGroups.Clear();
            m_RegionGroups.Clear();
            m_RegionChunks.Clear();
        }

        Group MakeGroup(Mesh mesh, int start, int count)
        {
            m_Split.Clear();
            InstanceChunks.Batches(start, count, Batch, m_Split);
            var group = new Group { FirstRun = m_Runs.Count, RunCount = m_Split.Count };
            for (int i = 0; i < m_Split.Count; i++)
            {
                (int s, int n) = m_Split[i];
                Bounds bounds = InstanceBounds.Of(mesh, m_Matrices, s, n);
                m_Runs.Add(new Run { Start = s, Count = n, Bounds = bounds });
                if (i == 0) group.Bounds = bounds;
                else group.Bounds.Encapsulate(bounds);
            }

            return group;
        }

        /// <summary>
        /// Draws the instances in view this frame, with <paramref name="parameters"/> (its world
        /// bounds set batch by batch), none farther than <paramref name="maxDistance"/> metres
        /// from the camera.
        /// </summary>
        public void Draw(RenderParams parameters, Mesh mesh, int subMesh, float maxDistance = float.PositiveInfinity)
        {
            BatchesDrawn = 0;
            if (Count == 0 || mesh == null) return;
            for (int r = 0; r < m_RegionGroups.Count; r++)
            {
                Group region = m_RegionGroups[r];
                if (!ViewCulling.InView(region.Bounds)) continue;
                float distance = ViewCulling.Distance(region.Bounds);
                if (distance > maxDistance) continue;
                if (distance > RegionFrom)
                {
                    DrawRuns(parameters, mesh, subMesh, region);
                    continue;
                }

                (int firstChunk, int chunkCount) = m_RegionChunks[r];
                for (int c = firstChunk; c < firstChunk + chunkCount; c++)
                {
                    Group chunk = m_ChunkGroups[c];
                    if (!ViewCulling.InView(chunk.Bounds) || ViewCulling.Distance(chunk.Bounds) > maxDistance) continue;
                    DrawRuns(parameters, mesh, subMesh, chunk);
                }
            }
        }

        void DrawRuns(RenderParams parameters, Mesh mesh, int subMesh, in Group group)
        {
            for (int i = group.FirstRun; i < group.FirstRun + group.RunCount; i++)
            {
                Run run = m_Runs[i];
                parameters.worldBounds = run.Bounds;
                GraphicsGuard.RenderMeshInstanced(parameters, mesh, subMesh, m_Matrices, run.Count, run.Start);
                BatchesDrawn++;
            }
        }
    }
}
