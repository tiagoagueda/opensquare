using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws a platform beside the track nearest <see cref="TrackPoint"/> (#1388, priced by the station tool's lane #1389):
    /// from <see cref="From"/> to <see cref="To"/> metres along its segment, on <see cref="Side"/> (+1 right of the
    /// segment's direction, −1 left), <see cref="Width"/> wide, tapering to <see cref="EndWidth"/> (0: no taper), at
    /// <see cref="HeightMm"/> (0: the kind's). Checked with <see cref="StationQueries.Check"/>; refused, with
    /// <see cref="Reason"/>, when a check refuses, another platform stands on that side there, or the city cannot afford
    /// it. The city pays <see cref="PlatformBuilds.PriceCents"/> (the tool's cost on the cursor, E3), nothing in the
    /// scenario editor; undone within the minute (<see cref="PlatformUndo"/>, <see cref="UndoKind.Platform"/>).
    /// </summary>
    public sealed class DrawPlatformCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 TrackPoint;
        public readonly float From;
        public readonly float To;
        public readonly sbyte Side;
        public readonly float Width;
        public readonly float EndWidth;
        public readonly ushort HeightMm;

        /// <summary>The scenario editor: built for nothing.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The platform drawn, or <see cref="Entity.Null"/>.</summary>
        public Entity Platform { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What the city paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The middle of the platform's deck as built, for undo; empty when nothing was built.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public DrawPlatformCommand(float3 trackPoint, float from, float to, sbyte side, float width, float endWidth = 0f, ushort heightMm = 0)
            : this(trackPoint, from, to, side, width, endWidth, heightMm, Core.GameSession.IsScenarioEditor)
        {
        }

        public DrawPlatformCommand(float3 trackPoint, float from, float to, sbyte side, float width, float endWidth, ushort heightMm, bool editor)
        {
            TrackPoint = trackPoint;
            From = from;
            To = to;
            Side = side;
            Width = width;
            EndWidth = endWidth;
            HeightMm = heightMm;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("platform start", From, 0f, 100000f) ??
            CommandLimits.Range("platform end", To, 0f, 100000f) ??
            CommandLimits.Range("platform width", Width, 0.5f, 100f) ??
            CommandLimits.Range("platform end width", EndWidth, 0f, 100f) ??
            (math.all(math.isfinite(TrackPoint)) && math.all(math.abs(TrackPoint) < 1e7f) ? null : "track point is not a place") ??
            (Side == 1 || Side == -1 ? null : $"platform side {Side} is not 1 or -1");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity segment = PlatformBuilds.FindTrack(entityManager, TrackPoint, RoadSpec.SnapRadius);
            if (segment == Entity.Null)
            {
                Reason = PlatformPlan.NoTrack;
                return;
            }

            var options = new PlatformOptions { EndWidth = EndWidth, HeightMm = HeightMm };
            PlatformPlan plan = StationQueries.Check(entityManager, segment, From, To, Side, Width, options);
            PlatformOffer offer = PlatformSites.Offer(entityManager, segment, plan);   // #1398: what carries it, refused with the reason
            PlatformOffers.Judge(plan, offer);
            if (!plan.Allowed)
            {
                Reason = plan.Reason;
                return;
            }

            if (PlatformBuilds.Overlapping(entityManager, segment, plan.Side, plan.From, plan.To) != Entity.Null)
            {
                Reason = Simulation.Freight.FreightGuard.PlatformRefusal(entityManager, segment, plan.Side, plan.From, plan.To) ?? PlatformBuilds.Overlaps;
                return;
            }

            long cost = Editor ? 0 : PlatformBuilds.PriceCents(plan, offer);
            Core.Forestry.ForestStands.Felling wood = Simulation.Freight.FreightQueries.WoodOf(entityManager, segment, plan); // #1823
            long bill = Editor ? 0 : cost + Simulation.Zoning.WoodlandWorks.FeeCents(wood);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (bill > 0 && budget != null && !budget.CanAfford(bill))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            if (!Editor && (Reason = FellingPermit.Refuse(Issuer, wood)) != null) return;
            Platform = StationEditor.CreatePlatform(entityManager, segment, plan.From, plan.To, plan.Side, plan.Width, plan.Kind, options, budget != null ? cost : 0);
            PlatformSites.Build(entityManager, Platform, plan, offer);   // #1398: the deck, the box or cavern, the cutting
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            float3 middle = PlatformBuilds.DeckMiddle(entityManager, Platform);
            if (cost > 0 && budget != null)
            {
                CostCents = cost;
                budget.Pay("construction:transport", cost);
                // TRANSLATORS: What a drawn platform is called in the city's list of projects (#1389).
                budget.ReportProject(cost, new ProjectSite(Translations.Mark("Platform"), middle.x, middle.z), ProjectTags.ForTransport(TransportFacilityKind.RailStation));
            }

            Core.Networks.NetworkBuilt.Stamp(entityManager, Platform, CostCents); // its build day and price, for undo (#1389)
            UndoPoints = new[] { middle };
        }
    }

    /// <summary>
    /// Moves a platform's ends or its outer edge (#1389, the station tool's width handle and end handles): the platform
    /// whose deck holds <see cref="Point"/> gets the stretch <see cref="From"/>–<see cref="To"/> along its segment, the
    /// width <see cref="Width"/> and the taper <see cref="EndWidth"/>, checked again as it would stand. A bigger platform
    /// costs the difference over what was paid; a smaller one gives nothing back. Old stations' platforms (A4) and
    /// exempt ones (landmarks, B12) are not reshaped. Undone within the minute (<see cref="PlatformUndo"/>).
    /// </summary>
    public sealed class ResizePlatformCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 Point;
        public readonly float From;
        public readonly float To;
        public readonly float Width;
        public readonly float EndWidth;

        [Net.RulesOnly] public readonly bool Editor;

        public Entity Platform { get; private set; }
        public string Reason { get; private set; }

        /// <summary>What the city paid for the change, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The deck's middle after the change, twice (two points: a resize's undo), or empty.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public ResizePlatformCommand(float3 point, float from, float to, float width, float endWidth = 0f)
            : this(point, from, to, width, endWidth, Core.GameSession.IsScenarioEditor)
        {
        }

        public ResizePlatformCommand(float3 point, float from, float to, float width, float endWidth, bool editor)
        {
            Point = point;
            From = from;
            To = to;
            Width = width;
            EndWidth = endWidth;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("platform start", From, 0f, 100000f) ??
            CommandLimits.Range("platform end", To, 0f, 100000f) ??
            CommandLimits.Range("platform width", Width, 0.5f, 100f) ??
            CommandLimits.Range("platform end width", EndWidth, 0f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity platform = StationQueries.PlatformAt(entityManager, Point, PlatformDrawing.HandleReach);
            if (platform == Entity.Null)
            {
                Reason = Translations.Mark("There is no platform there.");
                return;
            }

            Platform p = entityManager.GetComponentData<Platform>(platform);
            if (p.Legacy || p.Exempt)
            {
                Reason = Translations.Mark("This platform belongs to a station as it was built: it cannot be reshaped.");
                return;
            }

            if (MonorailStations.ReshapeRefusal(entityManager, platform) is string monorail)
            {
                Reason = monorail;   // #1400
                return;
            }

            if (p.IsIsland)
            {
                // #1397: its two faces and the tracks beside them go together (ResizeIslandCommand).
                Reason = Translations.Mark("An island platform is resized with the island tool.");
                return;
            }

            PlatformOptions options = StationQueries.OptionsOf(p);
            options.EndWidth = EndWidth;
            PlatformTrack track = StationQueries.Track(entityManager, p.Segment);
            PlatformPlan plan = StationQueries.Check(entityManager, p.Segment, From, To, p.Side, Width, p.Kind, track?.SpeedKmh ?? 0f, options);
            PlatformOffer offer = PlatformSites.Offer(entityManager, p.Segment, plan, platform);   // #1398
            PlatformOffers.Judge(plan, offer);
            if (!plan.Allowed)
            {
                Reason = plan.Reason;
                return;
            }

            if (PlatformBuilds.Overlapping(entityManager, p.Segment, p.Side, plan.From, plan.To, platform) != Entity.Null)
            {
                Reason = Simulation.Freight.FreightGuard.PlatformRefusal(entityManager, p.Segment, p.Side, plan.From, plan.To) ?? PlatformBuilds.Overlaps;
                return;
            }

            long price = PlatformBuilds.PriceCents(plan, offer);
            long charge = Editor ? 0 : PlatformDrawing.ResizeCents(p.CostCents, price);
            Core.Forestry.ForestStands.Felling wood = Simulation.Freight.FreightQueries.WoodOf(entityManager, p.Segment, plan); // #1823: what the bigger platform takes
            long bill = Editor ? 0 : charge + Simulation.Zoning.WoodlandWorks.FeeCents(wood);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (bill > 0 && budget != null && !budget.CanAfford(bill))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            if (!Editor && (Reason = FellingPermit.Refuse(Issuer, wood)) != null) return;
            var before = new PlatformResize { From = p.From, To = p.To, Width = p.Width, EndWidth = p.EndWidth, Step = PlatformCuttings.NextStep(entityManager) };
            before.Carried = entityManager.HasComponent<PlatformStructure>(platform);
            if (before.Carried) before.Structure = entityManager.GetComponentData<PlatformStructure>(platform);
            StationEditor.Reshape(entityManager, platform, plan.From, plan.To, plan.Width, plan.EndWidth);
            PlatformSites.Build(entityManager, platform, plan, offer, before.Step);   // #1398
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            Platform = platform;
            float3 middle = PlatformBuilds.DeckMiddle(entityManager, platform);
            if (charge > 0 && budget != null)
            {
                CostCents = charge;
                budget.Pay("construction:transport", charge);
                budget.ReportProject(charge, new ProjectSite(Translations.Mark("Platform"), middle.x, middle.z), ProjectTags.ForTransport(TransportFacilityKind.RailStation));
                Platform now = entityManager.GetComponentData<Platform>(platform);
                now.CostCents = p.CostCents + charge;
                entityManager.SetComponentData(platform, now);
            }

            before.CalendarMs = PlatformBuilds.CalendarMs(entityManager);
            before.PaidCents = CostCents;
            PlatformBuilds.NoteResize(entityManager, platform, before);
            UndoPoints = new[] { middle, middle };
        }
    }

    /// <summary>Removes the platform nearest <see cref="Point"/> within <see cref="Radius"/> metres, with the parts on it (#1388); a station left with none goes too. Refused while lines stop at it (#1392).</summary>
    public sealed class RemovePlatformCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;

        public bool Removed { get; private set; }
        public string Reason { get; private set; }

        public RemovePlatformCommand(float3 point, float radius = 4f)
        {
            Point = point;
            Radius = radius;
        }

        public string Validate() =>
            CommandLimits.Range("radius", Radius, 0f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity platform = StationQueries.PlatformAt(entityManager, Point, Radius);
            if (platform == Entity.Null)
            {
                Reason = Translations.Mark("There is no platform there.");
                return;
            }

            // Lines stop at it (#1392, Tiago 22 Dec 2026): re-route or pin them first.
            Reason = LinePlatforms.RemovalRefusal(entityManager, platform);
            if (Reason != null) return;
            StationEditor.RemovePlatform(entityManager, platform);
            Removed = true;
        }
    }
}
