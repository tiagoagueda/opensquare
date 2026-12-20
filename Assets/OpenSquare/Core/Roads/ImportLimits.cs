using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// What the city import does with a motorway or trunk piece the road editor refuses for a limit (#1238), free of
    /// Unity. Refused, one such piece cut every route along its road. So the import first adjusts it (moves the pier,
    /// raises the bridge, bridges the water) and, where that is not enough, builds it as mapped with a warning
    /// (<c>import-built-over-limit</c>). One rule is never eased: a deck keeps at least <see cref="LeastHeadroom"/>
    /// over the lanes under it. A road the player draws keeps every rule.
    /// </summary>
    public static class ImportLimits
    {
        /// <summary>The least headroom an imported deck may leave over the road under it when built over its limit, metres: cars and vans pass.</summary>
        public const float LeastHeadroom = 3f;

        /// <summary>A crossing this little short of its clearance is rounding between the planned and the built height, metres.</summary>
        public const float Rounding = OverheadClearance.Tolerance;

        /// <summary>
        /// The most a bridge is raised for boats alone, metres. Wide water asks up to 45 m of headroom, which a bridge mapped
        /// low never had: past this it is built as mapped, and only boats that fit pass under it.
        /// </summary>
        public const float MostForBoats = 6f;

        /// <summary>How much more than it lacks a bridge is raised, metres.</summary>
        public const float RaiseMargin = 0.1f;

        /// <summary>The most the ground of a road is lowered to pass under a deck already built, metres.</summary>
        public const float MostUnderDeck = 9f;

        /// <summary>Whether a road of this class is built whatever limit it breaks: a motorway, a trunk road, or a slip road of one.</summary>
        public static bool KeepsWhole(RoadClass roadClass) => roadClass == RoadClass.Motorway || roadClass == RoadClass.Trunk;

        /// <summary>
        /// The headroom a crossing must leave where the class asks <paramref name="clearance"/>: that for a player's road, a
        /// rounding less for an import (<paramref name="import"/>), <see cref="LeastHeadroom"/> for an import built over its limit.
        /// </summary>
        public static float Headroom(float clearance, bool import, bool overLimit) =>
            overLimit ? Math.Min(clearance, LeastHeadroom) : import ? clearance - Rounding : clearance;

        /// <summary>
        /// Whether a bridge with this fault is still built as mapped: too low over water or for boats, or over a road it
        /// leaves <see cref="LeastHeadroom"/>. Not through a building or a landmark, nor with a span no bridge makes.
        /// </summary>
        public static bool LetsThrough(in BridgeIssue issue)
        {
            if (issue.Kind != BridgeIssueKind.LowClearance) return false;
            return issue.Over switch
            {
                ObstacleKind.Water => true,
                ObstacleKind.Channel => true,
                ObstacleKind.Road => issue.Headroom >= LeastHeadroom,   // false when not known (NaN)
                _ => false,
            };
        }

        /// <summary>Whether every fault of a bridge is one it is still built with (<see cref="LetsThrough(in BridgeIssue)"/>).</summary>
        public static bool LetsThrough(IReadOnlyList<BridgeIssue> issues)
        {
            for (int i = 0; i < issues.Count; i++)
            {
                if (!LetsThrough(issues[i])) return false;
            }

            return true;
        }

        /// <summary>
        /// How much a bridge must rise to clear what it is too low over, metres, 0 for nothing a raise helps, and where along
        /// it (<paramref name="at"/>). Boats' headroom counts only up to <see cref="MostForBoats"/>.
        /// </summary>
        public static float Raise(IReadOnlyList<BridgeIssue> issues, out float at)
        {
            float raise = 0f;
            at = 0f;
            for (int i = 0; i < issues.Count; i++)
            {
                BridgeIssue issue = issues[i];
                if (issue.Kind != BridgeIssueKind.LowClearance) continue;
                if (issue.Over != ObstacleKind.Water && issue.Over != ObstacleKind.Channel && issue.Over != ObstacleKind.Road) continue;
                if (issue.Over == ObstacleKind.Channel && issue.Short > MostForBoats) continue;
                if (issue.Short + RaiseMargin <= raise) continue;
                raise = issue.Short + RaiseMargin;
                at = issue.At;
            }

            return raise;
        }

        /// <summary>
        /// The points of a line at least <paramref name="least"/> metres apart, both its ends kept: one closer to the last
        /// kept, or to the end, is left out. The line's own ends are all that is left of a shorter one.
        /// </summary>
        public static Vector2[] Apart(IReadOnlyList<Vector2> points, float least)
        {
            int last = points.Count - 1;
            var kept = new List<Vector2> { points[0] };
            for (int i = 1; i < last; i++)
            {
                if (Vector2.Distance(points[i], kept[kept.Count - 1]) >= least && Vector2.Distance(points[i], points[last]) >= least) kept.Add(points[i]);
            }

            kept.Add(points[last]);
            return kept.ToArray();
        }

        /// <summary>
        /// How much each end of a bridge rises so that the deck rises by <paramref name="raise"/> at the fraction
        /// <paramref name="t"/> of its length (0 its start, 1 its end): both alike when both are free, the free one more when
        /// the other stays where it is joined, neither when both do.
        /// </summary>
        public static (float start, float end) Ends(float raise, float t, bool startFree, bool endFree)
        {
            if (startFree && endFree) return (raise, raise);
            if (startFree) return (raise / Math.Max(0.25f, 1f - t), 0f);
            if (endFree) return (0f, raise / Math.Max(0.25f, t));
            return (0f, 0f);
        }
    }
}
