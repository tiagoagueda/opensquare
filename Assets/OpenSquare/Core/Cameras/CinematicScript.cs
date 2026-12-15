using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Cameras
{
    /// <summary>
    /// A camera path written as a text file, for scripted shots and the trailer (issues #851, #850).
    /// <c>-oscinematic file</c> loads it into the cinematic camera (<c>CinematicScriptRunner</c>),
    /// which plays it as <c>cinematic play</c> would. Unity-free, so <c>CinematicScriptTests</c> run in .NET.
    ///
    /// One line a step; <c>#</c> starts a comment. <c>key x z yaw distance [tilt] [seconds]</c> adds
    /// a keyframe: the focus point in metres from the map's start point (or, with <c>-oscinematicat</c>, in map
    /// coordinates), the yaw and the tilt in degrees (the same numbers as <c>-oscamera</c>), the distance in metres, and the seconds since the
    /// previous keyframe (<see cref="CinematicPath.DefaultGap"/> when left out; the first keyframe's
    /// is ignored). <c>loop</c> closes the path; <c>city</c> lets the city run while it plays.
    /// </summary>
    public sealed class CinematicScript
    {
        /// <summary>A keyframe and the seconds that follow the one before it.</summary>
        public struct Step
        {
            public CinematicKey Key;
            public float Gap;
        }

        readonly List<Step> m_Steps = new List<Step>();
        readonly List<string> m_Errors = new List<string>();

        public IReadOnlyList<Step> Steps => m_Steps;

        /// <summary>Why a line was refused, each with its line number. Empty when the file read cleanly.</summary>
        public IReadOnlyList<string> Errors => m_Errors;

        public bool Loop { get; private set; }

        public bool CityRuns { get; private set; }

        /// <summary>The path's length, loop's way back left out.</summary>
        public float Duration
        {
            get
            {
                float total = 0f;
                for (int i = 1; i < m_Steps.Count; i++)
                {
                    total += m_Steps[i].Gap;
                }

                return total;
            }
        }

        public static CinematicScript Parse(string text)
        {
            var script = new CinematicScript();
            string[] lines = (text ?? string.Empty).Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int hash = line.IndexOf('#');
                if (hash >= 0)
                {
                    line = line.Substring(0, hash);
                }

                string[] words = line.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0)
                {
                    script.Line(i + 1, words);
                }
            }

            if (script.m_Steps.Count < 2 && script.m_Errors.Count == 0)
            {
                script.m_Errors.Add("A path needs at least two key lines.");
            }

            return script;
        }

        /// <summary>
        /// Puts the steps into <paramref name="path"/> (cleared first), as many as it holds. Keys are
        /// written on the map's plan, so <paramref name="groundAt"/> (x, z to the ground's height, when
        /// given) sets each one's height; <paramref name="offsetX"/> and <paramref name="offsetZ"/> move every key
        /// (the start point, for keys written relative to it).
        /// </summary>
        public void FillPath(CinematicPath path, Func<float, float, float> groundAt = null, float offsetX = 0f, float offsetZ = 0f)
        {
            path.Clear();
            for (int i = 0; i < m_Steps.Count; i++)
            {
                CinematicKey key = m_Steps[i].Key;
                key.X += offsetX;
                key.Z += offsetZ;
                if (groundAt != null)
                {
                    key.Y = groundAt(key.X, key.Z);
                }

                if (!path.Add(key, m_Steps[i].Gap))
                {
                    break;
                }
            }

            path.Loop = Loop;
        }

        void Line(int number, string[] words)
        {
            switch (words[0].ToLowerInvariant())
            {
                case "loop":
                    Loop = true;
                    return;
                case "city":
                    CityRuns = true;
                    return;
                case "key":
                    AddKey(number, words);
                    return;
                default:
                    m_Errors.Add($"Line {number}: unknown step '{words[0]}' (key, loop or city).");
                    return;
            }
        }

        void AddKey(int number, string[] words)
        {
            if (words.Length < 5 || words.Length > 7)
            {
                m_Errors.Add($"Line {number}: key needs x z yaw distance, then an optional tilt and seconds.");
                return;
            }

            var v = new float[words.Length - 1];
            for (int i = 0; i < v.Length; i++)
            {
                if (!float.TryParse(words[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])
                    || float.IsNaN(v[i]) || float.IsInfinity(v[i]))
                {
                    m_Errors.Add($"Line {number}: '{words[i + 1]}' is not a number.");
                    return;
                }
            }

            if (v[3] <= 0f)
            {
                m_Errors.Add($"Line {number}: the distance must be above zero.");
                return;
            }

            float gap = v.Length > 5 ? v[5] : CinematicPath.DefaultGap;
            if (v.Length > 5 && (gap < CinematicPath.MinGap || gap > CinematicPath.MaxGap))
            {
                m_Errors.Add($"Line {number}: the seconds must be {CinematicPath.MinGap} to {CinematicPath.MaxGap}.");
                return;
            }

            if (m_Steps.Count >= CinematicPath.MaxKeys)
            {
                m_Errors.Add($"Line {number}: a path holds {CinematicPath.MaxKeys} keys at most.");
                return;
            }

            m_Steps.Add(new Step
            {
                Key = new CinematicKey { X = v[0], Y = 0f, Z = v[1], Yaw = v[2], Distance = v[3], Tilt = v.Length > 4 ? v[4] : 0f },
                Gap = gap,
            });
        }
    }
}
