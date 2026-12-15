using OpenSquare.Core.Roads;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The curve limits a city import holds railways to (issue #1116), beside the roads'
    /// (<see cref="WithImportCurve{T}"/>). Track that exists is not refused as the track tool
    /// refuses new open line: a station, yard or siding track, or one signed slow, keeps to
    /// what its speed needs (<see cref="ImportCurves.RailLeastRadius"/>), and a turnout's short
    /// piece is judged by its mean radius (<see cref="ImportCurves.MeanRadius"/>), not by the
    /// kink its few OSM points make. The player's track tool never does this.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        // The least radius of the imported track being built, and whether it is a turnout's piece (issue #1116).
        static (float least, bool turnout)? s_ImportRail;

        /// <summary>Runs <paramref name="build"/> holding an imported piece of track to <paramref name="leastRadius"/>, read as a turnout's piece when <paramref name="turnout"/>.</summary>
        public static T WithImportRailCurve<T>(float leastRadius, bool turnout, System.Func<T> build)
        {
            (float, bool)? was = s_ImportRail;
            s_ImportRail = (leastRadius, turnout);
            try
            {
                return build();
            }
            finally
            {
                s_ImportRail = was;
            }
        }

        /// <summary>The import's limits on a railway curve (issue #1116), when one is being imported: a lower least radius, and a turnout's mean radius.</summary>
        static void ImportRailCurve(in Bezier3 curve, RoadPlan plan)
        {
            if (!s_ImportRail.HasValue) return;
            (float least, bool turnout) import = s_ImportRail.Value;
            plan.LeastRadius = System.Math.Min(plan.LeastRadius, import.least);
            if (!import.turnout) return;
            float mean = ImportCurves.MeanRadius(new System.Numerics.Vector2(curve.A.x, curve.A.z), new System.Numerics.Vector2(curve.B.x, curve.B.z),
                new System.Numerics.Vector2(curve.C.x, curve.C.z), new System.Numerics.Vector2(curve.D.x, curve.D.z));
            plan.Radius = System.Math.Max(plan.Radius, mean);
        }
    }
}
