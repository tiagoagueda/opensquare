using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    // Asking the state for road works the municipality may not do itself (issues #829 and #828, from #608):
    // a street grid of the state's roads, a roundabout that takes in a state road or a line of the state's,
    // a state road rebuilt (or a road whose buried lines of the state's change), and a cable or main of the
    // state's laid under a road. As LobbyForWorksCommand: the mayor asks, offering a share of the cost; the
    // state decides at its quarterly review and, granted, builds it from the rules (the State* command, the
    // request's payload) and pays for it, the city paying the share it offered.

    /// <summary>The mayor asks the state for a street grid with the state's roads in it (issue #828).</summary>
    public sealed class LobbyForStreetGridCommand : PoliticsCommand, IValidatedCommand
    {
        /// <summary>What a street grid's requests are for (<see cref="LobbySpec.Target"/>).</summary>
        public const string Target = "street-grid";

        public readonly float CentreX, CentreZ, Angle, BlockSize, BlockDepth;
        public readonly int Columns, Rows;
        public readonly CrossSection Section;
        public readonly CrossSection EdgeSection;

        /// <summary>What the grid is expected to cost (the tool's plan), in cents.</summary>
        public readonly long EstimateCents;

        /// <summary>The share of the cost the city offers to pay, in basis points.</summary>
        public readonly int CityShareBp;

        public LobbyForStreetGridCommand(in StreetGrid grid, CrossSection section, CrossSection edgeSection, long estimateCents, int cityShareBp = 0)
        {
            CentreX = grid.CentreX;
            CentreZ = grid.CentreZ;
            Angle = grid.Angle;
            Columns = grid.Columns;
            Rows = grid.Rows;
            BlockSize = grid.BlockSize;
            BlockDepth = grid.BlockDepth;
            Section = section?.Clone();
            EdgeSection = edgeSection?.Clone();
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        public StreetGrid Grid => new StreetGrid(CentreX, CentreZ, Angle, Columns, Rows, BlockSize, BlockDepth);

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Columns", Columns, 1, StreetGrid.MaxBlocks),
            CommandLimits.Range("Rows", Rows, 1, StreetGrid.MaxBlocks),
            CommandLimits.Range("BlockSize", BlockSize, StreetGrid.MinBlockSize, StreetGrid.MaxBlockSize),
            CommandLimits.Range("BlockDepth", BlockDepth, StreetGrid.MinBlockSize, StreetGrid.MaxBlockSize),
            CommandLimits.Range("Angle", Angle, -2f * math.PI, 2f * math.PI),
            RoadStateAsks.Share(CityShareBp));

        protected override string Act(PoliticsWorld w)
        {
            if (!RoadCosts.IsState(Section) && !RoadCosts.IsState(EdgeSection))
            {
                return Translations.Mark("Only a grid with the state's roads in it is asked of the state.");
            }

            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                // TRANSLATORS: A heading in the lobby for street grid command. {0} is a value; {1} is a value
                Title = new LocalText("A street grid of {0} by {1} blocks", Columns, Rows),
                Target = Target,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round(CentreX), (int)Math.Round(CentreZ)),
                Payload = new StateStreetGridCommand(Grid, Section, EdgeSection),
            };
            return w.RequestFromState(spec, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>The state builds a street grid it granted the city's request for (issue #828), paying for every street. Payload <c>state.streetgrid</c>.</summary>
    public sealed class StateStreetGridCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float CentreX, CentreZ, Angle, BlockSize, BlockDepth;
        public readonly int Columns, Rows;
        public readonly CrossSection Section;
        public readonly CrossSection EdgeSection;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        public StateStreetGridCommand(in StreetGrid grid, CrossSection section, CrossSection edgeSection)
        {
            CentreX = grid.CentreX;
            CentreZ = grid.CentreZ;
            Angle = grid.Angle;
            Columns = grid.Columns;
            Rows = grid.Rows;
            BlockSize = grid.BlockSize;
            BlockDepth = grid.BlockDepth;
            Section = section?.Clone();
            EdgeSection = edgeSection?.Clone();
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Columns", Columns, 1, StreetGrid.MaxBlocks),
            CommandLimits.Range("Rows", Rows, 1, StreetGrid.MaxBlocks),
            CommandLimits.Range("BlockSize", BlockSize, StreetGrid.MinBlockSize, StreetGrid.MaxBlockSize),
            CommandLimits.Range("BlockDepth", BlockDepth, StreetGrid.MinBlockSize, StreetGrid.MaxBlockSize),
            CommandLimits.Range("Angle", Angle, -2f * math.PI, 2f * math.PI));

        /// <summary>The state's own: only the rules (a granted request) or the state's office issue it.</summary>
        public string Permission => Permissions.StateRoads;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            long startMs = RoadStateAsks.Now(entityManager);
            var grid = new StreetGrid(CentreX, CentreZ, Angle, Columns, Rows, BlockSize, BlockDepth);
            var build = new BuildRoadGridCommand(grid, Section, EdgeSection, GameSession.TerraformContext) { Issuer = GovernanceActors.Rules, StatePays = true };
            build.Apply(entityManager, tick);
            Reason = build.SegmentsCreated > 0 ? null : build.Reason ?? Translations.Mark("The works could not be built there.");
            RoadStateAsks.Finish(entityManager, RequestId, Reason, build.CostCents, startMs, Translations.Mark("a street grid"));
        }

        public string PayloadId => "state.streetgrid";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(CentreX);
            o.Write(CentreZ);
            o.Write(Angle);
            o.Write(Columns);
            o.Write(Rows);
            o.Write(BlockSize);
            o.Write(BlockDepth);
            RoadStateAsks.WriteSection(o, Section);
            RoadStateAsks.WriteSection(o, EdgeSection);
        }

        [ProposalPayloadReader("state.streetgrid")]
        static StateStreetGridCommand ReadPayload(BinaryReader i)
        {
            float x = i.ReadSingle(), z = i.ReadSingle(), angle = i.ReadSingle();
            int columns = i.ReadInt32(), rows = i.ReadInt32();
            float size = i.ReadSingle(), depth = i.ReadSingle();
            CrossSection section = RoadStateAsks.ReadSection(i), edge = RoadStateAsks.ReadSection(i);
            return new StateStreetGridCommand(new StreetGrid(x, z, angle, columns, rows, size, depth), section, edge);
        }
    }

    /// <summary>
    /// The mayor asks the state for a roundabout the municipality may not build (issue #829): one that
    /// takes in a state road or becomes one, or whose ring would not carry on a line of the state's under
    /// a road it takes in (issue #818).
    /// </summary>
    public sealed class LobbyForRoundaboutCommand : PoliticsCommand, IValidatedCommand
    {
        /// <summary>What a roundabout's requests are for (<see cref="LobbySpec.Target"/>).</summary>
        public const string Target = "roundabout";

        public readonly float3 Point;
        public readonly RoundaboutSize Size;
        public readonly long EstimateCents;
        public readonly int CityShareBp;

        public LobbyForRoundaboutCommand(float3 point, RoundaboutSize size, long estimateCents, int cityShareBp = 0)
        {
            Point = point;
            Size = size;
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Point)) ? null : "the place must be finite",
            Enum.IsDefined(typeof(RoundaboutSize), Size) ? null : "unknown roundabout size",
            RoadStateAsks.Share(CityShareBp));

        protected override string Act(PoliticsWorld w)
        {
            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                // TRANSLATORS: A heading in the lobby for roundabout command. Short text: keep the translation short too
                Title = new LocalText("A roundabout"),
                Target = Target,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round(Point.x), (int)Math.Round(Point.z)),
                Payload = new StateRoundaboutCommand(Point, Size),
            };
            return w.RequestFromState(spec, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>The state builds a roundabout it granted the city's request for (issue #829), as the state, paying for it. Payload <c>state.roundabout</c>.</summary>
    public sealed class StateRoundaboutCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly RoundaboutSize Size;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        public StateRoundaboutCommand(float3 point, RoundaboutSize size)
        {
            Point = point;
            Size = size;
        }

        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Point)) ? null : "the place must be finite",
            Enum.IsDefined(typeof(RoundaboutSize), Size) ? null : "unknown roundabout size");

        /// <summary>The state's own: only the rules (a granted request) or the state's office issue it.</summary>
        public string Permission => Permissions.StateRoads;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var build = new BuildRoundaboutCommand(Point, Size, GameSession.TerraformContext)
            {
                Issuer = GovernanceActors.Rules, AsState = true, StatePays = true,
            };
            build.Apply(entityManager, tick);
            Reason = build.Built ? null : build.Reason ?? Translations.Mark("The works could not be built there.");
            long spent = build.CostCents + (long)math.round(build.Grading.Cost * 100.0);
            // TRANSLATORS: A name or label in the state roundabout command. Short text: keep the translation short too
            RoadStateAsks.Finish(entityManager, RequestId, Reason, spent, -1, Translations.Mark("a roundabout"));
        }

        public string PayloadId => "state.roundabout";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Point.x);
            o.Write(Point.y);
            o.Write(Point.z);
            o.Write((byte)Size);
        }

        [ProposalPayloadReader("state.roundabout")]
        static StateRoundaboutCommand ReadPayload(BinaryReader i)
        {
            var point = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            return new StateRoundaboutCommand(point, (RoundaboutSize)i.ReadByte());
        }
    }

    /// <summary>
    /// The mayor asks the state to rebuild a road as <see cref="Section"/> (issue #829): a state road,
    /// which the municipality may not change, or a road whose buried lines of the state's the rebuild
    /// would change (which the municipality's rebuild keeps as they are, issue #818).
    /// </summary>
    public sealed class LobbyForRebuildCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly CrossSection Section;
        public readonly long EstimateCents;
        public readonly int CityShareBp;

        public LobbyForRebuildCommand(float3 point, CrossSection section, long estimateCents, int cityShareBp = 0)
        {
            Point = point;
            Section = section?.Clone();
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Point)) ? null : "the place must be finite",
            RoadStateAsks.Share(CityShareBp));

        protected override string Act(PoliticsWorld w)
        {
            if (Section == null)
            {
                return Translations.Mark("The road type asked for is gone.");
            }

            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                // TRANSLATORS: "A road rebuilt as {0}": A heading in the lobby for rebuild command. {0} is a value | "road": A heading in the lobby for rebuild command. Short text: keep the translation short too
                Title = new LocalText("A road rebuilt as {0}", new LocalText(Section.Name ?? Section.Id ?? "road")), // i18n-ignore
                Target = Section.Id,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round(Point.x), (int)Math.Round(Point.z)),
                Payload = new StateRebuildCommand(Point, Section),
            };
            return w.RequestFromState(spec, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>The state rebuilds a road it granted the city's request for (issue #829), as the state, paying for it. Payload <c>state.rebuild</c>.</summary>
    public sealed class StateRebuildCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly CrossSection Section;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        public StateRebuildCommand(float3 point, CrossSection section)
        {
            Point = point;
            Section = section?.Clone();
        }

        public string Validate() => math.all(math.isfinite(Point)) ? null : "the place must be finite";

        /// <summary>The state's own: its road's permission, or <c>state.grid</c> for the lines under a town's road.</summary>
        public string Permission => Section != null && RoadCosts.IsState(Section) ? RoadCosts.StatePermission(Section) : Permissions.StateGrid;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Section == null)
            {
                Reason = Translations.Mark("The road type asked for is gone.");
                RoadStateAsks.Finish(entityManager, RequestId, Reason, 0, -1, Translations.Mark("a road rebuilt"));
                return;
            }

            long startMs = RoadStateAsks.Now(entityManager);
            // Asked for as laid out for the map; the road there may have other sides (#1729).
            Entity there = RoadNetworkEditor.FindSegment(entityManager, Point, RoadSpec.SnapRadius, out _);
            CrossSection section = there != Entity.Null ? RoadNetworkEditor.ForSegment(entityManager, there, Section) : Section;
            var build = new SetCrossSectionCommand(Point, section, GameSession.TerraformContext)
            {
                Issuer = GovernanceActors.Rules, AsState = true, StatePays = true,
            };
            build.Apply(entityManager, tick);
            Reason = build.Applied ? null : build.Reason ?? Translations.Mark("The works could not be built there.");
            long spent = build.CostCents + (long)math.round(build.Grading.Cost * 100.0);
            RoadStateAsks.Finish(entityManager, RequestId, Reason, spent, startMs, Translations.Mark("a road rebuilt"));
        }

        public string PayloadId => "state.rebuild";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Point.x);
            o.Write(Point.y);
            o.Write(Point.z);
            RoadStateAsks.WriteSection(o, Section);
        }

        [ProposalPayloadReader("state.rebuild")]
        static StateRebuildCommand ReadPayload(BinaryReader i)
        {
            var point = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            return new StateRebuildCommand(point, RoadStateAsks.ReadSection(i));
        }
    }

    /// <summary>
    /// The mayor asks the state to lay (or take out, <see cref="Add"/> false) a cable or main of a layer
    /// the ruleset gives the state under the road at <see cref="Point"/> (issue #829): what
    /// <see cref="LayRoadUtilityCommand"/> does with <c>AsState</c>.
    /// </summary>
    public sealed class LobbyForRoadLineCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly UtilityKind Kind;
        public readonly ushort Rating;
        public readonly bool Add;
        public readonly long EstimateCents;
        public readonly int CityShareBp;

        public LobbyForRoadLineCommand(float3 point, UtilityKind kind, ushort rating, bool add, long estimateCents, int cityShareBp = 0)
        {
            Point = point;
            Kind = kind;
            Rating = rating;
            Add = add;
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Point)) ? null : "the place must be finite",
            RoadStateAsks.Share(CityShareBp));

        protected override string Act(PoliticsWorld w)
        {
            LineType line = UtilityCatalog.ForModule(Kind, Rating);
            if (line == null || !Transmission.StateBuilds(UtilityRules.Current, line))
            {
                return Translations.Mark("Only the state's lines are asked of the state.");
            }

            if (Add && UtilityEditor.NotYet(Entities, line, editor: false) is string year) return year;

            var spec = new LobbySpec
            {
                Kind = LobbyKind.Grid,
                Title = line.TitleText,
                Target = line.Id,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round(Point.x), (int)Math.Round(Point.z)),
                Payload = new StateRoadLineCommand(Point, Kind, Rating, Add),
            };
            return w.RequestFromState(spec, Issuer == GovernanceActors.Ai, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>The state lays a cable or main of its own under a road for a request it granted (issue #829). Payload <c>state.roadline</c>.</summary>
    public sealed class StateRoadLineCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly UtilityKind Kind;
        public readonly ushort Rating;
        public readonly bool Add;

        [Net.NotSent] public int RequestId { get; set; }

        public string Reason { get; private set; }

        public StateRoadLineCommand(float3 point, UtilityKind kind, ushort rating, bool add)
        {
            Point = point;
            Kind = kind;
            Rating = rating;
            Add = add;
        }

        public string Validate() => math.all(math.isfinite(Point)) ? null : "the place must be finite";

        public string Permission => Permissions.StateGrid;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            // What the state spends: the line along the road it goes under, priced before it is laid.
            long spent = 0;
            LineType type = UtilityCatalog.ForModule(Kind, Rating);
            Entity segment = RoadNetworkEditor.FindSegment(entityManager, Point, RoadSpec.SnapRadius, out _);
            if (type != null && segment != Entity.Null && Add)
            {
                RoadSegment road = entityManager.GetComponentData<RoadSegment>(segment);
                spent = UtilityEditor.LineCostCents(type, road.Curve, road.Length);
            }

            var lay = new LayRoadUtilityCommand(Point, Kind, Rating, Add) { AsState = true };
            lay.Apply(entityManager, tick);
            Reason = lay.Changed ? null : UtilityEditor.CheckRoadModule(entityManager, Point, Kind, Rating, Add, false, true)
                                          ?? Translations.Mark("The state could not lay the line there.");
            RoadStateAsks.Finish(entityManager, RequestId, Reason, spent, -1, Translations.Mark("a line under a road"));
        }

        public string PayloadId => "state.roadline";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Point.x);
            o.Write(Point.y);
            o.Write(Point.z);
            o.Write((byte)Kind);
            o.Write(Rating);
            o.Write(Add);
        }

        [ProposalPayloadReader("state.roadline")]
        static StateRoadLineCommand ReadPayload(BinaryReader i)
        {
            var point = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            return new StateRoadLineCommand(point, (UtilityKind)i.ReadByte(), i.ReadUInt16(), i.ReadBoolean());
        }
    }

    /// <summary>What the requests and works above share.</summary>
    static class RoadStateAsks
    {
        /// <summary>Why an offered share is refused, or null.</summary>
        public static string Share(int bp) => bp < 0 || bp > 10_000 ? "the city's share is out of range" : null;

        public static long Now(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
        }

        /// <summary>
        /// Settles granted works (what they really cost, and their days when <paramref name="startMs"/> is
        /// not negative, issue #829), or tells the city why the state could not do them.
        /// </summary>
        public static void Finish(EntityManager em, int requestId, string reason, long spentCents, long startMs, string what)
        {
            if (reason == null)
            {
                StateWorks.Settle(requestId, spentCents, startMs < 0 ? 0 : WorksDays(em, startMs));
                return;
            }

            // TRANSLATORS: A text in the road state asks. {0} is the t
            NotificationFeed.Post(Now(em), NotificationArea.Politics, Importance.Warning, Translations.T("The state could not build {0}", Translations.T(what)),
                Translations.T(reason), source: "politics");
        }

        /// <summary>The days until the construction works started at <paramref name="startMs"/> end, or 0 when none were started (built at once).</summary>
        static int WorksDays(EntityManager em, long startMs)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadWorks>());
            using Unity.Collections.NativeArray<RoadWorks> works = q.ToComponentDataArray<RoadWorks>(Unity.Collections.Allocator.Temp);
            long end = startMs;
            foreach (RoadWorks w in works)
            {
                if (w.StartMs == startMs && w.EndMs > end) end = w.EndMs;
            }

            return end <= startMs ? 0 : (int)((end - startMs + Core.Calendar.GameCalendar.MsPerDay - 1) / Core.Calendar.GameCalendar.MsPerDay);
        }

        /// <summary>
        /// A road's cross-section in a saved request: its preset's id and the lines under it. It comes
        /// back as that preset with those lines (other edits to the preset are not kept, as for <c>state.works</c>).
        /// </summary>
        public static void WriteSection(BinaryWriter o, CrossSection section)
        {
            o.Write(section?.Id ?? string.Empty);
            List<UndergroundModule> modules = section?.Modules;
            o.Write(modules?.Count ?? -1);
            if (modules == null) return;
            foreach (UndergroundModule m in modules)
            {
                o.Write((byte)m.Kind);
                o.Write(m.Rating);
                o.Write(m.Offset);
                o.Write(m.Depth);
            }
        }

        public static CrossSection ReadSection(BinaryReader i)
        {
            string id = i.ReadString();
            int count = i.ReadInt32();
            var modules = new List<UndergroundModule>();
            for (int k = 0; k < count; k++)
            {
                modules.Add(new UndergroundModule((UtilityKind)i.ReadByte(), i.ReadUInt16(), i.ReadSingle(), i.ReadSingle()));
            }

            CrossSection preset = string.IsNullOrEmpty(id) ? null : RoadPresets.Get(id, GameSetup.Current.TrafficSides);
            if (preset == null || count < 0) return preset;
            CrossSection section = preset.Clone();
            section.Modules.Clear();
            section.Modules.AddRange(modules);
            return section;
        }
    }
}
