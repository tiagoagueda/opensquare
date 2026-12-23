using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a real place's streets from OpenStreetMap (<see cref="OsmStreetNetwork"/>)
    /// through the road editor, piece by piece, as if a player had drawn them:
    /// each with its own cross-section from its tags, joined where OSM joins
    /// them. Bridges that cross other streets are lifted over them and tunnels
    /// sunk under them; other bridges and tunnels keep one even grade between
    /// their ends, as the road tool lays them. A curve the editor refuses is
    /// tried again as straight pieces along the OSM line, a bridge or tunnel
    /// that cannot be built as one on the ground, and a street refused over
    /// water (an untagged bridge) as a viaduct.
    ///
    /// Railways come the same way (issue #206): a piece whose profile carries a
    /// railway formation is laid as that railway, with its gauge, power and
    /// speed, on the running side of its kind; where OSM has a street and a
    /// railway share a node they meet at a level crossing.
    ///
    /// The existing city is already there, so it costs nothing and nothing is
    /// graded at a price (scenario-editor context). Only the central government
    /// may issue it, as it builds state roads too; a new game queues it from the
    /// rules (<see cref="EnqueueFromMap"/>).
    /// </summary>
    /// <summary>
    /// A street or railway piece the city import could not build (issue #1098): its OSM way,
    /// its ends, what it is, and why the road editor refused it, first as mapped and at the
    /// last fallback tried. For the network audit; never sent between machines.
    /// </summary>
    public struct StreetRefusal
    {
        public long WayId;

        /// <summary>The piece's ends on the map, metres.</summary>
        public float AX, AZ, DX, DZ;

        /// <summary>The OSM highway tag, "railway: kind" for a railway, "tram track" for a tram way off the street, or "?".</summary>
        public string What;

        public bool Bridge, Tunnel;
        public float Length;
        public RoadPlan.Problem First, Last;
        public string FirstDetail, LastDetail;

        /// <summary>Built straight by straight with some straights refused (#1248): the rest of the piece stands, these are its gaps.</summary>
        public bool Partial;

        /// <summary>For a <see cref="Partial"/> piece: the straights it was tried as, how many were refused, and their length in metres.</summary>
        public int Straights, Gaps;
        public float GapLength;
    }

    public sealed partial class ImportStreetsCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        /// <summary>The pieces this batch refused, with why (issue #1098); filled while <see cref="KeepRefusals"/>.</summary>
        [Net.NotSent] public List<StreetRefusal> Refusals { get; private set; } = new List<StreetRefusal>();

        /// <summary>Whether batches record each refused piece in <see cref="Refusals"/> (the network audit turns it on).</summary>
        public static bool KeepRefusals;

        // The first attempt's refusal of the piece being built (the curve as mapped).
        static RoadPlan.Problem s_FirstRefusal;
        static string s_FirstDetail;

        // The straights of the piece being built that were refused when others were built (#1248): what is left of a partial build.
        static int s_Straights, s_Gaps;
        static float s_GapLength;
        static RoadPlan.Problem s_GapProblem;
        static string s_GapDetail;

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.Given("Pieces", Pieces);

        /// <summary>The pieces to build, in order.</summary>
        public readonly IReadOnlyList<OsmStreetPiece> Pieces;

        /// <summary>Pieces built only in part, some of their straights refused (#1248); counted in <see cref="Refused"/>, not in <see cref="Built"/>.</summary>
        public int PartialBuilds { get; private set; }

        /// <summary>Pieces built (at least one segment) and refused; segments created.</summary>
        public int Built { get; private set; }
        public int Refused { get; private set; }
        public int Segments { get; private set; }

        public string Permission => Permissions.StateRoads;

        /// <summary>How close an end must be to an existing node to join it: OSM's shared nodes land exactly on each other.</summary>
        public const float JoinRadius = 0.5f;

        /// <summary>
        /// More batches of the same import follow this one (issue #1100): the work that follows road edits
        /// (the lanes, the map's layers, the presenters) waits for the last batch (<see cref="RoadImport"/>),
        /// and the road editor's spatial index is kept for the next batch. The streets built are the same either way.
        /// </summary>
        public readonly bool MoreToCome;

        /// <summary>
        /// With the last batch: the ground where the motorways are drawn is graded by the <see cref="GradeDrawnBedsCommand"/>s that
        /// follow, a few beds each, so no frame waits for all of them (#1238); the last of those ends the hold. Otherwise the last batch grades it itself.
        /// </summary>
        public readonly bool BedsToCome;

        /// <summary>How long applying this batch took on this machine, seconds: for the import's batch sizes only, never sent.</summary>
        [Net.NotSent] public double ApplySeconds { get; private set; }

        /// <summary>How much of <see cref="ApplySeconds"/> grading the batch's motorway and trunk beds took (#1238): the import sizes its batches by it too.</summary>
        [Net.NotSent] public double BedSeconds { get; private set; }

        public ImportStreetsCommand(IReadOnlyList<OsmStreetPiece> pieces, bool moreToCome = false, bool bedsToCome = false)
        {
            Pieces = pieces ?? new List<OsmStreetPiece>();
            MoreToCome = moreToCome;
            BedsToCome = bedsToCome;
        }

        public ImportStreetsCommand(OsmStreetNetwork network) : this(network?.Pieces)
        {
        }

        /// <summary>
        /// The streets in a map's folder (<see cref="OsmStreetNetwork.FileName"/>), for its
        /// size and place and the game's traffic side; null when the map has none
        /// or is not of a real place.
        /// </summary>
        public static OsmStreetNetwork LoadForMap(string folder, in MapDefinition map, TrafficSide side, OsmStreetOptions options = null)
        {
            if (string.IsNullOrEmpty(folder) || !map.IsGeographic) return null;
            string path = Path.Combine(folder, OsmStreetNetwork.FileName);
            if (!File.Exists(path)) return null;
            float2 min = map.Min, max = map.Max;
            return OsmStreetNetwork.Load(path, map.CentreLatitude, map.CentreLongitude, new NVector2(min.x, min.y), new NVector2(max.x, max.y),
                side == TrafficSide.Left, options);
        }

        /// <summary>
        /// Queues the open map's streets, for a new game on a real place that
        /// imports the existing city. Returns the command, or null when the map
        /// has no streets.
        /// </summary>
        public static ImportStreetsCommand EnqueueFromMap(OsmStreetOptions options = null)
        {
            if (!MapSession.HasMap) return null;
            OsmStreetNetwork network = LoadForMap(MapSession.Folder, MapSession.Current.Definition, GameSetup.Current.TrafficSides.Road, options);
            if (network == null || network.Pieces.Count == 0) return null;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated) ImportHeights.PlanWhole(world.EntityManager, network.Pieces);   // #1207
            var command = new ImportStreetsCommand(network);
            CommandQueue.EnqueueFromRules(command);
            return command;
        }

        /// <summary>
        /// Whether the import searches the roads through the editor's spatial index
        /// (issue #566, <c>RoadNetworkEditor.WithSpatialIndex</c>); the same
        /// result either way, so tests turn it off to compare with the plain scan.
        /// </summary>
        public static bool SpatialIndex = true;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // A real map's links between rail systems (a metro depot's connection to the main line) stand as mapped (#433).
                RoadNetworkEditor.AllowingSystemLinks(() =>
                {
                    if (SpatialIndex) RoadNetworkEditor.WithSpatialIndex(entityManager, () => BuildAll(entityManager), keep: MoreToCome || BedsToCome);
                    else BuildAll(entityManager);
                    SystemLinks = RoadNetworkEditor.SystemLinksBuilt;
                    return 0;
                });
            }
            finally
            {
                // What follows road edits waits for the import's last batch (issue #1100), then looks once.
                if (MoreToCome || BedsToCome) RoadImport.Hold(entityManager, tick);
                else RoadImport.Release(entityManager);
                ApplySeconds = clock.Elapsed.TotalSeconds;
                BedSeconds = ImportHeights.BedSeconds;
            }
        }

        /// <summary>
        /// Junctions the map has between two rail systems' tracks that the track tool
        /// would refuse (#433: a metro depot's link to the main line, a shared station
        /// throat), built as mapped so no piece is lost to the order pieces come in.
        /// </summary>
        public int SystemLinks { get; private set; }

        int BuildAll(EntityManager entityManager)
        {
            s_SteepLinks = 0;   // #1112, StreetImportCommands.Steep.cs
            s_Replanned = 0;    // #1245, StreetImportCommands.Gore.cs
            s_Adjusted = 0;     // #1238, StreetImportCommands.Limits.cs
            var sections = new OsmStreetSections { RailSides = GameSetup.Current.TrafficSides };
            var edgeHeights = new Dictionary<int, float2>();
            long phase = ImportPhases.Start();
            DeckJoin decks = ReadDecks(entityManager);   // the landmarks' decks, placed before (#925, StreetImportCommands.DeckEnds.cs)
            ImportPhases.Stop("batch: landmark decks read", phase);
            phase = ImportPhases.Start();
            float[] radii = OsmStreetNetwork.RoadRadii(Pieces);   // each street's curves read over a length of it (#1123)
            ImportPhases.Stop("batch: curve radii read", phase);
            phase = ImportPhases.Start();
            ImportHeights.Prepare(entityManager, Pieces, sections);   // railways' and bridges' heights, the batch as a whole (#1113, ImportHeights.cs)
            ImportPhases.Stop("batch: railway and bridge heights planned", phase);
            int[] order = OsmStreetNetwork.BuildOrder(Pieces);   // a ramp down from a structure from its end back (#1211)
            // Each road's grading leaves the motorways' and trunk roads' beds beside it alone (#1207, RoadNetworkEditor.KeptBeds.cs).
            return RoadNetworkEditor.WithKeptBeds(ImportHeights.Beds, () => RoadNetworkEditor.WithEndpointSnap(JoinRadius, () =>
            {
                foreach (int index in order)
                {
                    OsmStreetPiece mapped = Pieces[index];
                    ImportPhases.Kind = mapped.Profile?.Rail != null ? "rail" : null;   // a railway's steps also apart (#1100)
                    phase = ImportPhases.Start();   // where the import's time goes (issue #1100)
                    OsmStreetProfile profile = FitCurveSpeed(mapped.Profile, radii[index]);
                    CrossSection pieceSection = sections.For(profile);
                    OsmStreetPiece piece = FitToDecks(entityManager, mapped, pieceSection, decks, edgeHeights);
                    ImportPhases.Stop("piece: section and landmark decks", phase);
                    if (piece == null) continue; // a landmark's deck is this street
                    s_FirstRefusal = RoadPlan.Problem.None;
                    s_FirstDetail = null;
                    s_Straights = s_Gaps = 0;
                    s_GapLength = 0f;
                    s_GapProblem = RoadPlan.Problem.None;
                    s_GapDetail = null;
                    s_OverLimit = RoadPlan.Problem.None;
                    s_OverLimitDetail = null;
                    RoadNetworkEditor.TakeThroughLandmark();   // forgets the last piece's (#1212)
                    phase = ImportPhases.Start();
                    if (profile != mapped.Profile) Slowed++;
                    int created = mapped.Profile?.Rail != null && !OsmStreetSections.IsTramTrack(mapped.Profile) // tram track curves as streets do (#1327)
                        ? RoadNetworkEditor.WithImportRailCurve(RailLeastRadius(mapped.Profile.Rail), mapped.Turnout,
                            () => BuildPiece(entityManager, piece, pieceSection, edgeHeights))
                        : RoadNetworkEditor.WithImportCurve(radii[index], ImportCurves.IsRamp(mapped.Profile?.Highway),
                            () => BuildPiece(entityManager, piece, pieceSection, edgeHeights));
                    ImportPhases.Stop(created > 0 ? "piece: built (all of it)" : "piece: refused (all of it)", phase);
                    Segments += created;
                    if (RoadNetworkEditor.TakeThroughLandmark() && created > 0 && s_OverLimit == RoadPlan.Problem.None)
                    {
                        // Mapped through a landmark's pier or tower (#1212, RoadNetworkEditor.ImportLandmarks.cs): built, with a warning.
                        s_OverLimit = RoadPlan.Problem.Pier;
                        s_OverLimitDetail = ThroughLandmarkDetail;
                    }

                    if (created > 0 && s_Gaps == 0)
                    {
                        Built++;
                        if (s_OverLimit != RoadPlan.Problem.None)
                        {
                            // Built as mapped over its limit (#1245, #1238, StreetImportCommands.Gore.cs and .Limits.cs): a warning, not a gap.
                            OverLimitBuilt++;
                            if (KeepRefusals) OverLimit.Add(OverLimitOf(piece));
                        }
                    }
                    else if (created > 0)
                    {
                        // Built straight by straight with some straights refused (#1248): a refusal, with its gaps. What is
                        // built stays; the stubs rule leaves it alone, as its far end may belong to a street that goes on.
                        Refused++;
                        PartialBuilds++;
                        if (KeepRefusals) Refusals.Add(PartialRefusalOf(piece));
                    }
                    else
                    {
                        Refused++;
                        if (KeepRefusals) Refusals.Add(RefusalOf(piece));
                        NoteRefused(piece);
                        NoteRefusedRoad(piece);   // a gore it leaves one-sided is reported (#1245)
                    }
                }

                ImportPhases.Kind = null;
                SteepLinks = s_SteepLinks;
                Replanned = s_Replanned;
                Adjusted = s_Adjusted;

                // Short streets left ending where a refused piece would have gone on (issue #1112, StreetImportCommands.Stubs.cs).
                long stubs = ImportPhases.Start();
                DropStubs(entityManager);
                ImportPhases.Stop("batch: stubs of refused streets dropped", stubs);

                // Nodes a refused piece left with car arms on one side only (#1245, StreetImportCommands.Gore.cs).
                long gores = ImportPhases.Start();
                CheckGores(entityManager);
                ImportPhases.Stop("batch: one-sided gores checked", gores);

                if (decks != null) BarHairpins(entityManager);   // no turning round where a landmark's deck ends (#1205)

                // The ground under the motorways and trunk roads where they are drawn beside their line, once all stand (#1205, #1207).
                if (!MoreToCome && !BedsToCome)
                {
                    long drawn = ImportPhases.Start();
                    RoadNetworkEditor.GradeDrawnBeds(entityManager);
                    ImportPhases.Stop("import: beds graded where the roads are drawn", drawn);
                    // And the walls where two of the roads lie side by side at different heights (#1205, RoadNetworkEditor.SideWalls.cs).
                    long walls = ImportPhases.Start();
                    RoadNetworkEditor.BuildSideWalls(entityManager);
                    ImportPhases.Stop("import: walls between roads at different heights", walls);
                }
                // Signals and crossings where OSM has them (issue #566), once the batch's streets stand.
                long controls = ImportPhases.Start();
                foreach (OsmStreetPiece piece in Pieces)
                {
                    if (piece.Points == null || piece.Points.Length < 2) continue;
                    if (piece.StartControl != OsmStreetControl.None) ApplyControl(entityManager, piece.A, piece.Points[1], piece.StartControl, piece.Profile);
                    if (piece.EndControl != OsmStreetControl.None) ApplyControl(entityManager, piece.D, piece.Points[piece.Points.Length - 2], piece.EndControl, piece.Profile);
                }

                ImportPhases.Stop("batch: signals and crossings", controls);
                RoadNetworkEditor.LayImportedCrossovers(entityManager, Pieces);   // OSM's crossovers inside a formation (#1116)
                return 0;
            }));
        }

        /// <summary>What the audit is told of a piece built through a landmark's pier or tower as mapped (#1212).</summary>
        public const string ThroughLandmarkDetail = "through a landmark's pier or tower, as mapped: the landmark's piers are placed by estimate";

        /// <summary>Pieces built signed slower than OSM says, for a curve tighter than their class allows at its limit (issue #1123).</summary>
        public int Slowed { get; private set; }

        /// <summary>
        /// The profile a street piece is built with for its curves (issue #1123): its own when its
        /// radius, read over a length of the street, allows its limit (or its class may curve tighter
        /// and traffic slows there); else a copy signed at the fastest whole 5 km/h its curve allows
        /// (a ramp at its own design speed, <see cref="ImportCurves"/>). A curve no car could drive keeps
        /// its own, and the road editor refuses it. Railways keep theirs: their kind's rules hold.
        /// </summary>
        static OsmStreetProfile FitCurveSpeed(OsmStreetProfile profile, float radius)
        {
            if (profile == null || profile.Rail != null || profile.Class == RoadClass.Footway) return profile;
            float limitKmh = profile.SpeedLimit * 3.6f;
            float fitted = ImportCurves.FittedLimitKmh(profile.Class, limitKmh, radius, ImportCurves.IsRamp(profile.Highway));
            return fitted > 0f && fitted < limitKmh - 0.01f ? OsmStreetNetwork.WithSpeedLimit(profile, fitted / 3.6f) : profile;
        }

        /// <summary>
        /// The least radius an imported piece of track keeps to (issue #1116): what its speed needs,
        /// a station, yard or siding's at its service speed (<see cref="ImportCurves.RailLeastRadius"/>).
        /// </summary>
        static float RailLeastRadius(Core.Rail.RailCrossSection rail) =>
            ImportCurves.RailLeastRadius(Core.Rail.RailRules.Current, rail.Kind, rail.SpeedLimit, rail.GaugeMm);

        /// <summary>Signals and crossings applied (issue #566).</summary>
        public int Controls { get; private set; }

        /// <summary>Toll barriers and electronic tolls applied (#1369).</summary>
        public int Tolls { get; private set; }

        /// <summary>
        /// OSM's control at a street's end (issue #566), mapped to the junction
        /// settings the player has: signals at the node (when it is still the
        /// game's choice), and a marked or unmarked crossing over the street's
        /// arm there (only one arm of a node of two, a crossing in mid-street).
        /// A toll booth or gantry on a motorway or trunk road (#1369) is a toll
        /// barrier or an electronic toll at its node, charging the ruleset's
        /// default for the road's class, where the node joins two roads (a toll
        /// is a point along one road): at a junction of three or more it is
        /// left as it is, and the audit tells it (<c>toll-not-imported</c>).
        /// </summary>
        void ApplyControl(EntityManager em, NVector2 end, NVector2 inward, OsmStreetControl control, OsmStreetProfile profile)
        {
            Entity node = RoadNetworkEditor.FindNode(em, At(end), 1f);
            if (node == Entity.Null) return;
            if ((control & OsmStreetControl.Toll) != 0 && OsmStreetNetwork.TakesTolls(profile) && JunctionEditor.Get(em, node).IsAuto &&
                TollDefaults.Imported(control, profile.Class) is JunctionSettings toll &&
                JunctionSettings.Allowed(toll.Control, JunctionArms.VehicleArms(em, node)))
            {
                if (JunctionEditor.Set(em, node, toll)) Tolls++;
            }
            if ((control & OsmStreetControl.Signals) != 0 && JunctionEditor.Get(em, node).IsAuto &&
                JunctionSettings.Allowed(IntersectionControl.Signal, JunctionArms.VehicleArms(em, node)))
            {
                if (JunctionEditor.Set(em, node, JunctionSettings.Of(IntersectionControl.Signal))) Controls++;
            }

            CrossingRule rule = (control & OsmStreetControl.MarkedCrossing) != 0 ? CrossingRule.Marked
                : (control & OsmStreetControl.UnmarkedCrossing) != 0 ? CrossingRule.Unmarked : CrossingRule.Auto;
            if (rule == CrossingRule.Auto) return;
            Entity segment = JunctionEditor.ArmTowards(em, node, At(inward));
            if (segment == Entity.Null) return;
            if (JunctionArms.VehicleArms(em, node) <= 2 && AnyCrossingSet(em, node)) return;
            ArmSettings arm = JunctionEditor.GetArm(em, node, segment);
            if (arm.Crossing != CrossingRule.Auto) return;
            arm.Crossing = rule;
            if (JunctionEditor.SetArm(em, node, segment, arm)) Controls++;
        }

        static bool AnyCrossingSet(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<NodeSegment>(node)) return false;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (JunctionEditor.GetArm(em, node, s.Segment).Crossing != CrossingRule.Auto) return true;
            }

            return false;
        }

        static RoadVerticalMode ModeOf(OsmStreetPiece piece)
        {
            if (piece.Tunnel || (piece.Lifted && piece.Profile.Level < 0)) return RoadVerticalMode.ConstantSlopeTunnel;
            if (piece.Bridge || piece.Lifted) return RoadVerticalMode.ConstantSlopeElevated;
            return RoadVerticalMode.FollowTerrain;
        }

        /// <summary>How high a lifted street stands over the ground per level: the most any road needs below a deck, the deck, and a margin.</summary>
        static float LiftPerLevel()
        {
            float clearance = 0f;
            for (int c = 0; c <= (int)RoadClass.Trunk; c++) clearance = math.max(clearance, RoadEngineering.MinClearance((RoadClass)c));
            return clearance + RoadEngineering.DeckDepth + 0.5f;
        }

        /// <summary>
        /// How deep a sunk street runs per level: deep enough to be in a tunnel any road may cross over,
        /// and for its own section's tunnel (a railway's overhead line, a road's wires; #1096).
        /// </summary>
        static float SinkPerLevel(CrossSection section)
        {
            float depth = 0f;
            for (int c = 0; c <= (int)RoadClass.Trunk; c++) depth = math.max(depth, RoadEngineering.TunnelFrom((RoadClass)c));
            if (section != null) depth = math.max(depth, Simulation.Underground.UndergroundTunnels.TunnelFrom(section));
            return depth + 0.5f;
        }

        /// <summary>Sinks the ends of an import's tunnels as deep as all of each needs to be in its tunnel (#1205, <see cref="ImportSinks"/>), before its first batch.</summary>
        public static void SinkTunnels(IReadOnlyList<OsmStreetPiece> pieces)
        {
            var sections = new OsmStreetSections { RailSides = Core.Setup.GameSetup.Current.TrafficSides };
            var depths = new Dictionary<OsmStreetProfile, float>();
            TerrainMap map = MapSession.Current;
            ImportSinks.Set(pieces, (x, z) => map.BaseHeightAt(new float2((float)x, (float)z)), p => Depth(p), p => Depth(p) - 0.5);   // SinkPerLevel's margin

            float Depth(OsmStreetPiece p)
            {
                if (!depths.TryGetValue(p.Profile, out float depth)) depths[p.Profile] = depth = SinkPerLevel(sections.For(p.Profile));
                return depth;
            }
        }

        static float Ground(NVector2 p) => MapSession.HasMap ? MapSession.Current.HeightAt(new float2(p.X, p.Y)) : 0f;

        static float3 At(NVector2 p) => new float3(p.X, 0f, p.Y);

        /// <summary>Height of a street end: the node already there, or the ground plus its level.</summary>
        static float EndHeight(EntityManager em, NVector2 p, int level, CrossSection section = null, float deeper = 0f)
        {
            Entity node = RoadNetworkEditor.FindNode(em, At(p), JoinRadius);
            if (node != Entity.Null) return em.GetComponentData<RoadNode>(node).Position.y;
            if (level >= 0 && ImportHeights.TryPlanned(p, out float planned)) return planned;   // #1101, #1104 (ImportHeights.cs)
            float offset = level > 0 ? LiftPerLevel() * level : level < 0 ? SinkPerLevel(section) * level - deeper : 0f;   // deeper: #1205, ImportSinks
            return Ground(p) + offset;
        }

        /// <summary>Metres above (below, negative) the ground a point along a bridge or tunnel stands, on its even grade.</summary>
        static float Elevation(OsmStreetPiece piece, float2 heights, NVector2 p, float along, RoadVerticalMode mode)
        {
            float t = piece.EdgeLength > 0f ? math.saturate(along / piece.EdgeLength) : 0f;
            float h = math.lerp(heights.x, heights.y, t) - Ground(p);
            return math.clamp(h, mode.Tunnels() ? -RoadShape.MaxDepth : 0f, RoadShape.MaxElevation);
        }

        static int BuildPiece(EntityManager em, OsmStreetPiece piece, CrossSection section, Dictionary<int, float2> edgeHeights)
        {
            s_Created.Clear();
            LaneControlSpec controls = piece.Profile?.LaneControl; // issue #926: its reversible lanes, or one lane taken in turns
            // Its bridges keep their piers off the streets still to come under it (#1246, StreetImportCommands.Under.cs).
            // Nor is it joined to the streets OSM has it pass over or under (#1205, #1206, StreetImportCommands.Passes.cs).
            DigUnderDecks(em, piece, section);
            // The roads OSM joins it to at its ends are never taken for one of them (#1238).
            int built = RoadNetworkEditor.WithPasses(piece.Passes, piece.Joins, () => RoadNetworkEditor.WithRoadsToCome(RoadsToCome(piece),
                () => BuildPieceSegments(em, piece, LaneControlEditor.ForImport(section, controls), edgeHeights)));
            long phase = ImportPhases.Start();
            foreach (Entity segment in s_Created)
            {
                if (controls != null && em.Exists(segment)) LaneControlEditor.Apply(em, segment, controls, section);
            }

            // Its street's name (issue #566) on every segment it made.
            if (built > 0 && !string.IsNullOrEmpty(piece.Profile?.Name))
            {
                foreach (Entity segment in s_Created)
                {
                    if (em.Exists(segment)) StreetNameEditor.Set(em, segment, piece.Profile.Name);
                }
            }

            s_Created.Clear();
            ImportPhases.Stop("piece: lane controls and street name", phase);
            return built;
        }

        /// <summary>The segments the piece being built made (the road editor adds them).</summary>
        static readonly List<Entity> s_Created = new List<Entity>();

        static int BuildPieceSegments(EntityManager em, OsmStreetPiece piece, CrossSection section, Dictionary<int, float2> edgeHeights)
        {
            RoadVerticalMode mode = ModeOf(piece);
            float2 heights = default;
            if (mode != RoadVerticalMode.FollowTerrain)
            {
                if (!edgeHeights.TryGetValue(piece.Edge, out heights))
                {
                    heights = new float2(EndHeight(em, piece.EdgeStart, piece.EdgeStartLevel, section, piece.SinkStart),
                        EndHeight(em, piece.EdgeEnd, piece.EdgeEndLevel, section, piece.SinkEnd));
                    edgeHeights[piece.Edge] = heights;
                }
            }

            var curve = new Bezier3(At(piece.A), At(piece.B), At(piece.C), At(piece.D));
            long phase = ImportPhases.Start();
            // Over a sunk street's open cutting a deck carries it (#1205, StreetImportCommands.Cuts.cs).
            int created = mode == RoadVerticalMode.FollowTerrain ? BuildOverCuts(em, piece, section, curve) : 0;
            if (created == 0) created = Build(em, curve, section, mode, piece, heights, piece.A, piece.StartAlong, piece.D, piece.EndAlong);
            ImportPhases.Stop("piece: first try, as mapped", phase);
            if (created > 0)
            {
                NoteBuiltOver(created);   // over or under a street too near it, not joined (#1205)
                return created;
            }

            phase = ImportPhases.Start();
            created = BuildAgain(em, piece, section, mode, heights, curve);
            ImportPhases.Stop("piece: tried again after a refusal", phase);
            // Still refused for its grade or a curve (#1245): its free end re-planned, else built as mapped over its limit.
            return created > 0 ? created : BuildOverLimits(em, piece, section, mode, heights, curve);
        }

        /// <summary>What <see cref="BuildPieceSegments"/> tries when the piece as mapped is refused.</summary>
        static int BuildAgain(EntityManager em, OsmStreetPiece piece, CrossSection section, RoadVerticalMode mode, float2 heights, Bezier3 curve)
        {
            int created = 0;
            s_FirstRefusal = RoadNetworkEditor.LastRefusal;
            s_FirstDetail = RoadNetworkEditor.LastRefusalDetail;

            // Refused with no problem in its plan (issue #1114): its ends on one junction, or a road already there.
            if (s_FirstRefusal == RoadPlan.Problem.None) s_FirstRefusal = RoadNetworkEditor.WhyNothingBuilt(em, curve, out s_FirstDetail);

            // A motorway or trunk piece refused for a limit: adjusted, then built (#1238, StreetImportCommands.Limits.cs).
            created = BuildAdjusted(em, piece, section, mode, heights, curve);
            if (created > 0) return created;

            // Too steep between its ends (#1112): a link from a road in the air down to the ground, too short to come
            // down within its grade. Its free end stands off the ground (or in a cutting) as far as it must, on a
            // short structure, and the street beyond comes down from there. Straight pieces would be as steep.
            if (s_FirstRefusal == RoadPlan.Problem.TooSteep)
            {
                created = BuildSteep(em, piece, section, curve);
                if (created > 0) return created;
            }

            // Straight along the OSM line: tight corners a curve of its class may not take. A piece of a single
            // OSM segment too (#1100): its curve bends to its neighbours' directions, which a strict class may refuse.
            // Not for what the line's shape cannot change (#1100: each straight is planned again, for nothing).
            if (piece.Points != null && piece.Points.Length >= 2 && StraightsMayHelp(s_FirstRefusal))
            {
                float along = piece.StartAlong;
                NVector2[] points = StraightPoints(piece);
                for (int i = 1; i < points.Length; i++)
                {
                    NVector2 a = points[i - 1], d = points[i];
                    float next = along + NVector2.Distance(a, d);
                    int made = Build(em, Bezier3.Line(At(a), At(d)), section, mode, piece, heights, a, along, d, next);
                    if (made == 0 && RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None) made = BuildStraightOver(em, piece, section, mode, heights, a, along, d, next);
                    created += made;
                    s_Straights++;
                    if (made == 0 && RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None)
                    {
                        // A straight the editor refused (not one whose ends lie on one junction or on roads already built): a gap.
                        NoteGap(next - along);
                    }

                    along = next;
                }

                if (created > 0) return created;

                // Nothing built: the straights were no partial build, and the fallbacks below start over.
                s_Straights = s_Gaps = 0;
                s_GapLength = 0f;
            }

            Bezier3 line = Bezier3.Line(At(piece.A), At(piece.D));
            if (mode != RoadVerticalMode.FollowTerrain)
            {
                // A street lifted over or sunk under streets of another OSM level (issue #1107) is not laid on the
                // ground, where they would cross it on the level with no junction: it is refused, and the audit says why.
                if (piece.Lifted) return 0;

                // Nor is a bridge (issues #1104, #1110): on the ground it would grade the valley under it away.
                // Straight between its ends as a structure, or refused with the editor's reason.
                if (piece.StaysAStructure)
                {
                    return piece.Points != null && piece.Points.Length > 2
                        ? Build(em, line, section, mode, piece, heights, piece.A, piece.StartAlong, piece.D, piece.EndAlong)
                        : 0;
                }

                // A tunnel the editor will not take as one (a crossing too close to pass): on the ground.
                created = Build(em, curve, section, RoadVerticalMode.FollowTerrain, piece, heights, piece.A, piece.StartAlong, piece.D, piece.EndAlong);
                return created > 0 ? created : Build(em, line, section, RoadVerticalMode.FollowTerrain, piece, heights, piece.A, piece.StartAlong, piece.D, piece.EndAlong);
            }

            // Refused over water: a bridge OSM does not tag (a culvert, a footbridge-sized stream crossing).
            if (!RoadNetworkEditor.IsBuildable(line))
            {
                float2 ground = new float2(Ground(piece.A), Ground(piece.D));
                created = Build(em, curve, section, RoadVerticalMode.ConstantSlopeElevated, piece, ground, piece.A, 0f, piece.D, piece.EdgeLength);
            }

            return created;
        }

        static int Build(EntityManager em, Bezier3 curve, CrossSection section, RoadVerticalMode mode, OsmStreetPiece piece, float2 heights,
            NVector2 a, float alongA, NVector2 d, float alongD)
        {
            RoadShape shape = default;
            if (mode != RoadVerticalMode.FollowTerrain)
            {
                shape = new RoadShape(StyleOf(piece), Elevation(piece, heights, a, alongA, mode), Elevation(piece, heights, d, alongD, mode));
                // The ends' heights, so an end at two decks one over the other takes the one at its height (#925).
                curve.A.y = Ground(a) + shape.StartElevation;
                curve.D.y = Ground(d) + shape.EndElevation;
            }

            return RoadNetworkEditor.BuildRoad(em, curve, section, mode, TerraformContext.ScenarioEditor, out _, out _, null, TunnelLayout.Auto, shape, s_Created);
        }

        /// <summary>What the audit is told about a piece that built nothing: the first attempt's reason and the last one's.</summary>
        static StreetRefusal RefusalOf(OsmStreetPiece piece) => new StreetRefusal
        {
            WayId = piece.WayId,
            AX = piece.A.X,
            AZ = piece.A.Y,
            DX = piece.D.X,
            DZ = piece.D.Y,
            What = OsmStreetSections.IsTramTrack(piece.Profile) ? "tram track" : piece.Profile?.Rail != null ? "railway: " + piece.Profile.Rail.Kind : piece.Profile?.Highway ?? "?",
            Bridge = piece.Bridge,
            Tunnel = piece.Tunnel,
            Length = piece.EndAlong - piece.StartAlong,
            First = s_FirstRefusal,
            FirstDetail = s_FirstDetail,
            // A fallback that built nothing with no problem in its plan found what the first attempt found (issue #1114).
            Last = RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None ? RoadNetworkEditor.LastRefusal : s_FirstRefusal,
            LastDetail = RoadNetworkEditor.LastRefusal != RoadPlan.Problem.None ? RoadNetworkEditor.LastRefusalDetail : s_FirstDetail,
        };

        /// <summary>What the audit is told about a piece built only in part (#1248): the first refused straight's reason, and how much is missing.</summary>
        static StreetRefusal PartialRefusalOf(OsmStreetPiece piece)
        {
            StreetRefusal r = RefusalOf(piece);
            r.Partial = true;
            r.Straights = s_Straights;
            r.Gaps = s_Gaps;
            r.GapLength = s_GapLength;
            r.First = r.Last = s_GapProblem;
            string what = s_Gaps + " of " + s_Straights + " straights refused (" + s_GapLength.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m gap)";
            r.FirstDetail = r.LastDetail = s_GapDetail != null ? "built in part, " + what + ": " + s_GapDetail : "built in part, " + what;
            return r;
        }

        /// <summary>A street OpenStreetMap tags as a movable bridge (#39) is built as one: its span over the channel opens for boats.</summary>
        static BridgeStyle StyleOf(OsmStreetPiece piece) => piece.Profile?.Movable switch
        {
            MovableKind.Bascule => BridgeStyle.Bascule,
            MovableKind.Swing => BridgeStyle.Swing,
            MovableKind.VerticalLift => BridgeStyle.VerticalLift,
            _ => BridgeStyle.Auto,
        };
    }
}
