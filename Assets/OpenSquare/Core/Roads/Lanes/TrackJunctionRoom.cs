using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Entities;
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
    public static class TrackJunctionRoom
    {
        /// <summary>The least curve radius of a railway section's line, metres; 0 for a road or anything else.</summary>
        public static float RadiusOf(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            return rail == null ? 0f : RailRules.Current.MinCurveRadius(rail.Kind, 0f, rail.GaugeMm);
        }

        /// <summary>As <see cref="RadiusOf(CrossSection)"/>, for a road segment entity (its preset id only).</summary>
        public static float RadiusOf(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<RoadCrossSectionInfo>(segment))
            {
                return 0f;
            }

            string id = em.GetComponentData<RoadCrossSectionInfo>(segment).PresetId.ToString();
            RailCrossSection rail = string.IsNullOrEmpty(id) ? null : RailPresets.Get(id);
            return rail == null ? 0f : RailRules.Current.MinCurveRadius(rail.Kind, 0f, rail.GaugeMm);
        }

        /// <summary>The turn, degrees, from arriving along an arm pointing <paramref name="fromDirection"/> (away from the node) to leaving along one pointing <paramref name="toDirection"/> (0 straight on).</summary>
        public static float TurnDegrees(float2 fromDirection, float2 toDirection)
        {
            float2 arriving = -math.normalizesafe(fromDirection), leaving = math.normalizesafe(toDirection);
            return math.degrees(math.acos(math.clamp(math.dot(arriving, leaving), -1f, 1f)));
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

            var raise = new float[arms.Count];
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].TrackRadius <= 0f) continue;
                for (int j = i + 1; j < arms.Count; j++)
                {
                    if (arms[j].TrackRadius <= 0f) continue;
                    float turn = TurnDegrees(arms[i].Direction, arms[j].Direction);
                    if (turn < RailBends.StraightDegrees || turn > 179f)
                    {
                        continue;
                    }

                    float half = math.max(math.max(arms[i].LeftHalfWidth, arms[i].RightHalfWidth), math.max(arms[j].LeftHalfWidth, arms[j].RightHalfWidth));
                    float need = RailBends.TangentLength(turn, math.max(arms[i].TrackRadius, arms[j].TrackRadius) + half);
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
                trims[i] = math.max(trims[i], raise[i]);
            }
        }
    }
}
