using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A city import's piece built as mapped over its limits. Refused, such a piece at a gore left the node with arms on
    /// one side only, and cars stopped there. Two reaches:
    /// <list type="bullet">
    /// <item><see cref="WithImportOverLimit{T}"/> (#1245), any road: too steep for its class, or a curve tighter than its
    /// class allows;</item>
    /// <item><see cref="WithImportThrough{T}"/> (#1238), a motorway or trunk road the import could not adjust: also a pier
    /// of the bridge over it, a deck too low over water, boats or a road it still leaves
    /// <see cref="ImportLimits.LeastHeadroom"/>, and a tunnel over a tunnel's limits.</item>
    /// </list>
    /// The plan keeps what it was let through for (<see cref="RoadPlan.OverLimit"/>, <see cref="LastOverLimit"/>). Every
    /// other refusal, a road already there, a building, the map's edge, still holds. The player's road tool never does this.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        static bool s_ImportOverLimit, s_ImportThrough;

        /// <summary>The limit the last <c>BuildRoad</c> built over (#1245), or <see cref="RoadPlan.Problem.None"/>.</summary>
        public static RoadPlan.Problem LastOverLimit { get; private set; }

        /// <summary>The numbers behind <see cref="LastOverLimit"/> in plain developer English ("grade 14.2 % over 4 %"), or null.</summary>
        public static string LastOverLimitDetail { get; private set; }

        /// <summary>Runs <paramref name="build"/> letting an imported road piece's grade and curve limits through (#1245).</summary>
        public static T WithImportOverLimit<T>(System.Func<T> build) => LettingThrough(build, s_ImportThrough);

        /// <summary>Runs <paramref name="build"/> letting every limit through that an imported motorway or trunk piece is built over (#1238).</summary>
        public static T WithImportThrough<T>(System.Func<T> build) => LettingThrough(build, true);

        static T LettingThrough<T>(System.Func<T> build, bool through)
        {
            bool wasOver = s_ImportOverLimit, wasThrough = s_ImportThrough;
            s_ImportOverLimit = true;
            s_ImportThrough = through;
            try
            {
                return build();
            }
            finally
            {
                s_ImportOverLimit = wasOver;
                s_ImportThrough = wasThrough;
            }
        }

        /// <summary>The headroom a crossing must leave where the class asks <paramref name="clearance"/>: less for an import (<see cref="ImportLimits.Headroom"/>).</summary>
        static float CrossingHeadroom(float clearance) => ImportLimits.Headroom(clearance, ImportsAsMapped, s_ImportThrough);

        /// <summary>Keeps on a plan a limit it is let through (#1238), with its numbers; the first is its <see cref="RoadPlan.OverLimit"/>.</summary>
        static void LetThrough(RoadPlan plan, RoadPlan.Problem limit, string detail)
        {
            if (plan.OverLimit == RoadPlan.Problem.None) plan.OverLimit = limit;
            plan.OverLimitDetail = plan.OverLimitDetail == null ? detail : plan.OverLimitDetail + ", " + detail;
        }

        /// <summary>
        /// Notes where a road let through its limits (<see cref="WithImportThrough{T}"/>) passes under a deck with less than
        /// its class's headroom. Over another road the bridge's own design says so.
        /// </summary>
        static void NoteLowDeck(EntityManager em, RoadPlan plan, Entity segment, float tOnSegment, float tOnRoad, float3 point,
            float startHeight, float endHeight, CrossSection section, RoadVerticalMode mode)
        {
            float lacks = UnderDeckShort(em, segment, tOnSegment, tOnRoad, point, startHeight, endHeight, section, mode);
            if (lacks <= ImportLimits.Rounding) return;
            float asked = RoadEngineering.MinClearance(section.Class);
            LetThrough(plan, RoadPlan.Problem.CrossingHeight,
                string.Format(CultureInfo.InvariantCulture, "clearance {0:0.##} m under a deck, {1:0.##} m asked", asked - lacks, asked));
        }

        /// <summary>A bridge's fault in numbers, for the audit.</summary>
        static string BridgeDetail(in BridgeIssue issue) =>
            string.Format(CultureInfo.InvariantCulture, "bridge {0} at {1:0} m, short by {2:0.##} m over {3}", issue.Kind, issue.At, issue.Short, issue.Over);

        /// <summary>
        /// Whether every tunnel of a plan is one an imported motorway or trunk road is still built with (#1238): over a
        /// tunnel's limits (its grade, its length), or close beside another tunnel, whose roads its own crosses only with
        /// the headroom already checked. Not through a basement, a station or a gallery, nor where nothing can dig it.
        /// </summary>
        static bool TunnelsLetThrough(RoadPlan plan)
        {
            foreach (RoadPlan.TunnelStretch stretch in plan.TunnelStretches)
            {
                if (stretch.Run.Problem == null) continue;
                if (stretch.Run.Method == null) return false;
                if (stretch.Run.Clash.HasValue && stretch.Run.Clash.Value != UndergroundKind.Tunnel) return false;
            }

            return true;
        }

        /// <summary>A tunnel's fault in numbers, for the audit.</summary>
        static string TunnelDetail(RoadPlan plan)
        {
            float steepest = 0f;
            for (int k = 1; k < plan.Profile.Count; k++)
            {
                if (plan.PieceStarts.Contains(k) || !plan.InTunnel[k - 1] || !plan.InTunnel[k]) continue;
                float run = math.distance(plan.Profile[k - 1].xz, plan.Profile[k].xz);
                if (run > 0.01f) steepest = math.max(steepest, math.abs(plan.Profile[k].y - plan.Profile[k - 1].y) / run);
            }

            return string.Format(CultureInfo.InvariantCulture, "tunnel: {0} (grade {1:0.#} %, {2:0.#} % allowed, {3:0} m long)",
                plan.Tunnel.Problem, steepest * 100f, TunnelRules.Current.RoadMaxGrade * 100f, plan.Tunnel.Length);
        }

        /// <summary>Keeps what a valid plan built over (#1245, #1238) for <see cref="LastOverLimit"/>.</summary>
        static void NoteOverLimit(RoadPlan plan)
        {
            if (plan.OverLimit == RoadPlan.Problem.None) return;
            LastOverLimit = plan.OverLimit;
            bool steep = plan.Grade > plan.MaxGrade + ImportGores.GradeSlack;
            bool tight = plan.OverLimit == RoadPlan.Problem.TooTightCurve;   // found first, so always the first limit
            string grade = string.Format(CultureInfo.InvariantCulture, "grade {0:0.#} % over {1:0.#} %", plan.Grade * 100f, plan.MaxGrade * 100f);
            var details = new List<string>();
            if (steep || (!tight && plan.OverLimitDetail == null)) details.Add(grade);
            if (tight) details.Add(string.Format(CultureInfo.InvariantCulture, "radius {0:0} m under {1:0} m", plan.Radius, plan.LeastRadius));
            if (plan.OverLimitDetail != null) details.Add(plan.OverLimitDetail);
            LastOverLimitDetail = string.Join(", ", details);
        }
    }
}
