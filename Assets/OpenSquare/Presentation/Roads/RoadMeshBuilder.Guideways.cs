using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The track of future rail (issue #420), drawn by its kind's
    /// <see cref="TrackLook"/>: a maglev's raised concrete guideway beam, which
    /// the train wraps round, with its stators along the top edges; a vacuum
    /// tube's round steel tube with its pods inside (RoadMeshBuilder.Tubes.cs,
    /// #1179). Ballasted track keeps its rails and sleepers.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>A maglev guideway's beam: width and height over the formation, metres.</summary>
        const float GuidewayHalfWidth = 1.4f, GuidewayHeight = 1.3f;

        /// <summary>How a railway section's track is drawn: its kind's look in the rules in force; ballasted for anything else.</summary>
        internal static TrackLook TrackLookOf(CrossSection section) =>
            section != null && section.Network == TrackNetwork.Rail && RailSections.RailOf(section) is RailCrossSection rail
                ? RailRules.Current.LookOf(rail.Kind) : TrackLook.Ballasted;

        /// <summary>
        /// One track's guideway or tube along a section, centred <paramref name="middle"/> to the right of its
        /// centre line; a tube of glass above (<paramref name="glazed"/>) where the section says so, and a maglev's
        /// trough rather than its beam (<paramref name="trough"/>, #1178) where the section says so.
        /// </summary>
        void AddGuidewayTrack(in Bezier3 centre, float length, float middle, TrackLook look, bool glazed = false, bool trough = false)
        {
            // A maglev's beam or trough (#1178, RoadMeshBuilder.Maglev.cs): a box where it is in the air, standing on the formation on the ground.
            if (look == TrackLook.Guideway)
            {
                AddMaglevBeam(centre, length, middle, elevated: m_OnDeck, MaglevSpeed(RailKind.Maglev), trough: trough);
                return;
            }

            if (look == TrackLook.Tube)
            {
                AddTube(centre, length, middle, glazed);
                return;
            }

            // The beam's profile across the track, outside first (x to the right, y up over the formation).
            float2[] profile =
            {
                new float2(-GuidewayHalfWidth * 0.55f, 0f), new float2(-GuidewayHalfWidth, GuidewayHeight * 0.6f), new float2(-GuidewayHalfWidth, GuidewayHeight),
                new float2(GuidewayHalfWidth, GuidewayHeight), new float2(GuidewayHalfWidth, GuidewayHeight * 0.6f), new float2(GuidewayHalfWidth * 0.55f, 0f),
            };
            int subMesh = ConcreteSubMesh;
            int steps = math.max(1, (int)math.ceil(length / 3f));
            float3 previousP = default, previousR = default;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float3 p = centre.Position(t);
                p.y = m_OnDeck ? p.y : 0f;
                float3 r = centre.Right(t);
                if (i > 0)
                {
                    for (int k = 0; k + 1 < profile.Length; k++)
                    {
                        float2 a = profile[k], b = profile[k + 1];
                        float2 n2 = math.normalizesafe(new float2(-(b.y - a.y), b.x - a.x));   // outward: the profile runs clockwise (up the left side, over, down the right)
                        float3 normal = math.normalizesafe(r * n2.x + new float3(0f, n2.y, 0f));
                        AddQuadFacing(subMesh,
                            previousP + previousR * (middle + a.x) + Up(AsphaltY + a.y), p + r * (middle + a.x) + Up(AsphaltY + a.y),
                            p + r * (middle + b.x) + Up(AsphaltY + b.y), previousP + previousR * (middle + b.x) + Up(AsphaltY + b.y), normal);
                    }
                }

                previousP = p;
                previousR = r;
            }

            // The long stators along the beam's top edges.
            foreach (float side in new[] { -1f, 1f })
            {
                AddOffsetStrip(centre, 0f, 1f, middle + side * (GuidewayHalfWidth - 0.15f), 0.12f, AsphaltY + GuidewayHeight + 0.01f, RailSubMesh, length);
            }
        }
    }
}
