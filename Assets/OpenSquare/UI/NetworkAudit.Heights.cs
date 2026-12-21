using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    /// <summary>
    /// heights.tsv (#1238): for each segment with a floating-above-ground, buried-below-ground or heights-off-ground finding, and
    /// the segments within <see cref="HeightsReach"/> of it, its heights along its centre line and whose kept bed the ground there
    /// is (<see cref="RoadNetworkEditor.KeptNear"/>), so a road in the air or under the ground can be traced to the road whose
    /// grading put the ground there.
    /// </summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>How far round a finding's segment its neighbours are written too, metres.</summary>
        const float HeightsReach = 30f;

        /// <summary>Metres between the points written along a segment.</summary>
        const float HeightsStep = 4f;

        /// <summary>The header of heights.tsv.</summary>
        public const string HeightsHeader = "finding\tsegment\tmode\tclass\tstart_y\tend_y\tpoints";

        /// <summary>The segments with a heights finding, by the audit's number, and the findings' kinds.</summary>
        readonly SortedDictionary<int, string> m_HeightFindings = new SortedDictionary<int, string>();

        void NoteHeights(int s, string kind)
        {
            m_HeightFindings[s] = m_HeightFindings.TryGetValue(s, out string had) ? had + "," + kind : kind;
        }

        void WriteHeights()
        {
            if (m_HeightFindings.Count == 0 || m_Map == null) return;
            var written = new SortedDictionary<int, string>();
            foreach (KeyValuePair<int, string> finding in m_HeightFindings)
            {
                written[finding.Key] = finding.Value;
                float4 box = Grown(m_Seg[finding.Key].Curve.BoundsXZ(), HeightsReach);
                for (int s = 0; s < m_SegmentCount; s++)
                {
                    if (!written.ContainsKey(s) && Meets(m_Seg[s].Curve.BoundsXZ(), box)) written[s] = "near " + m_SegEntity[finding.Key].Index;
                }
            }

            int lines = 0;
            try
            {
                using var tsv = new StreamWriter(Path.Combine(m_Folder, "heights.tsv"), false, new UTF8Encoding(false), 1 << 16);
                tsv.WriteLine(HeightsHeader);
                var text = new StringBuilder();
                foreach (KeyValuePair<int, string> line in written)
                {
                    RoadSegment seg = m_Seg[line.Key];
                    List<(Entity Segment, KeptBeds.Strip Strip)> kept = RoadNetworkEditor.KeptNear(m_Em, Grown(seg.Curve.BoundsXZ(), 10f));
                    text.Clear();
                    float length = math.max(seg.Length, 0.1f);
                    int n = math.max(2, (int)math.ceil(length / HeightsStep) + 1);
                    for (int k = 0; k < n; k++)
                    {
                        float3 p = seg.Curve.Position(k / (float)(n - 1));
                        if (k > 0) text.Append(' ');
                        text.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2:0.00},{3:0.00},", p.x, p.z, p.y, m_Map.HeightAt(p.xz)));
                        text.Append(Owners(kept, p.xz));
                    }

                    tsv.WriteLine(string.Join("\t", line.Value, m_SegEntity[line.Key].Index.ToString(CultureInfo.InvariantCulture), seg.Vertical.ToString(),
                        m_SegClass[line.Key].ToString(), seg.Curve.A.y.ToString("0.00", CultureInfo.InvariantCulture),
                        seg.Curve.D.y.ToString("0.00", CultureInfo.InvariantCulture), text.ToString()));
                    lines++;
                }
            }
            catch (Exception e)
            {
                Debug.LogError(LogPrefix + "cannot write heights.tsv: " + e.Message);
            }

            Line("Heights in heights.tsv: {0} segments, {1} with a floating, buried or heights-off-ground finding and those within {2} m", lines, m_HeightFindings.Count, HeightsReach);
        }

        /// <summary>The kept beds whose flat a point lies on, furthest inside first, as segment:bed or segment:deck joined by '+'; "none" for none.</summary>
        static string Owners(List<(Entity Segment, KeptBeds.Strip Strip)> kept, float2 p)
        {
            var on = new List<(float inside, string name)>();
            foreach ((Entity segment, KeptBeds.Strip strip) in kept)
            {
                float best = float.MaxValue;
                for (int k = 1; k < strip.X.Length; k++)
                {
                    float d = CorridorShape.Locate(p.x, p.y, strip.X[k - 1], strip.Z[k - 1], strip.X[k], strip.Z[k], k == 1, k == strip.X.Length - 1,
                        out float _, out float past, out float _);
                    if (past <= 0f) best = math.min(best, d);
                }

                float inside = best - strip.HalfWidth;
                if (inside <= KeptBeds.Margin) on.Add((inside, segment.Index.ToString(CultureInfo.InvariantCulture) + (strip.Deck ? ":deck" : ":bed")));
            }

            if (on.Count == 0) return "none";
            on.Sort((a, b) => a.inside.CompareTo(b.inside) != 0 ? a.inside.CompareTo(b.inside) : string.CompareOrdinal(a.name, b.name));
            var names = new string[on.Count];
            for (int i = 0; i < on.Count; i++) names[i] = on[i].name;
            return string.Join("+", names);
        }

        static float4 Grown(float4 box, float by) => new float4(box.xy - by, box.zw + by);

        static bool Meets(float4 a, float4 b) => a.x <= b.z && a.z >= b.x && a.y <= b.w && a.w >= b.y;
    }
}
