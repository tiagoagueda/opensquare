using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Room at a railway node for its curves (#1154, #1147): a bend sharper than
    /// track can take at a point is eased into a curve of the line's least
    /// radius, and a branch leaves through its switch and then curves, so each
    /// railway arm is cut back from the node as far as its curves need
    /// (R tan(θ / 2), <see cref="RailBends.TangentLength"/>). The junction
    /// shapes call it after the kerbs have set their trims
    /// (<see cref="IntersectionGeometry.Compute"/>). Where a branch has no room
    /// (its arms are too short), its arms are left as they are and the lane
    /// network leaves the branch out; a bend between two arms, the only way
    /// through, is eased as far as the arms allow.
    /// </summary>
    public static partial class TrackJunctionRoom
    {
        /// <summary>The least curve radius of a railway section's line, metres; 0 for a road or anything else.</summary>
        public static float RadiusOf(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            return rail == null ? 0f : RailRules.Current.MinCurveRadius(rail.Kind, 0f, rail.GaugeMm);
        }

        /// <summary>
        /// The radius of the diverging road of the switch a railway section's line gets for its speed
        /// (<see cref="RailSwitches.ForLine"/>, #1147), metres; 0 for a road or anything else. A
        /// branch at a node gets room to leave along it, so the switch keeps its speed.
        /// </summary>
        public static float SwitchRadiusOf(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            return rail == null ? 0f : RailSwitches.Of(RailSwitches.ForLine(rail.Kind, section.SpeedLimit))?.Radius ?? 0f;
        }

        /// <summary>The turn, degrees, from arriving along an arm pointing <paramref name="fromDirection"/> (away from the node) to leaving along one pointing <paramref name="toDirection"/> (0 straight on).</summary>
        public static float TurnDegrees(float2 fromDirection, float2 toDirection)
        {
            float2 arriving = -math.normalizesafe(fromDirection), leaving = math.normalizesafe(toDirection);
            return math.degrees(math.acos(math.clamp(math.dot(arriving, leaving), -1f, 1f)));
        }

        /// <summary>
        /// Whether the railway arm at index <paramref name="drawn"/> (a track
        /// being drawn onto a node) would join another railway arm in a bend or
        /// branch with no room for its curve (#1154): the curve needs
        /// <paramref name="need"/> metres along each arm and the shorter arm
        /// allows only <paramref name="have"/>. A branch that leaves straight
        /// from its switch (<see cref="RailBends.WithinSwitch"/>) needs none,
        /// and the arm it leaves alongside there is no way for a train
        /// (<see cref="IsBesideItsSwitch"/>, #1414). The tool refuses it before
        /// the click, where the lane network would leave a branch out or join a
        /// bend slowly.
        /// </summary>
        public static bool NoRoom(IReadOnlyList<IntersectionGeometry.Arm> arms, int drawn, out float turn, out float need, out float have)
        {
            turn = need = have = 0f;
            if (drawn < 0 || drawn >= arms.Count || arms[drawn].TrackRadius <= 0f)
            {
                return false;
            }

            for (int j = 0; j < arms.Count; j++)
            {
                if (j == drawn || arms[j].TrackRadius <= 0f) continue;
                float t = TurnDegrees(arms[drawn].Direction, arms[j].Direction);
                if (t < RailBends.StraightDegrees || t > 179f || RailBends.WithinSwitch(t) || IsBesideItsSwitch(arms, drawn, j))
                {
                    continue;
                }

                float half = math.max(math.max(arms[drawn].LeftHalfWidth, arms[drawn].RightHalfWidth), math.max(arms[j].LeftHalfWidth, arms[j].RightHalfWidth));
                float n = RailBends.TangentLength(t, math.max(arms[drawn].TrackRadius, arms[j].TrackRadius) + half);
                float h = math.min(arms[drawn].Length, arms[j].Length) * IntersectionGeometry.MaxTrimShare;
                if (n > h)
                {
                    turn = t;
                    need = n;
                    have = h;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether railway arm <paramref name="beside"/> only lies beside arm <paramref name="arm"/> in a
        /// switch (#1414): the two leave the node within a switch's angle of each other, and
        /// <paramref name="arm"/>'s trains run through the switch to a third railway arm. Read as a bend,
        /// the two make a hairpin (a branch leaving at 9° one of 171°), which no train takes and which the
        /// lane network leaves out as it does any sharp branch with no room, by the same limit
        /// (<see cref="RailBends.WithinSwitch"/>). Never so where only two railway arms meet: their bend
        /// is the only way through.
        /// </summary>
        public static bool IsBesideItsSwitch(IReadOnlyList<IntersectionGeometry.Arm> arms, int arm, int beside)
        {
            if (!RailBends.WithinSwitch(180f - TurnDegrees(arms[arm].Direction, arms[beside].Direction)))
            {
                return false;
            }

            for (int k = 0; k < arms.Count; k++)
            {
                if (k != arm && k != beside && arms[k].TrackRadius > 0f && RailBends.WithinSwitch(TurnDegrees(arms[arm].Direction, arms[k].Direction)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether the railway arm at index <paramref name="drawn"/> would branch off
        /// track there (#1147): two or more other railway arms meet it, so its
        /// trains pass a switch. <paramref name="along"/> is the other arm it
        /// leaves alongside (the nearest in direction), the one the switch lies
        /// in with it; <paramref name="room"/> the length of the shorter of the
        /// two, the most a switch may take before the next junction.
        /// </summary>
        public static bool Branches(IReadOnlyList<IntersectionGeometry.Arm> arms, int drawn, out int along, out float room)
        {
            along = -1;
            room = 0f;
            if (drawn < 0 || drawn >= arms.Count || arms[drawn].TrackRadius <= 0f)
            {
                return false;
            }

            int others = 0;
            float nearest = -2f;
            float2 mine = math.normalizesafe(arms[drawn].Direction);
            for (int j = 0; j < arms.Count; j++)
            {
                if (j == drawn || arms[j].TrackRadius <= 0f) continue;
                others++;
                float d = math.dot(mine, math.normalizesafe(arms[j].Direction));
                if (d > nearest)
                {
                    nearest = d;
                    along = j;
                }
            }

            if (others < 2)
            {
                along = -1;
                return false;
            }

            room = math.min(arms[drawn].Length, arms[along].Length);
            return true;
        }

        /// <summary>
        /// Raises <paramref name="trims"/> (one per arm, in the arms' order) so
        /// every curve between two railway arms (<see cref="IntersectionGeometry.Arm.TrackRadius"/>
        /// above 0) has its radius, measured on the line's centre plus its half
        /// width so the inner track keeps it too; never past
        /// <see cref="IntersectionGeometry.MaxTrimShare"/> of an arm.
        /// </summary>
        public static void Raise(IReadOnlyList<IntersectionGeometry.Arm> arms, float[] trims)
        {
            int track = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].TrackRadius > 0f) track++;
            }

            if (track < 2)
            {
                return;
            }

            // Light rail meeting streets at the node: its trams turn the corners, sized by radius (#1258, IntersectionGeometry.Trams.cs).
            bool street = false;
            for (int i = 0; i < arms.Count; i++)
            {
                street |= arms[i].TrackRadius <= 0f;
            }

            var raise = new float[arms.Count];
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].TrackRadius <= 0f) continue;
                for (int j = i + 1; j < arms.Count; j++)
                {
                    if (arms[j].TrackRadius <= 0f) continue;
                    if (street && arms[i].TramRadius > 0f && arms[j].TramRadius > 0f) continue;
                    float turn = TurnDegrees(arms[i].Direction, arms[j].Direction);
                    if (turn < RailBends.StraightDegrees || turn > 179f)
                    {
                        continue;
                    }

                    float half = math.max(math.max(arms[i].LeftHalfWidth, arms[i].RightHalfWidth), math.max(arms[j].LeftHalfWidth, arms[j].RightHalfWidth));
                    float radius = math.max(arms[i].TrackRadius, arms[j].TrackRadius);
                    if (track > 2 && RailBends.WithinSwitch(turn))
                    {
                        // A branch leaves along its switch's curve (#1147): room for the line's switch, so its toe stands
                        // well before the point where the lines part and the diverging road keeps the switch's speed.
                        radius = math.max(radius, math.max(arms[i].SwitchRadius, arms[j].SwitchRadius));
                    }

                    float need = RailBends.TangentLength(turn, radius + half);
                    float capI = arms[i].Length * IntersectionGeometry.MaxTrimShare, capJ = arms[j].Length * IntersectionGeometry.MaxTrimShare;
                    if (track > 2 && (need > capI || need > capJ) && !RailBends.WithinSwitch(turn))
                    {
                        continue; // a sharp branch with no room: left out, not squeezed
                    }

                    raise[i] = math.max(raise[i], math.min(need, capI));
                    raise[j] = math.max(raise[j], math.min(need, capJ));
                }
            }

            for (int i = 0; i < arms.Count; i++)
            {
                // A crossover's diagonal (#1116) runs from one track to the other along the arms, through two switches.
                if (arms[i].CrossoverRoom > 0f) raise[i] = math.max(raise[i], math.min(arms[i].CrossoverRoom, arms[i].Length * IntersectionGeometry.MaxTrimShare));
                trims[i] = math.max(trims[i], raise[i]);
            }
        }
    }
}
