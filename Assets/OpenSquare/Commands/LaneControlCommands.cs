using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A lane control (issue #926, <see cref="LaneControlEditor.Set"/>) on the road nearest
    /// <see cref="Point"/> and on each road nearest a point of <see cref="Also"/> (the rest of its
    /// run, or a stretch the player dragged along): <see cref="LaneControlKind.Reversible"/> makes
    /// strip <see cref="Strip"/> a reversible lane running the other way from <see cref="FromMinute"/>
    /// to <see cref="ToMinute"/>, shown by <see cref="Gear"/>; <see cref="LaneControlKind.Alternating"/>
    /// makes the road one lane taken in turns; <see cref="LaneControlKind.None"/> takes strip
    /// <see cref="Strip"/>'s control away (a negative strip: every control of the road). Kept on the
    /// road and saved. Refused, with <see cref="Refusal"/>, where the road cannot take it; the other
    /// roads still change. Points, not entities, so replays do not depend on entity ids.
    /// </summary>
    public sealed class SetLaneControlCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly LaneControlKind Kind;
        public readonly int Strip;
        public readonly ReversibleGear Gear;
        public readonly int FromMinute, ToMinute;

        /// <summary>More roads to set in the same go, each by its middle.</summary>
        public readonly float3[] Also;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing on a road, in English for the UI to translate; null when it did everything.</summary>
        public string Refusal { get; private set; }

        public SetLaneControlCommand(float3 point, LaneControlKind kind, int strip, ReversibleGear gear = ReversibleGear.Signals,
            int fromMinute = 0, int toMinute = 0, float3[] also = null)
        {
            Point = point;
            Kind = kind;
            Strip = strip;
            Gear = gear;
            FromMinute = fromMinute;
            ToMinute = toMinute;
            Also = also ?? System.Array.Empty<float3>();
        }

        public string Validate()
        {
            string problem = CommandLimits.Count("Also", Also, Core.Networks.NetworkRuns.MaxPieces);
            if (problem != null) return problem;
            if (Kind > LaneControlKind.Alternating) return $"Kind {(int)Kind} is not a lane control";
            if (Gear > ReversibleGear.Barrier) return $"Gear {(int)Gear} is not a reversible lane's gear";
            problem = CommandLimits.Range("Strip", Strip, -1, LaneControlRules.MaxStrip) ?? CommandLimits.Range("FromMinute", FromMinute, 0, LaneControlRules.MinutesPerDay - 1)
                ?? CommandLimits.Range("ToMinute", ToMinute, 0, LaneControlRules.MinutesPerDay - 1);
            if (problem != null) return problem;
            if (Kind == LaneControlKind.Reversible && (Strip < 0 || FromMinute == ToMinute)) return "A reversible lane needs its strip and its hours";
            foreach (float3 p in Points())
            {
                if (!math.all(math.isfinite(p))) return "A point is not a number";
            }

            return null;
        }

        /// <summary>Every road it sets, by its middle: <see cref="Point"/>, then <see cref="Also"/>.</summary>
        public IEnumerable<float3> Points()
        {
            yield return Point;
            foreach (float3 p in Also ?? System.Array.Empty<float3>()) yield return p;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            var window = new LaneWindow(FromMinute, ToMinute);
            var done = new HashSet<Entity>();
            foreach (float3 p in Points())
            {
                Entity segment = RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _, TrackNetwork.Road);
                if (segment == Entity.Null)
                {
                    Refusal ??= RefusalFor(LaneControlProblem.NoRoad);
                    continue;
                }

                if (!done.Add(segment)) continue;
                if (LaneControlEditor.Set(em, segment, Kind, Strip, Gear, window, out LaneControlProblem problem))
                {
                    Applied = true;
                }
                else
                {
                    Refusal ??= RefusalFor(problem);
                }
            }
        }

        /// <summary>Why a lane control is refused, in English for the UI to translate.</summary>
        public static string RefusalFor(LaneControlProblem problem) => problem switch
        {
            LaneControlProblem.NoRoad => Translations.Mark("There is no road there."),
            LaneControlProblem.NotBothWays => Translations.Mark("A road taken in turns needs traffic both ways."),
            LaneControlProblem.NotAGeneralLane => Translations.Mark("Only a lane for general traffic can be reversible."),
            LaneControlProblem.NoHours => Translations.Mark("A reversible lane needs the hours it runs the other way."),
            LaneControlProblem.NotAControl => Translations.Mark("That is not a lane control."),
            _ => null,
        };
    }
}
