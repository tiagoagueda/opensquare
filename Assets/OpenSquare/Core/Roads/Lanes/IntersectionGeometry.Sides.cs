// Room where a road changes the side its traffic keeps to (#1729): the arms are cut back so each way's S across the road fits. OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class IntersectionGeometry
    {
        /// <summary>
        /// The curve traffic takes where a road changes side, metres (#1729): about 30 km/h in comfort, the speed vehicles
        /// cross junctions at, and three times what a bus or an articulated lorry needs to get round at all.
        /// </summary>
        public const float SideChangeRadius = 40f;

        /// <summary>The most a change of side cuts an arm back, metres (#1729): a very wide road's outer lanes take a tighter S.</summary>
        public const float MaxSideChangeTrim = 40f;

        /// <summary>
        /// Above this turn, degrees, traffic turns at the node instead of running on: a change of side there needs no room of
        /// its own (#1729), a crossroads being one already. Where only two roads meet, a bend of any kind gets it.
        /// </summary>
        public const float SideChangeDegrees = 60f;

        /// <summary>
        /// Notes on an arm the side its traffic keeps to (#1729), where it carries road traffic both ways: only such a road
        /// can change side. <paramref name="away"/> is its cross-section seen looking away from the junction.
        /// </summary>
        public static Arm WithSide(Arm arm, CrossSection away, TrafficSide side)
        {
            if (!SideChanges.IsTwoWay(away)) return arm;
            arm.Keeps = side;
            arm.Road = away;
            return arm;
        }

        /// <summary>
        /// Raises <paramref name="trims"/> where a road runs on into one whose traffic keeps to the other side (#1729): each
        /// way crosses to the other half of the road in an S (a cubic whose sideways step is 3t² − 2t³), no tighter than
        /// <see cref="SideChangeRadius"/> when it is √(6 · step · R) long, as a tram's or a crossover's
        /// (<see cref="RailSwitches.CrossoverLength"/>). Half of what is missing comes off each arm, and what a short arm
        /// cannot give, off the other. Nothing changes where every road keeps to one side.
        /// </summary>
        public static void RaiseForSideChange(IReadOnlyList<Arm> arms, float[] trims)
        {
            for (int a = 0; a < arms.Count; a++)
            {
                if (arms[a].Road == null) continue;
                for (int b = a + 1; b < arms.Count; b++)
                {
                    if (arms[b].Road == null || arms[b].Keeps == arms[a].Keeps) continue;
                    if (arms.Count > 2 && TrackJunctionRoom.TurnDegrees(arms[a].Direction, arms[b].Direction) > SideChangeDegrees) continue;
                    float step = math.max(SideChanges.StepOver(arms[a].Road, arms[b].Road), SideChanges.StepOver(arms[b].Road, arms[a].Road));
                    float needed = RailSwitches.CrossoverLength(step, SideChangeRadius);
                    float mostA = math.max(trims[a], math.min(MaxSideChangeTrim, arms[a].Length * MaxTrimShare));
                    float mostB = math.max(trims[b], math.min(MaxSideChangeTrim, arms[b].Length * MaxTrimShare));
                    float missing = needed - trims[a] - trims[b];
                    if (missing <= 0f) continue;
                    float half = trims[a] + missing * 0.5f;
                    trims[a] = math.min(math.max(half, needed - mostB), mostA);
                    trims[b] = math.max(trims[b], math.min(needed - trims[a], mostB));
                }
            }
        }
    }
}
