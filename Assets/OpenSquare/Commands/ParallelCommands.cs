using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Networks.Parallel;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lays every strand of a parallel template along one drawn path: roads,
    /// cycle tracks and footpaths as road segments, utility lines as spans
    /// between poles or joints, and rows of props, each at its exact offset.
    /// The plan is worked out again here from the path and the template (the
    /// same pure code the tool's preview uses), so replays build the same.
    /// All or nothing: if any strand cannot be built, nothing is.
    /// Rail strands wait for the rail network: they are counted, not built.
    /// </summary>
    public sealed class BuildParallelCommand : ISimCommand, IIssuedCommand, IMultiGovernedCommand, IValidatedCommand, IOwnedCommand
    {
        /// <summary>
        /// The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500):
        /// a path of at most <see cref="ParallelLayout.MaxGuidePieces"/> pieces and <see cref="ParallelLayout.MaxGuideLength"/>
        /// metres, and a template of at most <see cref="ParallelLayout.MaxStrands"/> strands (issue #1061), as the tool makes.
        /// Every strand is offset along the whole path, so both bound the work every machine does.
        /// </summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Given("Guide", Guide),
            CommandLimits.Given("Template", Template),
            Guide == null || Guide.Length == 0 ? null : ParallelLayout.GuideProblem(Guide),
            Template == null ? null : ParallelLayout.StrandsProblem(Template));

        /// <summary>
        /// Every kind of strand needs its own permission: roads, utility lines
        /// and props. Rail strands are not built yet, so they need none.
        /// </summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            if (Template?.Strands == null) yield break;
            bool road = false, utility = false, props = false;
            foreach (ParallelStrand s in Template.Strands)
            {
                if (s == null) continue;
                road |= s.Kind == StrandKind.Road && !(AlongExisting && OnGuide(s));
                utility |= s.Kind == StrandKind.Utility;
                props |= s.Kind == StrandKind.PropRow;
            }

            if (road) yield return Permissions.RoadsBuild;
            // A regional layer's lines are the region's to build, as a line drawn on its own (issue #1408).
            if (utility) yield return RegionalNetworks.Route(Permissions.UtilitiesBuild, () => OnRegionalLayer());
            if (props) yield return Permissions.PropsPlace;
        }

        bool OnRegionalLayer()
        {
            foreach (ParallelStrand s in Template.Strands)
            {
                if (s?.Kind == StrandKind.Utility && UtilityCatalog.Line(s.Preset) is LineType l && RegionalNetworks.IsRegional(l.Layer)) return true;
            }

            return false;
        }

        /// <summary>
        /// The concessionaires of the layers it lays lines in (issue #1410), when it lays nothing but lines, as a line
        /// drawn on its own (a line that follows a road, issue #696).
        /// </summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em)
        {
            var owners = new List<string>();
            if (Template?.Strands == null) return owners;
            foreach (ParallelStrand s in Template.Strands)
            {
                if (s == null) continue;
                if (s.Kind != StrandKind.Utility) return System.Array.Empty<string>();
                if (UtilityCatalog.Line(s.Preset) is LineType l) owners.AddRange(CommandOwners.UtilityLayer(em, l.Layer));
            }

            return owners;
        }

        /// <summary>Who asked: road strands of the state's roads are only built for the state's office.</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly PlanarCubic[] Guide;
        public readonly ParallelTemplate Template;
        public readonly RoadVerticalMode Vertical;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Tunnelling method, bore layout and bridge type and end heights for road strands, as the road tool's.</summary>
        public readonly DigMethod? Dig;
        public readonly TunnelLayout Layout;
        public readonly RoadShape Shape;

        /// <summary>
        /// The path is an existing road (the tool's "along a road" mode): strands
        /// on it (offset 0) are not built again, the others go beside it.
        /// </summary>
        public readonly bool AlongExisting;

        /// <summary>The two ends of every line span built, pair after pair, for undo (issue #696); used only when it laid nothing but lines.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What the city paid for the line spans, cents.</summary>
        public long LinesPaidCents { get; private set; }

        public int RoadSegments { get; private set; }
        public int LineSpans { get; private set; }
        public int PropsPlaced { get; private set; }

        /// <summary>Rail strands planned but not built: there is no rail network yet.</summary>
        public int RailDeferred { get; private set; }

        /// <summary>Why nothing was built, translated; null when it was.</summary>
        public string Reason { get; private set; }

        public TerraformResult Grading { get; private set; }

        public BuildParallelCommand(IReadOnlyList<PlanarCubic> guide, ParallelTemplate template, RoadVerticalMode vertical = RoadVerticalMode.FollowTerrain,
            bool alongExisting = false, DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default)
            : this(guide, template, vertical, GameSession.TerraformContext, GameSession.IsScenarioEditor, alongExisting, dig, layout, shape)
        {
        }

        public BuildParallelCommand(IReadOnlyList<PlanarCubic> guide, ParallelTemplate template, RoadVerticalMode vertical, TerraformContext context,
            bool editor, bool alongExisting, DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default)
        {
            Dig = dig;
            Layout = layout;
            Shape = shape;
            Guide = new PlanarCubic[guide?.Count ?? 0];
            for (int i = 0; i < Guide.Length; i++) Guide[i] = guide[i];
            Template = template?.Clone();
            Vertical = vertical;
            Context = context;
            Editor = editor;
            AlongExisting = alongExisting;
        }

        /// <summary>Whether a strand is the road the path runs along, in "along a road" mode.</summary>
        public static bool OnGuide(ParallelStrand s) => System.Math.Abs(s.Offset) < 0.05;

        /// <summary>Whether traffic keeps left along a path, so the strands lie the other way round: as in the area its middle runs in (#1729), else as on the map.</summary>
        public static bool LeftTraffic(IReadOnlyList<PlanarCubic> guide)
        {
            TrafficSides sides = SegmentSides.OfMap;
            if (guide != null && guide.Count > 0 && MapSession.HasMap)
            {
                sides = Core.Terrain.Layers.TerritoryLayer.SidesAt(MapSession.Current, ToBezier(guide[guide.Count / 2]).Position(0.5f).xz);
            }

            return sides.Road == TrafficSide.Left;
        }

        /// <summary>Converts a road curve to the plane (heights dropped).</summary>
        public static PlanarCubic ToPlanar(in Bezier3 c) => new PlanarCubic(
            new PlanarPoint(c.A.x, c.A.z), new PlanarPoint(c.B.x, c.B.z), new PlanarPoint(c.C.x, c.C.z), new PlanarPoint(c.D.x, c.D.z));

        /// <summary>Converts a planar curve to a road curve on the ground plane (y = 0, roads find their own height).</summary>
        public static Bezier3 ToBezier(in PlanarCubic c) => new Bezier3(
            new float3((float)c.A.X, 0f, (float)c.A.Z), new float3((float)c.B.X, 0f, (float)c.B.Z),
            new float3((float)c.C.X, 0f, (float)c.C.Z), new float3((float)c.D.X, 0f, (float)c.D.Z));

        /// <summary>
        /// The wood the city's road strands of <paramref name="plans"/> would fell (issue #1823), as <see cref="Apply"/> finds
        /// it: for the tool, before the click. Strands that cannot be built are left out. None in the scenario editor.
        /// </summary>
        public List<Core.Forestry.ForestStands.Felling> WoodOf(EntityManager em, IEnumerable<StrandPlan> plans)
        {
            var wood = new List<Core.Forestry.ForestStands.Felling>();
            if (Context == TerraformContext.ScenarioEditor) return wood;
            foreach (StrandPlan p in plans)
            {
                if (!p.Ok || p.Strand.Kind != StrandKind.Road || (AlongExisting && OnGuide(p.Strand))) continue;
                CrossSection section = ParallelStrandCatalog.Road(p.Strand.Preset);
                if (RoadCosts.OwnerOf(section) != TransportOwner.Municipal) continue;
                foreach (PlanarCubic piece in p.Path)
                {
                    Bezier3 curve = ToBezier(piece);
                    RoadPlan plan = RoadNetworkEditor.WithEndpointSnap((float)p.SnapRadius, () => RoadNetworkEditor.Plan(em, curve, section, Vertical, Context, Dig, Layout, Shape));
                    if (plan.Valid) wood.Add(plan.Wood);
                }
            }

            return wood;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            if (Template == null || Guide.Length == 0)
            {
                Reason = Translations.T("Nothing to build.");
                return;
            }

            List<StrandPlan> plans = ParallelLayout.Plan(Guide, Template, ParallelStrandCatalog.Instance, LeftTraffic(Guide));
            foreach (StrandPlan p in plans)
            {
                if (!p.Ok)
                {
                    // TRANSLATORS: A text in the build parallel command. {0} is the index; {1} is the problem
                    Reason = Translations.T("Strand {0}: {1}", p.Index + 1, p.Problem);
                    return;
                }
            }

            // Check everything first, so a strand that cannot be built stops them all.
            long utilityEstimate = 0;

            // The city's whole bill (issue #886): its road strands with their earthworks, bridges and tunnels
            // (paid after they are built), and the lines it pays for itself.
            long cityBill = 0;
            var wood = new List<Core.Forestry.ForestStands.Felling>();
            foreach (StrandPlan p in plans)
            {
                if (AlongExisting && OnGuide(p.Strand)) continue;
                switch (p.Strand.Kind)
                {
                    case StrandKind.Road:
                        CrossSection section = ParallelStrandCatalog.Road(p.Strand.Preset);
                        if (BuildRoadCommand.MotorwayRefusal(em, section, Context == TerraformContext.ScenarioEditor) is string motorway) // #654
                        {
                            Reason = motorway;
                            return;
                        }

                        bool cityPays = RoadCosts.OwnerOf(section) == TransportOwner.Municipal;
                        foreach (PlanarCubic piece in p.Path)
                        {
                            Bezier3 curve = ToBezier(piece);
                            RoadPlan plan = RoadNetworkEditor.WithEndpointSnap((float)p.SnapRadius,
                                () => RoadNetworkEditor.Plan(em, curve, section, Vertical, Context, Dig, Layout, Shape));
                            if (!plan.Valid)
                            {
                                // TRANSLATORS: A text in the build parallel command. {0} is the index; {1} is the why
                                Reason = Translations.T("Strand {0}: {1}", p.Index + 1, RoadPlanText.Why(plan, section)); // the road tool's words (#1181)
                                return;
                            }

                            if (cityPays && Context != TerraformContext.ScenarioEditor)
                            {
                                cityBill += RoadBills.StreetCents(plan, section, curve);
                                wood.Add(plan.Wood);
                            }
                        }

                        break;
                    case StrandKind.Utility:
                        LineType type = UtilityCatalog.Line(p.Strand.Preset);
                        bool cityRuns = !Editor && UtilityEditor.OperatorOf(em, type.Layer) != UtilityOperator.Concession;
                        List<float3> joints = LineJoints(em, type, p);
                        for (int i = 1; i < joints.Count; i++)
                        {
                            float3 a = joints[i - 1], b = joints[i];
                            string why = UtilityEditor.WithEndpointSnap(JointSnap, () => UtilityEditor.CheckLine(em, type, a, b, Editor));
                            if (why != null)
                            {
                                // TRANSLATORS: A text in the build parallel command. {0} is the index; {1} is the t
                                Reason = Translations.T("Strand {0}: {1}", p.Index + 1, Translations.T(why));
                                return;
                            }

                            long line = UtilityEditor.LineCostCents(type, a, b);
                            utilityEstimate += line;
                            if (cityRuns) cityBill += line;
                        }

                        string broke = PlaceUtilityFacilityCommand.CannotAfford(em, type.Layer, utilityEstimate, Editor);
                        if (broke != null)
                        {
                            // TRANSLATORS: A text in the build parallel command. {0} is the index; {1} is the t
                            Reason = Translations.T("Strand {0}: {1}", p.Index + 1, Translations.T(broke));
                            return;
                        }

                        break;
                }
            }

            if (FellingPermit.Refuse(Issuer, wood.ToArray()) is string permit)   // #1823
            {
                Reason = Translations.T(permit);
                return;
            }

            cityBill -= Simulation.Zoning.WoodlandWorks.SharedCents(wood); // what two strands share is felled once
            if (!RoadCharges.CanAfford(TransportOwner.Municipal, cityBill))
            {
                Reason = Translations.T(RoadCharges.Refuse(em, Issuer, Translations.Mark("The city cannot afford these roads and lines.")));
                return;
            }

            TerraformResult grading = default;
            foreach (StrandPlan p in plans)
            {
                if (AlongExisting && OnGuide(p.Strand)) continue;
                switch (p.Strand.Kind)
                {
                    case StrandKind.Road:
                        BuildRoadStrand(em, p, ref grading);
                        break;
                    case StrandKind.Utility:
                        BuildLineStrand(em, p);
                        break;
                    case StrandKind.Rail:
                        RailDeferred++;
                        break;
                }
            }

            // Props last, so they stand beside what was just built.
            foreach (StrandPlan p in plans)
            {
                if (p.Strand.Kind != StrandKind.PropRow || p.Props.Count == 0) continue;
                var positions = new float2[p.Props.Count];
                var yaws = new float[p.Props.Count];
                for (int i = 0; i < positions.Length; i++)
                {
                    positions[i] = new float2((float)p.Props[i].point.X, (float)p.Props[i].point.Z);
                    yaws[i] = (float)p.Props[i].heading;
                }

                var place = new PlaceAssetsCommand(ParallelStrandCatalog.PropId(p.Strand.Preset), positions, yaws);
                place.Apply(em, tick);
                if (place.Placed > 0) PropsPlaced += place.Placed;
            }

            Grading = grading;
        }

        void BuildRoadStrand(EntityManager em, StrandPlan p, ref TerraformResult grading)
        {
            CrossSection section = ParallelStrandCatalog.Road(p.Strand.Preset);
            TransportOwner owner = RoadCosts.OwnerOf(section);
            if (RoadCosts.IsState(section) && !GovernanceSession.Allows(Issuer, RoadCosts.StatePermission(section)))
            {
                return;
            }

            foreach (PlanarCubic piece in p.Path)
            {
                Bezier3 curve = ToBezier(piece);
                TerraformResult g = default;
                RoadGrading.StructureResult s = default;
                var created = new List<Entity>();
                RoadSegments += RoadNetworkEditor.WithEndpointSnap((float)p.SnapRadius,
                    () => RoadNetworkEditor.BuildRoad(em, curve, section, Vertical, Context, out g, out s, Dig, Layout, Shape, created));
                grading = new TerraformResult { Volume = grading.Volume + g.Volume, Cost = grading.Cost + g.Cost };
                if (Context != TerraformContext.ScenarioEditor)
                {
                    // The road itself, paid by its owner like a road drawn on its own.
                    long cents = 0;
                    foreach (Entity segment in created)
                    {
                        RoadSegment built = em.GetComponentData<RoadSegment>(segment);
                        long paid = UtilityEditor.RoadBuildCost(section, built.Curve, built.Length).Total;
                        RoadCharges.RecordPaid(em, segment, paid); // refunded from what was paid (issue #543)
                        cents += paid;
                    }

                    RoadCharges.Pay(owner, cents, section, RoadCharges.SiteAt((curve.A + curve.D) * 0.5f));
                    RoadCharges.RecordStructures(em, created, s); // #1765
                }

                RoadCharges.PayGrading(owner, g.Cost);
                RoadCharges.PayStructures(owner, s.Cost, section, RoadCharges.SiteAt((curve.A + curve.D) * 0.5f));
                RoadSegments += RoadNetworkEditor.CutAtCrests(em, created);   // #1345, as BuildRoadCommand
            }
        }

        void BuildLineStrand(EntityManager em, StrandPlan p)
        {
            LineType type = UtilityCatalog.Line(p.Strand.Preset);
            List<float3> joints = LineJoints(em, type, p);
            var ends = new List<float3>(UndoPoints);
            for (int i = 1; i < joints.Count; i++)
            {
                float3 a = joints[i - 1], b = joints[i];
                long cost = 0;
                Entity line = UtilityEditor.WithEndpointSnap(JointSnap, () => UtilityEditor.BuildLine(em, type, a, b, Editor, out _, out cost));
                if (line == Entity.Null) continue;
                LineSpans++;
                long paid = PlaceUtilityFacilityCommand.Charge(em, type.Layer, cost, Editor, RoadCharges.SiteAt((a + b) * 0.5f));
                LinesPaidCents += paid;
                NetworkBuilt.Stamp(em, line, paid); // its build day and price (#902)
                UtilityLine built = em.GetComponentData<UtilityLine>(line);
                ends.Add(em.GetComponentData<UtilityPoint>(built.A).Position);
                ends.Add(em.GetComponentData<UtilityPoint>(built.B).Position);
            }

            UndoPoints = ends.ToArray();
        }

        /// <summary>How near two joints are one, metres: the spans of a strand join each other and nothing beside them.</summary>
        const float JointSnap = 0.05f;

        /// <summary>
        /// The joints of a line strand on the ground: its two ends moved onto what they join there (not a sibling
        /// strand's), those in between as planned, so that a pole of another line beside them never takes one and
        /// breaks the strand (issue #696). An end moves no further than leaves its span long enough to build.
        /// </summary>
        static List<float3> LineJoints(EntityManager em, LineType type, StrandPlan p)
        {
            var joints = new List<float3>(p.Joints.Count);
            foreach (PlanarPoint j in p.Joints) joints.Add(Ground(j));
            int last = joints.Count - 1;
            if (last < 1) return joints;
            float ends = (float)System.Math.Min(p.SnapRadius, UtilityEditor.SnapRadius);
            float share = last == 1 ? 0.5f : 1f;
            float3 a = joints[0], b = joints[last];
            float first = (math.distance(a.xz, joints[1].xz) - UtilityEditor.MinLineLength) * share;
            float final = (math.distance(b.xz, joints[last - 1].xz) - UtilityEditor.MinLineLength) * share;
            joints[0] = UtilityEditor.JoinedEnd(em, type, a, math.clamp(first, JointSnap, ends));
            joints[last] = UtilityEditor.JoinedEnd(em, type, b, math.clamp(final, JointSnap, ends));
            return joints;
        }

        static float3 Ground(PlanarPoint p)
        {
            float x = (float)p.X, z = (float)p.Z;
            return new float3(x, MapSession.HasMap ? MapSession.GroundHeight(x, z) : 0f, z);
        }
    }
}
