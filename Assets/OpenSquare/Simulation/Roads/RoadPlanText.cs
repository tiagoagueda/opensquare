using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// A refused <see cref="RoadPlan"/> in the player's words (#1181), through
    /// <see cref="BuildProblemText"/>: the road tool's preview, a refused
    /// <c>BuildRoadCommand</c>'s reason and a parallel strand's all use it.
    /// </summary>
    public static class RoadPlanText
    {
        /// <summary>What the player calls a way of <paramref name="section"/> (the default preset's for null).</summary>
        public static WayNoun NounOf(CrossSection section)
        {
            section ??= RoadNetworkEditor.DefaultCrossSection();
            TrackNetwork network = section.Network;
            return BuildProblemText.NounOf(network == TrackNetwork.Rail, network == TrackNetwork.Tram, section.Class, RailSections.RailOf(section)?.Kind);
        }

        /// <summary>The facts <see cref="BuildProblemText.Sentence"/> needs from <paramref name="plan"/>.</summary>
        public static BuildProblemFacts Facts(RoadPlan plan, CrossSection section) => new BuildProblemFacts
        {
            Problem = (BuildProblem)(int)plan.Issue,
            Noun = NounOf(section),
            Grade = plan.Grade,
            MaxGrade = plan.MaxGrade,
            LeastLength = plan.LeastLength,
            ClearanceShort = plan.ClearanceShort,
            Radius = plan.Radius,
            LeastRadius = plan.LeastRadius,
            HeightLimitShort = plan.HeightLimitShort,
            HeightLimitSource = plan.HeightLimitSource,
            ApartDrawn = plan.ApartKinds.drawn,
            ApartOther = plan.ApartKinds.other,
            BendTurn = plan.BendTurn,
            BendNeed = plan.BendNeed,
            BendHave = plan.BendHave,
            SwitchNeed = plan.SwitchNeed,
            SwitchHave = plan.SwitchHave,
            PlatformReason = plan.PlatformReason,
            Bridge = plan.BridgeIssue,
            TunnelProblem = plan.Tunnel.Problem,
            TunnelDeeper = plan.Tunnel.Deeper,
            BridgeCrosses = !plan.Mode.Elevates(),
            InsideGrade = plan.Mode.Tunnels() ? plan.Grades.Normal : 0f,
            ShortGrade = plan.Mode.Tunnels() ? plan.Grades.Short : 0f,
            ShortLength = plan.Grades.ShortLength,
            DipBefore = DipShort(plan) ? plan.Dip.Before : 0f,
            DipAfter = DipShort(plan) ? plan.Dip.After : 0f,
            DipGentle = MaySteepen(plan),
            RiseGentle = !plan.Mode.Tunnels() && plan.Shape.Crest && plan.Shape.Tunnel.Ramps == RampSlope.Gentle,
        };

        /// <summary>It meets roads or railways it was to pass under, and its ramps have no room (#1763).</summary>
        static bool DipShort(RoadPlan plan) => plan.Dip.Needed && !plan.Dip.Fits;

        static bool MaySteepen(RoadPlan plan) => plan.Shape.Tunnel.Ramps is RampSlope.Gentle || (plan.Shape.Tunnel.Ramps == RampSlope.Normal && plan.Grades.HasShort);

        /// <summary>What a valid plan that meets streets on the level needs to pass under them, translated, or null (#1763).</summary>
        public static string DipNote(RoadPlan plan) => DipShort(plan) ? BuildProblemText.DipNote(plan.Dip.Before, plan.Dip.After, MaySteepen(plan)) : null;

        /// <summary>
        /// Why <paramref name="plan"/> of <paramref name="section"/> cannot be built, translated;
        /// the plain refusal for a null or valid plan. <paramref name="bridgeKey"/>: the key that
        /// changes the bridge type, for the tool's hint, or null; <paramref name="slopeKey"/>: the one that changes how it meets the ground.
        /// </summary>
        public static string Why(RoadPlan plan, CrossSection section, string bridgeKey = null, string slopeKey = null) =>
            plan == null || plan.Valid
                ? BuildProblemText.CannotBuild(NounOf(section))
                : BuildProblemText.Sentence(Facts(plan, section), bridgeKey, slopeKey);
    }
}
