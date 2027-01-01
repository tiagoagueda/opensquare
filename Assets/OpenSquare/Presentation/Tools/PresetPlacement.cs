using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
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

        static Blueprint s_Quoted;
        static PresetPose s_QuotedPose;
        static float s_QuotedAt;
        static CostQuote s_Quote;

        /// <summary>
        /// What the held preset would cost at <paramref name="pose"/> for the card by the cursor (#1537): its stations and
        /// facilities, what carries its platforms there (a widened deck, a slope cut back, a box, a cavern), or why it is
        /// refused, as the station tool says it for one platform. Worked out again a few times a second as it moves. False for
        /// one that brings its own track: its platforms cannot be checked before that is laid.
        /// </summary>
        public static bool TryQuote(EntityManager em, BlueprintEntry entry, in PresetPose pose, out CostQuote quote)
        {
            quote = default;
            Blueprint blueprint = entry?.Blueprint;
            if (blueprint == null || blueprint.Platforms.Count == 0 || (blueprint.Preset != null && blueprint.Preset.Tracks != PresetTracks.Fit)) return false;
            float now = UnityEngine.Time.unscaledTime, age = now - s_QuotedAt;
            bool moved = pose.X != s_QuotedPose.X || pose.Z != s_QuotedPose.Z || pose.Heading != s_QuotedPose.Heading || pose.Mirrored != s_QuotedPose.Mirrored;
            if (s_Quoted != blueprint || age < 0f || age > (moved ? 0.1f : 0.5f))
            {
                s_Quoted = blueprint;
                s_QuotedPose = pose;
                s_QuotedAt = now;
                s_Quote = QuoteOf(em, blueprint, pose, blueprint.Exempt && StationPresets.MayBeExempt(entry.Key)); // exempt only where the command grants it
            }

            quote = s_Quote;
            return true;
        }

        static CostQuote QuoteOf(EntityManager em, Blueprint blueprint, in PresetPose pose, bool exempt)
        {
            PresetPlan plan = StationPresets.Plan(em, StationPresets.Platforms(blueprint, pose), StationPresets.Parts(blueprint, pose), exempt);
            if (!plan.Allowed) return new CostQuote { Refusal = Translations.T(plan.Reason) };
            var carriers = new List<string>();
            foreach (PresetPlan.PlatformPiece piece in plan.Platforms)
            {
                string what = piece.Offer.What;
                if (what.Length > 0 && !carriers.Contains(what)) carriers.Add(what);
                if (!exempt && piece.Offer.Danger.IsWarning && !carriers.Contains(piece.Offer.Danger.Reason)) carriers.Add(piece.Offer.Danger.Reason);
            }

            long cents = plan.Cents;
            var woods = new List<Core.Forestry.ForestStands.Felling> { StationPresets.WoodOf(em, plan) }; // one work (#1823)
            foreach (PlaceTransportFacilityCommand t in Transport(blueprint, pose))
            {
                TransportFacilityType type = TransportCatalog.Type(t.Type);
                if (type == null) continue;
                cents += TransportEditor.CostCents(em, type, t.Position, t.Yaw, t.Levels, t.Mitigation);
                woods.Add(Simulation.Zoning.WoodlandWorks.OfTransport(type, t.Position.xz, t.Yaw));
            }

            WoodOnClick wood = Core.GameSession.IsScenarioEditor ? default : WoodOnClick.Of(woods.ToArray());
            if (wood.Locked != null) return new CostQuote { Refusal = Translations.T(wood.Locked) }; // a click offers to ask the state
            if (!string.IsNullOrEmpty(wood.Note)) carriers.Add(wood.Note);
            cents += wood.FeeCents;

            return new CostQuote
            {
                CostCents = Core.GameSession.IsScenarioEditor ? 0 : cents,
                Note = carriers.Count == 0 ? null : string.Join("\n", carriers.ConvertAll(w => w == wood.Note ? w : Translations.T(w))),
            };
        }

        static List<PlaceTransportFacilityCommand> Transport(Blueprint blueprint, in PresetPose pose)
        {
            var transport = new List<PlaceTransportFacilityCommand>();
            foreach (Blueprint.TransportFacility t in blueprint.Transport)
            {
                float2 at = pose.Apply(t.X, t.Z);
                float y = (MapSession.HasMap ? MapSession.GroundHeight(at.x, at.y) : 0f) + t.Y;
                transport.Add(new PlaceTransportFacilityCommand(t.Type, new float3(at.x, y, at.y), math.radians(pose.Yaw(t.Yaw)), t.Levels));
            }

            return transport;
        }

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
                // A group turns about its own middle, which need not be the file's (#1523): where that middle goes.
                float2 middle = pose.Apply(group.OriginX, group.OriginZ);
                // As the pose: mirrored first, then turned (PlacedGroup turns clockwise as the pose does).
                if (pose.Mirrored) group.Mirror();
                group.Turn(pose.Heading);
                pieces = CopyPieces.Paste(group, middle);
            }

            return new PlacePresetCommand(entry.Key ?? string.Empty, pieces, Transport(blueprint, pose).ToArray(), StationPresets.Platforms(blueprint, pose),
                StationPresets.Parts(blueprint, pose), blueprint.StationNames.ToArray(), blueprint.Exempt);
        }
    }
}
