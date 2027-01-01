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
    /// run, a stretch the player dragged along, or a road just built): <see cref="LaneControlKind.Reversible"/>
    /// makes strip <see cref="Strip"/> a reversible lane running the other way from <see cref="FromMinute"/>
    /// to <see cref="ToMinute"/> and its drawn way from <see cref="DrawnFromMinute"/> to
    /// <see cref="DrawnToMinute"/> (both 0: the rest of the day), shown by <see cref="Gear"/>;
    /// <see cref="LaneControlKind.Alternating"/> makes the road one lane taken in turns, with a green of
    /// <see cref="GreenForward"/> seconds along it and <see cref="GreenBackward"/> against it (0: the
    /// usual); <see cref="LaneControlKind.None"/> takes strip <see cref="Strip"/>'s control away (a
    /// negative strip: every control of the road). With <see cref="Directions"/> (one for each point),
    /// a road only counts where it runs that way or the opposite: one across it (a side road the new
    /// road crossed) is left alone, and one drawn the other way has its strip and greens mirrored. Kept
    /// on the road and saved. Refused, with <see cref="Refusal"/>, where the road cannot take it; the
    /// other roads still change. Points, not entities, so replays do not depend on entity ids.
    /// </summary>
    public sealed class SetLaneControlCommand : ISimCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        public readonly float3 Point;
        public readonly LaneControlKind Kind;
        public readonly int Strip;
        public readonly ReversibleGear Gear;
        public readonly int FromMinute, ToMinute;

        /// <summary>More roads to set in the same go, each by its middle.</summary>
        public readonly float3[] Also;

        /// <summary>Reversible: the hours it runs its drawn way; both 0 for the rest of the day.</summary>
        public readonly int DrawnFromMinute, DrawnToMinute;

        /// <summary>Taken in turns: the green along the road (as drawn at <see cref="Point"/>) and against it, seconds; 0 for the usual.</summary>
        public readonly int GreenForward, GreenBackward;

        /// <summary>The way the road runs at each point (<see cref="Point"/>, then <see cref="Also"/>); empty: any road there.</summary>
        public readonly float3[] Directions;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing on a road, in English for the UI to translate; null when it did everything.</summary>
        public string Refusal { get; private set; }

        public bool DidSomething => Applied;

        /// <summary>How closely a road must run along <see cref="Directions"/> to count (the cosine of 25 degrees).</summary>
        const float AlongCosine = 0.9f;

        public SetLaneControlCommand(float3 point, LaneControlKind kind, int strip, ReversibleGear gear = ReversibleGear.Signals,
            int fromMinute = 0, int toMinute = 0, float3[] also = null, int drawnFromMinute = 0, int drawnToMinute = 0,
            int greenForward = 0, int greenBackward = 0, float3[] directions = null)
        {
            Point = point;
            Kind = kind;
            Strip = strip;
            Gear = gear;
            FromMinute = fromMinute;
            ToMinute = toMinute;
            Also = also ?? System.Array.Empty<float3>();
            DrawnFromMinute = drawnFromMinute;
            DrawnToMinute = drawnToMinute;
            GreenForward = greenForward;
            GreenBackward = greenBackward;
            Directions = directions ?? System.Array.Empty<float3>();
        }

        public string Validate()
        {
            string problem = CommandLimits.Count("Also", Also, Core.Networks.NetworkRuns.MaxPieces);
            if (problem != null) return problem;
            if (Kind > LaneControlKind.Alternating) return $"Kind {(int)Kind} is not a lane control";
            if (Gear > ReversibleGear.Barrier) return $"Gear {(int)Gear} is not a reversible lane's gear";
            problem = CommandLimits.Range("Strip", Strip, -1, LaneControlRules.MaxStrip) ?? CommandLimits.Range("FromMinute", FromMinute, 0, LaneControlRules.MinutesPerDay - 1)
                ?? CommandLimits.Range("ToMinute", ToMinute, 0, LaneControlRules.MinutesPerDay - 1)
                ?? CommandLimits.Range("DrawnFromMinute", DrawnFromMinute, 0, LaneControlRules.MinutesPerDay - 1)
                ?? CommandLimits.Range("DrawnToMinute", DrawnToMinute, 0, LaneControlRules.MinutesPerDay - 1)
                ?? CommandLimits.Range("GreenForward", GreenForward, 0, LaneControlRules.MaxGreenSeconds)
                ?? CommandLimits.Range("GreenBackward", GreenBackward, 0, LaneControlRules.MaxGreenSeconds);
            if (problem != null) return problem;
            if (Kind == LaneControlKind.Reversible && (Strip < 0 || FromMinute == ToMinute)) return "A reversible lane needs its strip and its hours";
            if (Kind == LaneControlKind.Reversible && DrawnFromMinute != DrawnToMinute &&
                LaneControlRules.Overlap(new LaneWindow(DrawnFromMinute, DrawnToMinute), new LaneWindow(FromMinute, ToMinute)))
            {
                return "A reversible lane's hours each way overlap";
            }

            if (Kind == LaneControlKind.Alternating && ((GreenForward > 0 && GreenForward < LaneControlRules.MinGreenSeconds) ||
                (GreenBackward > 0 && GreenBackward < LaneControlRules.MinGreenSeconds)))
            {
                return "A green is too short";
            }

            if (Directions == null || (Directions.Length != 0 && Directions.Length != Also.Length + 1)) return "Directions are one for each point, or none";
            foreach (float3 p in Points())
            {
                if (!math.all(math.isfinite(p))) return "A point is not a number";
            }

            foreach (float3 d in Directions)
            {
                if (!math.all(math.isfinite(d))) return "A direction is not a number";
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
            var drawnWay = new LaneWindow(DrawnFromMinute, DrawnToMinute);
            var done = new HashSet<Entity>();
            int i = -1;
            foreach (float3 p in Points())
            {
                i++;
                Entity segment = RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _, TrackNetwork.Road);
                if (segment == Entity.Null)
                {
                    Refusal ??= RefusalFor(LaneControlProblem.NoRoad);
                    continue;
                }

                bool mirrored = false;
                if (Directions != null && i < Directions.Length && math.lengthsq(Directions[i].xz) > 1e-6f)
                {
                    Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
                    float3 along = curve.Direction(curve.ClosestT(p));
                    float cos = math.dot(math.normalizesafe(along.xz), math.normalizesafe(Directions[i].xz));
                    if (math.abs(cos) < AlongCosine) continue; // a road across it
                    mirrored = cos < 0f;
                }

                if (!done.Add(segment)) continue;
                int strip = Strip;
                if (Strip >= 0 && mirrored != SegmentSides.LaidOtherWay(em, segment))   // #1729: the strip is of the road laid out for the map
                {
                    int count = SegmentCrossSection.Read(em, segment)?.Lanes?.Count ?? 0;
                    strip = count - 1 - Strip;
                }

                if (LaneControlEditor.Set(em, segment, Kind, strip, Gear, window, drawnWay,
                    mirrored ? GreenBackward : GreenForward, mirrored ? GreenForward : GreenBackward, out LaneControlProblem problem))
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
            LaneControlProblem.HoursOverlap => Translations.Mark("A reversible lane cannot run both ways at the same hour."),
            LaneControlProblem.BadGreen => Translations.Mark("A green must be between 10 seconds and 4 minutes."),
            _ => null,
        };
    }
}
