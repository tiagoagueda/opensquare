using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The gradients of airports' parts on the map (issue #1429, <see cref="AirportGradients"/>) and the offer to level the
    /// ground for them (<see cref="AirportGrading"/>): asked to, an airport or a part refused for its ground is built on
    /// levelled ground, priced as earthworks. Ground the rules already allow is left as it is.
    /// </summary>
    public static partial class AirportEditor
    {
        /// <summary>Levelling the ground for an airport or a part: its shape and what it costs, cents.</summary>
        public sealed class Levelling
        {
            public AirportGrading Shape;
            public long Cents;
        }

        static readonly Func<float, float, float> s_Ground = (x, z) => MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f;

        /// <summary>The gradient findings of an airport of parts on the ground as it is, every part's or one's.</summary>
        public static List<AirportFinding> GradientFindings(AirportLayout layout, int partId = 0) => AirportGradients.Check(layout, s_Ground, null, partId);

        /// <summary>A part's gradient findings, before it is added to an airport of parts.</summary>
        public static List<AirportFinding> PartGradientFindings(Airport a, AirportPart part)
        {
            AirportPlan trial = a.Plan.Clone();
            int id = trial.Add(part.Clone()).Id;
            return GradientFindings(new AirportLayout(a.Type, a.Runway, trial), id);
        }

        /// <summary>
        /// <see cref="CheckPreset(EntityManager, AirportPreset, float2, float, float, int, bool, out AirportLayout)"/>, and where
        /// only the ground's slopes refuse the airport and <paramref name="level"/> is set, the airport on levelled ground:
        /// <paramref name="levelling"/> is what that takes, null when the ground stays as it is.
        /// </summary>
        public static string CheckPreset(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, bool editor, bool level,
            out AirportLayout layout, out Levelling levelling)
        {
            levelling = null;
            string reason = CheckPreset(em, preset, centre, headingDeg, lengthM, side, editor, out layout);
            if (!level || !AirportGradients.LevellingHelps(reason) || !MapSession.HasMap) return reason;
            reason = LayOutPreset(preset, centre, headingDeg, lengthM, side, true, out layout);
            return reason ?? CheckSite(em, layout, editor, null) ?? Measure(AirportGrading.ForAirport(layout, Margin), editor, out levelling);
        }

        /// <summary>The same for a part added to an airport of parts. A runway part gets its levelled ends' heights.</summary>
        public static string CheckPart(EntityManager em, Airport a, AirportPart part, bool editor, bool level, out Levelling levelling)
        {
            levelling = null;
            string reason = CheckPart(em, a, part, editor);
            if (!level || !AirportGradients.LevellingHelps(reason) || !MapSession.HasMap) return reason;
            if (part.Kind == AirportPartKind.Runway)
            {
                List<float> ground = RunwayGround(part, out int length);
                (float ea, float eb) = AirportGrading.RunwayEnds(length, ground, false);
                part.SetRunwayHeights(ea, eb);
            }

            return CheckAdded(em, a, part, editor, false) ?? Measure(AirportGrading.ForPart(part, s_Ground, Margin, a.WholeLayout), editor, out levelling);
        }

        /// <summary>Earthworks done but not yet charged, cents: what an affordability check of more must add.</summary>
        public static long UnchargedEarthworksCents(EntityManager em) =>
            em.World?.GetExistingSystemManaged<Economy.EconomySystem>()?.UnchargedConstructionCents ?? 0;

        /// <summary>Round every part, so the ground between two of the map's samples is level under it.</summary>
        static float Margin => 2f + (MapSession.HasMap ? MapSession.Current.Definition.CellSize : 0f);

        static string Measure(AirportGrading shape, bool editor, out Levelling levelling)
        {
            levelling = null;
            // TRANSLATORS: refusal of the airport tool: hills too high to level for an airport or one of its parts.
            string tooHigh = Translations.Mark("The ground is too steep here even to level it.");
            if (shape == null) return tooHigh;
            TerraformResult quote = TerrainGrading.Grade(MapSession.Current, shape, editor ? TerraformContext.ScenarioEditor : TerraformContext.Game, false, out float deepest);
            if (deepest > AirportGrading.MaxDepthM) return tooHigh;
            levelling = new Levelling { Shape = shape, Cents = (long)math.round(quote.Cost * 100.0) };
            return null;
        }

        /// <summary>Does the levelling; its cost is charged with the other earthworks (<see cref="GameSession.TerraformSpent"/>).</summary>
        static void Level(Levelling levelling, bool editor)
        {
            if (levelling == null || !MapSession.HasMap) return;
            TerraformResult done = TerrainGrading.Grade(MapSession.Current, levelling.Shape, editor ? TerraformContext.ScenarioEditor : TerraformContext.Game, true, out _);
            if (done.Applied) GameSession.TerraformSpent += done.Cost;
        }
    }
}
