using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws an island platform (#1397, plan I1): between the track nearest <see cref="TrackPoint"/> and the track nearest
    /// <see cref="FarPoint"/>, from <see cref="From"/> to <see cref="To"/> metres along the near segment, the island on its
    /// <see cref="Side"/>, <see cref="Width"/> wide edge to edge, at <see cref="HeightMm"/> (0: the kind's). Checked with
    /// <see cref="IslandBuilds.Check"/> (the station tool's preview asks the same): each face with the island's widths,
    /// and where the tracks are too close they are moved apart with reverse curves (A11) first. Refused, with
    /// <see cref="Reason"/>, when a check refuses, a platform stands on either face's side there, the curves do not fit,
    /// or the city cannot afford it. The city pays both faces (<see cref="PlatformBuilds.PriceCents"/>) and the track
    /// relaid (<see cref="IslandPlan.SpreadCents"/>, with its earthworks); nothing in the scenario editor. Undone within
    /// the minute as a platform (<see cref="PlatformUndo"/>): the island goes and its faces' price comes back, the track
    /// stays where it was moved.
    /// </summary>
    public sealed class DrawIslandCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 TrackPoint;
        public readonly float3 FarPoint;
        public readonly float From;
        public readonly float To;
        public readonly sbyte Side;
        public readonly float Width;
        public readonly ushort HeightMm;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>The scenario editor: built for nothing.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The near face drawn (its other face is <see cref="IslandFaces.Other"/>), or <see cref="Entity.Null"/>.</summary>
        public Entity Platform { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What the city paid for the two faces, cents (the track relaid is not given back on undo).</summary>
        public long CostCents { get; private set; }

        /// <summary>What the city paid for moving the tracks apart, cents.</summary>
        public long SpreadCents { get; private set; }

        /// <summary>The middle of the near face's deck as built, for undo; empty when nothing was built.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public DrawIslandCommand(float3 trackPoint, float3 farPoint, float from, float to, sbyte side, float width, ushort heightMm = 0)
            : this(trackPoint, farPoint, from, to, side, width, heightMm, GameSession.TerraformContext, GameSession.IsScenarioEditor)
        {
        }

        public DrawIslandCommand(float3 trackPoint, float3 farPoint, float from, float to, sbyte side, float width, ushort heightMm,
            TerraformContext context, bool editor)
        {
            TrackPoint = trackPoint;
            FarPoint = farPoint;
            From = from;
            To = to;
            Side = side;
            Width = width;
            HeightMm = heightMm;
            Context = context;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("island start", From, 0f, 100000f) ??
            CommandLimits.Range("island end", To, 0f, 100000f) ??
            CommandLimits.Range("island width", Width, 1f, 100f) ??
            (math.all(math.isfinite(TrackPoint)) && math.all(math.abs(TrackPoint) < 1e7f) ? null : "track point is not a place") ??
            (math.all(math.isfinite(FarPoint)) && math.all(math.abs(FarPoint) < 1e7f) ? null : "far track point is not a place") ??
            (Side == 1 || Side == -1 ? null : $"island side {Side} is not 1 or -1");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            EntityManager em = entityManager;
            Entity near = PlatformBuilds.FindTrack(em, TrackPoint, RoadSpec.SnapRadius);
            Entity far = PlatformBuilds.FindTrack(em, FarPoint, RoadSpec.SnapRadius);
            if (near == Entity.Null)
            {
                Reason = PlatformPlan.NoTrack;
                return;
            }

            if (far == Entity.Null || far == near)
            {
                Reason = IslandPlan.NoSecondTrack;
                return;
            }

            var options = new PlatformOptions { HeightMm = HeightMm, Island = true };
            IslandPlan plan = IslandBuilds.Check(em, near, far, From, To, Side, Width, options);
            if (!plan.Allowed)
            {
                Reason = plan.Refusal;
                return;
            }

            // The faces' own stretches stay clear of other platforms (a spread's stretch has none: CheckSite).
            if (PlatformBuilds.Overlapping(em, near, plan.Near.Side, plan.Near.From, plan.Near.To) != Entity.Null ||
                PlatformBuilds.Overlapping(em, far, plan.Far.Side, plan.Far.From, plan.Far.To) != Entity.Null)
            {
                Reason = PlatformBuilds.Overlaps;
                return;
            }

            bool free = Editor || Context == TerraformContext.ScenarioEditor;
            long faces = free ? 0 : PlatformBuilds.PriceCents(em, near, plan.Near) + PlatformBuilds.PriceCents(em, far, plan.Far);
            long spread = free ? 0 : plan.SpreadCents;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (faces + spread > 0 && budget != null && !budget.CanAfford(faces + spread))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            // The tracks moved apart first; each face then stands beside its track's new stretch.
            (Entity segment, float from, float to, int side) nearFace = (near, plan.Near.From, plan.Near.To, plan.Near.Side);
            (Entity segment, float from, float to, int side) farFace = (far, plan.Far.From, plan.Far.To, plan.Far.Side);
            double grading = 0.0, structures = 0.0;
            if (plan.NearSpread != null && !Move(em, near, plan.NearSpread, nearFace.side, ref nearFace, ref grading, ref structures)) return;
            if (plan.FarSpread != null && !Move(em, far, plan.FarSpread, farFace.side, ref farFace, ref grading, ref structures)) return;

            Platform = StationEditor.CreateIsland(em, nearFace.segment, nearFace.from, nearFace.to, nearFace.side,
                farFace.segment, farFace.from, farFace.to, farFace.side, plan.FaceWidth, plan.Near.Kind, options, budget != null ? faces : 0);
            float3 middle = PlatformBuilds.DeckMiddle(em, Platform);
            if (budget != null && !free)
            {
                CostCents = faces;
                SpreadCents = spread;
                if (faces + spread > 0)
                {
                    budget.Pay("construction:transport", faces + spread);
                    // TRANSLATORS: What a drawn island platform is called in the city's list of projects (#1397).
                    budget.ReportProject(faces + spread, new ProjectSite(Translations.Mark("Island platform"), middle.x, middle.z), ProjectTags.ForTransport(TransportFacilityKind.RailStation));
                }

                RoadCharges.PayGrading(TransportOwner.Municipal, grading);
                RoadCharges.PayStructures(TransportOwner.Municipal, structures);
            }

            Core.Networks.NetworkBuilt.Stamp(em, Platform, CostCents); // its build day and the faces' price, for undo
            UndoPoints = new[] { middle };
        }

        /// <summary>
        /// Moves one track apart (<see cref="IslandBuilds.Spread"/>) and finds its face's stretch on the new segment along
        /// the island; false, with <see cref="Reason"/>, when the new track could not be laid (the old stretch is laid again).
        /// </summary>
        bool Move(EntityManager em, Entity segment, TrackSpread spread, int side,
            ref (Entity segment, float from, float to, int side) face, ref double grading, ref double structures)
        {
            IslandBuilds.Moved moved = IslandBuilds.Spread(em, segment, spread, Context);
            if (moved.Refusal != null || moved.Along == Entity.Null || !em.HasComponent<RoadSegment>(moved.Along))
            {
                Reason = moved.Refusal ?? TrackSpread.NoRoom;
                return false;
            }

            grading += moved.Grading.Cost;
            structures += moved.Structures.Cost;
            RoadSegment along = em.GetComponentData<RoadSegment>(moved.Along);
            Bezier3 piece = spread.Pieces[1];
            var arc = new ArcLength(along.Curve);
            float a = arc.DistanceAt(along.Curve.ClosestT(piece.A)), b = arc.DistanceAt(along.Curve.ClosestT(piece.D));
            // Laid the way the old track ran, so the island stays on the same side unless the new segment runs back.
            bool same = math.dot(along.Curve.Direction(0.5f), piece.Direction(0.5f)) >= 0f;
            face = (moved.Along, math.min(a, b), math.max(a, b), same ? side : -side);
            return true;
        }
    }
}
