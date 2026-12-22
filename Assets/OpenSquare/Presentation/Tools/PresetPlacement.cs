using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The one command that puts a station preset down (#1381) with its middle at a point: a preset that fits onto track
    /// lies along the track under the cursor (<see cref="StationPresets.PoseAt"/>), the way nearer the player's turn and
    /// on the side the player mirrored it to; one that brings its own track stands as turned. Its other pieces (its own
    /// track first) go down as a copy would, turned and mirrored to the same pose.
    /// </summary>
    public static class PresetPlacement
    {
        /// <summary>Whether a blueprint is put down as a station preset rather than as a plain copy.</summary>
        public static bool IsPreset(Blueprint blueprint) => blueprint != null && blueprint.HasStation;

        /// <summary>The pose the preset takes with its middle at <paramref name="cursor"/>.</summary>
        public static PresetPose Pose(EntityManager em, Blueprint blueprint, float2 cursor, float turned, bool mirrored) =>
            StationPresets.PoseAt(em, blueprint, cursor, turned, mirrored);

        /// <summary>The command, or null for a blueprint that is no preset.</summary>
        public static PlacePresetCommand Command(EntityManager em, BlueprintEntry entry, float2 cursor, float turned, bool mirrored, List<string> problems = null)
        {
            Blueprint blueprint = entry?.Blueprint;
            if (!IsPreset(blueprint)) return null;
            PresetPose pose = Pose(em, blueprint, cursor, turned, mirrored);

            PasteBlueprintCommand pieces = null;
            PlacedGroup group = BlueprintSections.ToGroup(blueprint, problems ?? new List<string>());
            if (group != null && !group.IsEmpty)
            {
                // As the pose: mirrored first, then turned (PlacedGroup turns clockwise as the pose does).
                if (pose.Mirrored) group.Mirror();
                group.Turn(pose.Heading);
                pieces = CopyPieces.Paste(group, new float2(pose.X, pose.Z));
            }

            var transport = new List<PlaceTransportFacilityCommand>();
            foreach (Blueprint.TransportFacility t in blueprint.Transport)
            {
                float2 at = pose.Apply(t.X, t.Z);
                float y = (MapSession.HasMap ? MapSession.GroundHeight(at.x, at.y) : 0f) + t.Y;
                transport.Add(new PlaceTransportFacilityCommand(t.Type, new float3(at.x, y, at.y), math.radians(pose.Yaw(t.Yaw)), t.Levels));
            }

            return new PlacePresetCommand(entry.Key ?? string.Empty, pieces, transport.ToArray(), StationPresets.Platforms(blueprint, pose),
                StationPresets.Parts(blueprint, pose), blueprint.StationNames.ToArray(), blueprint.Exempt);
        }
    }
}
