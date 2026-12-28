using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A straddled monorail over what is wider than its ordinary beam (#1765): no pier stands in a shipping channel, narrow
    /// water or a railway it crosses. Up to <see cref="BridgeRules.TrackBeamSpan"/> it runs on a longer, deeper steel
    /// beam, as Osaka's; further, or where the player chose a design, a bridge stands under its beams, as Chongqing's and
    /// Putrajaya's. A suspended monorail hangs under its beam, so no bridge can carry it. Unity-free.
    /// </summary>
    public static class MonorailBridges
    {
        /// <summary>The depth of its ordinary beam from the running surface, metres, as it is drawn (Osaka's is 1.5 m).</summary>
        public const float BeamDepth = 1.5f;

        /// <summary>Times the line is raised for the depth its bridges turn out to need.</summary>
        const int Rounds = 8;

        // TRANSLATORS: why a monorail whose cars hang under the beam cannot have a bridge of a chosen design; shown by the cursor in the monorail tool
        public static readonly string HangsUnder = Translations.Mark("This monorail hangs under its beam: no bridge can carry it. Let the game choose its piers.");

        // TRANSLATORS: why a monorail with a bridge of a chosen design cannot start or end on another monorail's beam
        public static readonly string OwnEnds = Translations.Mark("A monorail with a bridge of a chosen design needs stations of its own at both ends.");

        /// <summary>The width of the deck its two beams lie on, metres: they and the room of its trains to each side.</summary>
        public static float DeckWidth(MonorailType type) => type.BeamGaugeM + 2f;

        /// <summary>
        /// The line <paramref name="first"/> laid out without regard to what is below, laid again
        /// (<paramref name="lay"/>) with its piers out of the gaps and high enough over them, and its bridges with their
        /// price (<see cref="MonorailLayout.Bridges"/>). <paramref name="survey"/> gives a line's running surface, the
        /// ground and the water along it; <paramref name="crossed"/> the railways it crosses, and <paramref name="under"/>
        /// the roads and tracks a bridge must clear with its deck and piers, which ask for none. What the line passes under in
        /// a tunnel (#1679) asks for no bridge.
        /// </summary>
        public static MonorailLayout Span(MonorailType type, MonorailLayout first, Func<IReadOnlyList<LineGap>, MonorailLayout> lay, Func<MonorailLayout, IReadOnlyList<BridgeStation>> survey,
            IReadOnlyList<BridgeObstacle> crossed, IReadOnlyList<BridgeObstacle> under, in BridgeAsk ask, int year, BridgeRules rules = null)
        {
            if (type == null || first == null || !first.Ok) return first;
            if (type.Suspended)
            {
                if (ask.Chosen) first.Problem = HangsUnder;
                return first;
            }

            rules ??= BridgeRules.Current;
            IReadOnlyList<BridgeStation> line = survey(first);
            float tunnelFrom = MonorailTunnels.TunnelFrom(type);
            var below = new List<BridgeObstacle>();
            if (crossed != null) below.AddRange(NotOverTunnel(line, crossed, tunnelFrom));
            if (under != null) under = NotOverTunnel(line, under, tunnelFrom);
            line = WithoutWaterOver(line, tunnelFrom);
            BridgeDesigner.AddWater(line, rules, below);
            List<LineGap> gaps = LineBridgePlanner.Gaps(below, Stops(first), rules);
            if (gaps.Count == 0) return first;
            for (int i = 0; i < gaps.Count; i++)
            {
                LineGap g = gaps[i];
                g.TrackBeam = !ask.Chosen && g.Length > type.MaxSpanM + 1e-3f && g.Length <= rules.TrackBeamSpan + 1e-3f;
                g.Deck = ask.Chosen || (g.Length > type.MaxSpanM + 1e-3f && !g.TrackBeam);
                gaps[i] = g;
            }

            if (under != null) below.AddRange(under);
            BridgeWish wish = ask.Wish(BridgeLoads.Monorail, year);
            MonorailLayout layout = first;
            for (int round = 0; round < Rounds; round++)
            {
                layout = lay(gaps);
                if (!layout.Ok) return layout;
                line = survey(layout);
                var plan = new LineBridgePlan();
                BridgeIssue? low = null;
                for (int i = 0; i < gaps.Count; i++)
                {
                    LineGap g = gaps[i];
                    float by = LineBridgePlanner.Over(line, below, g, BeamDepth, DeckWidth(type), wish, rules, plan, out float at);
                    if (by <= OverheadClearance.Tolerance) continue;
                    g.Least = Math.Max(g.Least, BridgeDesigner.DeckAt(line, at) + by + 0.05f);
                    gaps[i] = g;
                    if (low == null || by > low.Value.Short) low = new BridgeIssue { Kind = BridgeIssueKind.LowClearance, At = at, Short = by, Over = Below(below, at) };
                }

                if (low != null && round == Rounds - 1 && plan.Issue == null) plan.Issue = low;
                if (low != null && plan.Issue == null) continue;
                if (plan.Pieces.Count > 0) layout.Bridges = plan;
                layout.Problem = plan.Problem;
                return layout;
            }

            return layout;
        }

        static bool InTunnel(in BridgeStation s, float tunnelFrom) => s.Ground - s.Deck >= tunnelFrom - 1e-3f;

        /// <summary>The obstacles that the line does not pass under in a tunnel.</summary>
        static List<BridgeObstacle> NotOverTunnel(IReadOnlyList<BridgeStation> line, IReadOnlyList<BridgeObstacle> obstacles, float tunnelFrom)
        {
            var left = new List<BridgeObstacle>(obstacles.Count);
            foreach (BridgeObstacle o in obstacles)
            {
                int nearest = 0;
                bool tunnel = false;
                float middle = (o.From + o.To) * 0.5f;
                for (int i = 0; i < line.Count; i++)
                {
                    if (Math.Abs(line[i].Along - middle) < Math.Abs(line[nearest].Along - middle)) nearest = i;
                    tunnel |= line[i].Along >= o.From && line[i].Along <= o.To && InTunnel(line[i], tunnelFrom);
                }

                if (!tunnel && !InTunnel(line[nearest], tunnelFrom)) left.Add(o);
            }

            return left;
        }

        /// <summary>
        /// The line with every water it passes under in a tunnel left out, from shore to shore: a line that dives under a river
        /// stays under it, and what is too shallow there is the tunnel's to refuse.
        /// </summary>
        static IReadOnlyList<BridgeStation> WithoutWaterOver(IReadOnlyList<BridgeStation> line, float tunnelFrom)
        {
            BridgeStation[] dry = null;
            for (int i = 0; i < line.Count; i++)
            {
                if (!line[i].Wet) continue;
                int shore = i;
                bool tunnel = false;
                for (; i < line.Count && line[i].Wet; i++) tunnel |= InTunnel(line[i], tunnelFrom);
                if (!tunnel) continue;
                dry ??= new List<BridgeStation>(line).ToArray();
                for (int k = shore; k < i; k++) dry[k].Water = float.NaN;
            }

            return dry ?? line;
        }

        /// <summary>Metres along a line of each of its stations.</summary>
        static List<float> Stops(MonorailLayout layout)
        {
            var stops = new List<float>();
            float along = 0f;
            for (int i = 0; i < layout.Supports.Count; i++)
            {
                MonorailSupport s = layout.Supports[i];
                if (i > 0)
                {
                    float dx = s.X - layout.Supports[i - 1].X, dz = s.Z - layout.Supports[i - 1].Z;
                    along += (float)Math.Sqrt(dx * dx + dz * dz);
                }

                if (s.Station) stops.Add(along);
            }

            return stops;
        }

        static ObstacleKind Below(List<BridgeObstacle> obstacles, float at)
        {
            ObstacleKind kind = ObstacleKind.Water;
            float top = float.MinValue;
            foreach (BridgeObstacle o in obstacles)
            {
                if (at < o.From - 5f || at > o.To + 5f || o.Top <= top) continue;
                top = o.Top;
                kind = o.Kind;
            }

            return kind;
        }
    }
}
