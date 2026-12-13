using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>How bad an audit finding is (issue #1098). Developer output, never shown to players.</summary>
    public enum AuditSeverity : byte
    {
        /// <summary>Worth knowing: a dead end at the map's edge, a segment under 8 m.</summary>
        Info,

        /// <summary>Probably wrong: a lane traffic cannot leave, a road floating over the ground.</summary>
        Warning,

        /// <summary>Certainly wrong: two roads crossing on the level with no junction, a curve that is NaN.</summary>
        Error,
    }

    /// <summary>One finding of the network audit: a line of audit.tsv.</summary>
    public struct AuditIssue
    {
        public string Kind;
        public AuditSeverity Severity;

        /// <summary>The entity's index (a road segment's or node's), or -1.</summary>
        public int Entity;

        public float X, Y, Z;
        public string Detail;

        public AuditIssue(string kind, AuditSeverity severity, int entity, float x, float y, float z, string detail)
        {
            Kind = kind;
            Severity = severity;
            Entity = entity;
            X = x;
            Y = y;
            Z = z;
            Detail = detail;
        }
    }

    /// <summary>A finding kept for clustering: its kind's id in an <see cref="AuditTally"/>, its severity and where it is.</summary>
    public struct AuditPoint
    {
        public int Kind;
        public AuditSeverity Severity;
        public float X, Z;

        public AuditPoint(int kind, AuditSeverity severity, float x, float z)
        {
            Kind = kind;
            Severity = severity;
            X = x;
            Z = z;
        }
    }

    /// <summary>The audit's tab-separated lines: kind, severity, entity, x, y, z, detail. Plain invariant text.</summary>
    public static class AuditTsv
    {
        public const string Header = "kind\tseverity\tentity\tx\ty\tz\tdetail";

        public static string Line(in AuditIssue issue) => string.Format(CultureInfo.InvariantCulture,
            "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6}",
            Clean(issue.Kind), SeverityName(issue.Severity), issue.Entity, issue.X, issue.Y, issue.Z, Clean(issue.Detail));

        /// <summary>The text with tabs and line breaks turned into spaces, so a line stays one line of seven columns.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.IndexOfAny(Breaks) < 0) return text;
            char[] chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] == '\t' || chars[i] == '\r' || chars[i] == '\n') chars[i] = ' ';
            }

            return new string(chars);
        }

        static readonly char[] Breaks = { '\t', '\r', '\n' };

        public static string SeverityName(AuditSeverity severity) => severity switch
        {
            AuditSeverity.Error => "error",
            AuditSeverity.Warning => "warning",
            _ => "info",
        };

        /// <summary>What a finding weighs when clusters are ranked: an error counts as sixteen notes.</summary>
        public static int Weight(AuditSeverity severity) => severity switch
        {
            AuditSeverity.Error => 16,
            AuditSeverity.Warning => 4,
            _ => 1,
        };
    }

    /// <summary>How many findings of each kind and severity: the counts in summary.txt.</summary>
    public sealed class AuditTally
    {
        readonly Dictionary<string, int> m_Ids = new Dictionary<string, int>();
        readonly List<string> m_Kinds = new List<string>();
        readonly List<int[]> m_Counts = new List<int[]>();

        public int Total { get; private set; }

        /// <summary>The kind's id, made on first use.</summary>
        public int Id(string kind)
        {
            if (m_Ids.TryGetValue(kind, out int id)) return id;
            id = m_Kinds.Count;
            m_Ids.Add(kind, id);
            m_Kinds.Add(kind);
            m_Counts.Add(new int[3]);
            return id;
        }

        /// <summary>Counts one finding; returns its kind's id.</summary>
        public int Add(string kind, AuditSeverity severity)
        {
            int id = Id(kind);
            m_Counts[id][(int)severity]++;
            Total++;
            return id;
        }

        public string KindName(int id) => id >= 0 && id < m_Kinds.Count ? m_Kinds[id] : "?";

        public int Count(string kind)
        {
            if (!m_Ids.TryGetValue(kind, out int id)) return 0;
            int[] c = m_Counts[id];
            return c[0] + c[1] + c[2];
        }

        public int Count(string kind, AuditSeverity severity) => m_Ids.TryGetValue(kind, out int id) ? m_Counts[id][(int)severity] : 0;

        /// <summary>Every kind with its counts, the most frequent first (ties by name).</summary>
        public List<(string kind, int info, int warning, int error)> Rows()
        {
            var rows = new List<(string kind, int info, int warning, int error)>();
            for (int i = 0; i < m_Kinds.Count; i++)
            {
                rows.Add((m_Kinds[i], m_Counts[i][0], m_Counts[i][1], m_Counts[i][2]));
            }

            rows.Sort((a, b) =>
            {
                int byCount = (b.info + b.warning + b.error).CompareTo(a.info + a.warning + a.error);
                return byCount != 0 ? byCount : string.CompareOrdinal(a.kind, b.kind);
            });
            return rows;
        }
    }
}
