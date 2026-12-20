namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A city import's piece built as mapped over its engineering limits (#1245): too steep for its class, or a curve
    /// tighter than its class allows. Refused, such a piece at a gore left the node with arms on one side only, and
    /// cars stopped there. Inside <see cref="WithImportOverLimit{T}"/> the road editor plans it as usual but lets
    /// those two limits through (<see cref="RoadPlan.OverLimit"/>, <see cref="LastOverLimit"/>); every other refusal,
    /// a pier, water, a road already there, still holds. The player's road tool never does this.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        static bool s_ImportOverLimit;

        /// <summary>The limit the last <c>BuildRoad</c> built over (#1245), or <see cref="RoadPlan.Problem.None"/>.</summary>
        public static RoadPlan.Problem LastOverLimit { get; private set; }

        /// <summary>The numbers behind <see cref="LastOverLimit"/> in plain developer English ("grade 14.2 % over 4 %"), or null.</summary>
        public static string LastOverLimitDetail { get; private set; }

        /// <summary>Runs <paramref name="build"/> letting an imported road piece's grade and curve limits through (#1245).</summary>
        public static T WithImportOverLimit<T>(System.Func<T> build)
        {
            bool was = s_ImportOverLimit;
            s_ImportOverLimit = true;
            try
            {
                return build();
            }
            finally
            {
                s_ImportOverLimit = was;
            }
        }

        /// <summary>Keeps what a valid plan built over (#1245) for <see cref="LastOverLimit"/>.</summary>
        static void NoteOverLimit(RoadPlan plan)
        {
            if (plan.OverLimit == RoadPlan.Problem.None) return;
            System.IFormatProvider inv = System.Globalization.CultureInfo.InvariantCulture;
            LastOverLimit = plan.OverLimit;
            bool steep = plan.Grade > plan.MaxGrade + Core.Roads.ImportGores.GradeSlack;
            bool tight = plan.OverLimit == RoadPlan.Problem.TooTightCurve;
            string grade = string.Format(inv, "grade {0:0.#} % over {1:0.#} %", plan.Grade * 100f, plan.MaxGrade * 100f);
            string radius = string.Format(inv, "radius {0:0} m under {1:0} m", plan.Radius, plan.LeastRadius);
            LastOverLimitDetail = steep && tight ? grade + ", " + radius : tight ? radius : grade;
        }
    }
}
