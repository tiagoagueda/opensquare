using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Presentation.Underground;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    /// <summary>
    /// The junction test grid (issue #1122): on a new flat map, one junction a cell, every road kind, N arms meeting at
    /// one node at every distinct shape in steps of a few degrees. Lists every cell with what was built and what was
    /// refused, and pictures each from above and from low down, for looking at every junction one by one.
    ///
    /// <c>-osjunctiongrid &lt;folder&gt;</c> starts it, with <c>-osnewmap</c> for the map. <c>-osjunctionarms</c> (2),
    /// <c>-osjunctionstep</c> (degrees, 5), <c>-osjunctionkinds</c> (all, or ids split by ;), <c>-osjunctioncolumns</c> (36), <c>-osjunctionshots</c>
    /// (1, or 0 for none) and <c>-osjunctionquit</c> (quit when done, unless <c>-osnetaudit</c> runs after it).
    ///
    /// The kinds (issue #1129) are road or rail preset ids; <c>line:&lt;type&gt;</c> for a utility line type drawn on its
    /// own; <c>&lt;road&gt;+&lt;supplement&gt;</c> for a road carrying a supplement (a water main, tram tracks, trolleybus
    /// wires). Shorthands: <c>all</c> (the built-in roads), <c>rail</c> (every rail preset), <c>gauges</c> (the metro and main line in every gauge and dual pair of every region, and each gauge changer, #1151), <c>tunnels</c> (a tunnel of every built-in road and path and of each kind of railway, #1763), <c>lines</c> (every utility
    /// line type), <c>supplements@&lt;road&gt;</c> (every supplement on that road).
    ///
    /// <c>&lt;a&gt;*&lt;b&gt;</c> is a crossing: two straight lines through the cell's centre, built the way a player
    /// draws them (the second splits the first), at every angle from the step to 90°: a road and a railway make a level
    /// crossing, and so does a footpath and a railway (at grade between gates; a footbridge only over a motorway or trunk road). <c>tunnel:&lt;kind&gt;</c> brings the arms down from the ground at
    /// their ends to a node below it, in the tunnel slope mode, through a tunnel mouth on each arm: with
    /// <c>-osjunctionarms 3</c> or more, a junction under the ground; on one side of a crossing
    /// (<c>avenue*tunnel:footpath</c>), an underpass. <c>viaduct:&lt;kind&gt;</c> is the same upwards, in the elevated
    /// slope mode: the arms climb to a node 12 m above the centre, onto a viaduct where they are 6 m up; with 3 arms or
    /// more a junction in the air, on one side of a crossing (<c>avenue*viaduct:motorway</c>) an overpass. Tunnel and
    /// viaduct arms are as long as the grade limit needs to get that deep or high.
    ///
    /// <c>&lt;kind&gt;@&lt;gap&gt;[/&lt;bridge&gt;]</c> is a bridge: one line straight across a gap dug through the cell, the gap
    /// at every angle to it from the step to 90°. <c>river:W</c> is a channel W metres wide and 4 deep, full of water,
    /// crossed as a player does: ramps up to 8 m on each bank and a span between. <c>valley:W:D</c> is a valley W wide
    /// at the top and D deep, <c>valley:W:D:R</c> one with a river R wide along its floor, crossed by a line kept at the
    /// ground's height, which becomes a bridge where it is high. <c>/&lt;bridge&gt;</c> asks for a bridge type (auto,
    /// viaduct, girder, arch, cable, suspension, bascule, swing, lift) on the span.
    ///
    /// <c>ridge:&lt;kind&gt;</c> (#1763) raises a hill across the cell and takes the line level through it, so that its tunnel's
    /// entrances go straight into a steep hillside or down a cutting: <c>/straight</c>, <c>/cutting</c> or <c>/auto</c> for both,
    /// one of each when not given. Also <c>ridge:monorail:&lt;type&gt;</c>, <c>ridge:funicular:&lt;type&gt;</c> and
    /// <c>ridge:canal:&lt;class&gt;</c>; <c>ridges</c> stands for one of each of them all (<see cref="RidgeKind"/>).
    ///
    /// <c>oil:&lt;type&gt;</c> (or <c>oil</c> for every type) lays oil pipelines as the arms. <c>-osjunctiontilt 0,3,6</c>
    /// repeats every kind's shapes on ground tilted to each grade, falling towards +x. Utility line, oil and supplement
    /// cells are checked for one network part through the node, and sewers and drains for a fall to an outfall (#1129).
    /// </summary>
    public sealed partial class JunctionGrid : MonoBehaviour
    {
        const string LogPrefix = "OpenSquare: junction grid: ";

        /// <summary>Metres between the centres of two cells.</summary>
        const float CellSpacing = 300f;

        /// <summary>How long each arm is, metres: well past any junction's trims, a motorway's included.</summary>
        const float ArmLength = 120f;

        /// <summary>The camera's distance and pitch for the picture from above and for the one from low down.</summary>
        const float TopDistance = 170f, TopPitch = 89f, LowDistance = 120f, LowPitch = 32f;

        /// <summary>The close picture of the node itself, from above at a slant, for the kerbs, pavements and markings.</summary>
        const float NearDistance = 45f, NearPitch = 60f;

        /// <summary>The picture of a tunnel mouth or a viaduct's end: from outside, slanting down along the arm towards the centre.</summary>
        const float MouthDistance = 60f, MouthPitch = 30f;

        /// <summary>The picture of a bridge from down its valley or river, nearly level.</summary>
        const float SidePitch = 8f;

        /// <summary>The hour of the day of the pictures, in photo mode's light.</summary>
        const float ShotHour = 13f;

        /// <summary>Whether the grid is still being built or pictured: the network audit waits for it.</summary>
        public static bool Busy { get; private set; }

        string m_Folder;

        sealed class Cell
        {
            public int Index, Row, Column;
            public string Kind;
            public int[] Gaps;     // degrees between arm k and arm k + 1, summing to 360
            public float3 Centre;

            /// <summary>How many arms the node at the centre should have: an underpass or overpass has only the two of the line off the ground; a bridge, none to check (-1).</summary>
            public int Expected;

            /// <summary>Where each tunnel arm goes under the ground or viaduct arm leaves it, and its heading from the centre (degrees), for its picture.</summary>
            public readonly List<(float3 at, float heading, string name)> Mouths = new List<(float3, float, string)>();
            public readonly List<Arm> Commands = new List<Arm>();

            /// <summary>The gap a bridge cell crosses, or null; and how far its line reaches from the centre each way.</summary>
            public GapSpec Gap;
            public float Reach;

            /// <summary>The hill a ridge cell's line goes through, or null (#1763); and the tunnel as it was built, read back.</summary>
            public RidgeShape Ridge;
            public Dug Tunnel;

            /// <summary>Whether anything of it lies under the ground: it gets a picture in the x-ray view too.</summary>
            public bool Buried;

            /// <summary>The grade its ground is tilted to, percent, falling towards +x (<c>-osjunctiontilt</c>); and how far either side of the centre the tilted ground reaches.</summary>
            public int Grade;
            public float TiltHalf;

            /// <summary>Whether its name carries its grade: when <c>-osjunctiontilt</c> was given.</summary>
            public bool NamedGrade;
            public int Arms => Gaps.Length;
            public string Name => string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1}-{2}{3}", Index, ShortKind(Kind), string.Join("_", Gaps), NamedGrade ? "-g" + Grade : "");
        }

        /// <summary>One arm as queued: a road or rail piece, or a utility line.</summary>
        sealed class Arm
        {
            public BuildRoadCommand Road;
            public BuildUtilityLineCommand Line;
            public BuildOilPipelineCommand Oil;

            /// <summary>A monorail, cable car or funicular: whether it was built and why not.</summary>
            public Func<bool> Built;
            public Func<string> Why;
            public int Made => Road != null ? Road.SegmentsCreated : Line != null ? (Line.Built != Entity.Null ? 1 : 0)
                : Oil != null ? (Oil.Built != null ? 1 : 0) : Built() ? 1 : 0;
            public string Reason => Oil != null ? Oil.Reason : Line == null && Road == null ? Why()
                : Road == null ? Line.Reason
                : Road.Reason == null || Road.Problem == OpenSquare.Simulation.Roads.RoadPlan.Problem.None ? Road.Reason
                : Road.Reason + " (" + Road.Problem + (Road.ProblemDetail != null ? ": " + Road.ProblemDetail : "") + ")";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string folder = DevCommandLine.Value("-osjunctiongrid");
            if (folder == null || FindAnyObjectByType<JunctionGrid>() != null) return;
            Busy = true;
            var go = new GameObject("JunctionGrid");
            DontDestroyOnLoad(go);
            go.AddComponent<JunctionGrid>().m_Folder = Path.GetFullPath(folder);
            Debug.Log(LogPrefix + "will write to " + Path.GetFullPath(folder));
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            Directory.CreateDirectory(m_Folder);
            while (GameFlow.InMenu || !MapSession.HasMap || World.DefaultGameObjectInjectionWorld == null ||
                   FindAnyObjectByType<RtsCameraController>() == null)
            {
                yield return null;
            }

            for (int f = 0; f < 30; f++) yield return null;
            List<Cell> cells = Plan();
            if (cells == null)
            {
                Done(2);
                yield break;
            }

            yield return Build(cells);
            WriteCells(cells);
            if (Number("-osjunctionshots", 1) > 0) yield return Pictures(cells);
            Debug.Log(LogPrefix + $"done: {cells.Count} cells in {m_Folder}");
            Done(0);
        }

        void Done(int code)
        {
            Busy = false;
            if (DevCommandLine.Has("-osnetaudit") || !DevCommandLine.Has("-osjunctionquit")) return;
            Debug.Log(LogPrefix + "quitting (-osjunctionquit)");
            GameFlow.Quit(code);
        }

        static int Number(string flag, int otherwise) =>
            int.TryParse(DevCommandLine.Value(flag), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : otherwise;

        // ---------- The plan ----------

        List<Cell> Plan()
        {
            int arms = math.clamp(Number("-osjunctionarms", 2), 2, 8);
            int step = math.clamp(Number("-osjunctionstep", 5), 1, 180);
            if (360 % step != 0)
            {
                Debug.LogError(LogPrefix + $"a step of {step}° does not divide 360°");
                return null;
            }

            if (arms > 3 && step < 15)
            {
                // Every shape of 4 or more arms at small steps runs to thousands, or billions (#1122): those get chosen shapes.
                Debug.LogError(LogPrefix + $"{arms} arms at {step}° steps are too many shapes; use 15° or more for now");
                return null;
            }

            // Tilted ground (#1129): each kind's shapes again at every grade asked for, falling towards +x.
            List<int> tilts = JunctionGridChecks.ParseGrades(DevCommandLine.Value("-osjunctiontilt"), out string tiltWhy);
            if (tilts == null)
            {
                Debug.LogError(LogPrefix + tiltWhy);
                return null;
            }

            List<string> kinds = Kinds();
            List<int[]> shapes = Shapes(arms, step), crossings = Crossings(step);
            List<int[]> skews = Crossings(step).Select(c => new[] { c[0] }).ToList();
            var grades = new List<int[]>();
            for (int g = step; g <= MaxFunicularGrade; g += step) grades.Add(new[] { g });
            // A funicular round a bend (#1144): every turn from the step to the most it may bend.
            var turns = new List<int[]>();
            for (int t = step; t <= MaxFunicularTurn; t += step) turns.Add(new[] { t });
            List<int[]> switchAngles = SwitchAngles(step);
            var straight = new List<int[]> { new[] { 180, 180 } };   // a line through a ridge runs straight, whatever the arms and the step
            List<int[]> ShapesOf(string kind) => RidgeKind.Is(kind) ? straight : Mover(kind) == "funicular" ? (kind.EndsWith("@bend", StringComparison.Ordinal) ? turns : grades) : Mover(kind) != null ? shapes
                : IsSwitch(kind) ? switchAngles : kind.Contains('@') ? skews : kind.Contains('*') ? crossings : shapes;

            // Bridges dig their own gaps and movers raise their own hills: those are built on level ground only, as are kinds too long to tilt.
            var tiltHalf = new Dictionary<string, float>();
            foreach (string kind in kinds) tiltHalf[kind] = TiltHalf(kind);
            List<int> GradesOf(string kind)
            {
                if (tilts.All(g => g == 0) || tiltHalf[kind] > 0f) return tilts;
                return new List<int> { 0 };
            }

            foreach (string kind in kinds.Where(k => tilts.Any(g => g > 0) && tiltHalf[k] <= 0f))
            {
                Debug.LogWarning(LogPrefix + $"{kind} is built on level ground only: bridges, ridges and movers shape their own ground, and arms longer than {SlopeRun.MaxHalfWidth:0} m are not tilted");
            }

            // Tunnel arms run as far as the grade limit needs to get under the ground: the cells stand that much further apart.
            float spacing = CellSpacing, alongRidges = 0f;
            var ridges = new Dictionary<string, RidgeShape>();
            foreach (string kind in kinds)
            {
                if (RidgeKind.Is(kind))
                {
                    // All ridge cells' lines run along x: from row to row they need no more than the hills are wide (#1763).
                    RidgeShape ridge = ridges[kind] = RidgeFor(kind, out _);
                    if (ridge == null) continue;
                    alongRidges = math.max(alongRidges, ridge.AlongSpacing);
                    spacing = math.max(spacing, ridge.AcrossSpacing);
                    continue;
                }

                if (Mover(kind) != null)
                {
                    spacing = math.max(spacing, 2f * MoverReach + 100f);
                    continue;
                }

                if (IsSwitch(kind))
                {
                    spacing = math.max(spacing, 2f * SwitchReach(kind) + 60f);
                    continue;
                }

                if (kind.Contains('@'))
                {
                    if (!GapSpec.TryParse(kind, out string line, out GapSpec gap, out string why))
                    {
                        Debug.LogError(LogPrefix + why);
                        return null;
                    }

                    CrossSection across = Section(line, out _);
                    if (across != null) spacing = math.max(spacing, 2f * (GapReach(across, gap, step) + gap.Width * 0.5f) + 60f);
                    continue;
                }

                foreach (string side in kind.Split('*'))
                {
                    Level level = LevelOf(side, out string inner);
                    if (level == Level.Ground) continue;
                    CrossSection section = Section(inner, out _);
                    if (section != null) spacing = math.max(spacing, 2f * Reach(section, level, out _, out _) + 60f);
                }
            }

            // Tilted cells stand far enough apart for their cuttings and embankments, and along x (from column to
            // column) for the round caps their slopes have past each end: a cell's uphill cap otherwise flattens the
            // downhill arms of the cell before it to its own height.
            int steepest = tilts.Max();
            float pitch = spacing;
            foreach (string kind in kinds)
            {
                float half = tiltHalf[kind];
                if (half <= 0f || steepest == 0) continue;
                float bank = math.min(Terraformer.MaxEmbankmentWidth, steepest / 100f * half / Terraformer.EmbankmentSlope);
                spacing = math.max(spacing, JunctionGridChecks.TiltSpacing(half, bank, false));
                pitch = math.max(pitch, JunctionGridChecks.TiltSpacing(half, bank, true));
            }

            pitch = math.max(math.max(pitch, spacing), alongRidges);
            MapDefinition map = MapSession.Current.Definition;
            // Each kind's shapes wrap onto rows of so many cells (-osjunctioncolumns): 432 shapes of 3 arms in one row would run 130 km.
            int most = kinds.Max(k => ShapesOf(k).Count);
            // Asked for more columns than any kind has shapes, kinds with few shapes share rows: 44 kinds of tunnel, a shape each
            // and 2.6 km apart, would otherwise stand in a line 114 km long.
            int asked = Number("-osjunctioncolumns", 0);
            bool shared = asked > most;
            int columns = shared ? math.min(asked, kinds.Sum(k => GradesOf(k).Count * ShapesOf(k).Count)) : math.clamp(asked > 0 ? asked : 36, 1, most);
            int rows = JunctionGridChecks.Rows(kinds.SelectMany(k => GradesOf(k).Select(_ => ShapesOf(k).Count)), columns, shared);
            float width = columns * pitch, length = rows * spacing;
            Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture,
                "{0} arms, {1}° steps, grades {2} %: {3} cells of {4} kinds, {5:0} m apart ({10:0} m along x), {6} × {7}: the map needs to be {8:0} × {9:0} m",
                arms, step, string.Join(",", tilts), kinds.Sum(k => GradesOf(k).Count * ShapesOf(k).Count), kinds.Count, spacing, columns, rows,
                width + pitch, length + spacing, pitch));
            if (width > map.Width - pitch || length > map.Length - spacing)
            {
                Debug.LogError(LogPrefix + string.Format(CultureInfo.InvariantCulture,
                    "the grid needs {0:0} × {1:0} m and the map is {2:0} × {3:0} m: make it bigger (-osnewmap) or ask fewer kinds (-osjunctioncolumns)",
                    width + pitch, length + spacing, map.Width, map.Length));
                return null;
            }

            float2 origin = (map.Min + map.Max) * 0.5f - new float2(width, length) * 0.5f + new float2(pitch, spacing) * 0.5f;
            var cells = new List<Cell>();
            int row = 0, column = 0;
            bool named = DevCommandLine.Has("-osjunctiontilt");
            foreach (string kind in kinds)
            {
                List<int[]> its = ShapesOf(kind);
                foreach (int grade in GradesOf(kind))
                {
                    JunctionGridChecks.Place(its.Count, columns, shared, ref row, ref column, out int firstRow, out int firstColumn);
                    for (int i = 0; i < its.Count; i++)
                    {
                        int r = firstRow + i / columns, c = firstColumn + i % columns;
                        float2 xz = origin + new float2(c * pitch, r * spacing);
                        ridges.TryGetValue(kind, out RidgeShape hill);
                        bool underpass = kind.Contains('*') && kind.Split('*').Any(side => LevelOf(side, out _) != Level.Ground);
                        cells.Add(new Cell
                        {
                            Index = cells.Count, Row = r, Column = c, Kind = kind, Gaps = its[i],
                            Centre = new float3(xz.x, MapSession.GroundHeight(xz.x, xz.y), xz.y),
                            Expected = RidgeKind.Is(kind) || kind.Contains('@') || Mover(kind) != null ? -1 : underpass ? 2 : its[i].Length,
                            Ridge = hill,
                            Reach = hill != null ? hill.Along : Mover(kind) != null ? MoverReach : IsSwitch(kind) ? SwitchReach(kind) : 0f,
                            Grade = grade, TiltHalf = grade > 0 ? tiltHalf[kind] : 0f, NamedGrade = named,
                        });
                    }
                }
            }

            KeepDry(cells, spacing, pitch);
            return cells;
        }

        /// <summary>
        /// An invented map has its river wherever it runs, whatever its water is asked to be: a cell of roads or tracks with water
        /// under an arm is moved to the nearest dry place on its own ground, or the log says that it has none (#1763).
        /// </summary>
        static void KeepDry(List<Cell> cells, float across, float along)
        {
            const float Side = 24f;
            TerrainMap map = MapSession.Current;
            foreach (Cell cell in cells)
            {
                if (cell.Grade > 0 || cell.Ridge != null || cell.Kind.Contains('@') || Mover(cell.Kind) != null || IsSwitch(cell.Kind) || cell.Kind.StartsWith("line:", StringComparison.Ordinal) || IsOil(cell.Kind)) continue;
                float reach = ArmLength;
                foreach (string side in cell.Kind.Split('*'))
                {
                    Level level = LevelOf(side, out string inner);
                    CrossSection section = level == Level.Ground ? null : Section(inner, out _);
                    if (section != null) reach = math.max(reach, Reach(section, level, out _, out _));
                }

                var ways = new List<(float x, float z)>();
                float heading = 0f;
                for (int k = 0; k < cell.Arms; k++)
                {
                    ways.Add((math.cos(math.radians(heading)), math.sin(math.radians(heading))));
                    heading += cell.Gaps[k];
                }

                float step = map.Definition.CellSize;
                if (!JunctionGridChecks.DryPlace(cell.Centre.x, cell.Centre.z, (along - 60f) * 0.5f - reach, (across - 60f) * 0.5f - reach, ways, reach, Side, step,
                    (x, z) => map.IsWater(new float2(x, z)), out float dryX, out float dryZ))
                {
                    Debug.LogWarning(LogPrefix + $"{cell.Name}: water lies under its arms and there is no dry place for it near {cell.Centre.x:0}, {cell.Centre.z:0}");
                    continue;
                }

                if (dryX == cell.Centre.x && dryZ == cell.Centre.z) continue;
                Debug.Log(LogPrefix + $"{cell.Name}: water lies under its arms: moved from {cell.Centre.x:0}, {cell.Centre.z:0} to {dryX:0}, {dryZ:0}");
                cell.Centre = new float3(dryX, MapSession.GroundHeight(dryX, dryZ), dryZ);
            }
        }

        static List<string> Kinds()
        {
            string asked = DevCommandLine.Value("-osjunctionkinds");
            if (string.IsNullOrWhiteSpace(asked) || asked.Trim() == "all")
            {
                return RoadPresets.Ids.Where(id => id.StartsWith("core.", StringComparison.Ordinal)).ToList();
            }

            var kinds = new List<string>();
            foreach (string part in asked.Split(';').Select(s => s.Trim()).Where(s => s.Length > 0))
            {
                if (RidgeKind.Is(part)) kinds.Add(RidgeKind.Full(part, Full));
                else if (part == "ridges") kinds.AddRange(RidgeKinds());
                else if (Mover(part) != null) kinds.Add(part);
                else if (part.StartsWith(SwitchMark, StringComparison.Ordinal)) kinds.AddRange(ExpandSwitch(part).Select(FullSwitch));
                else if (part == "oil") kinds.AddRange(OilPipelines.Types.Select(t => OilMark + t.Id));
                else if (IsOil(part)) kinds.Add(FullOil(part));
                else if (part == "all") kinds.AddRange(RoadPresets.Ids.Where(id => id.StartsWith("core.", StringComparison.Ordinal)));
                else if (part == "rail") kinds.AddRange(RailPresets.Ids);
                else if (part == "tunnels") kinds.AddRange(TunnelKinds());
                else if (part == "gauges") kinds.AddRange(GaugeKinds());
                else if (part == "tramcorners") kinds.AddRange(JunctionGridChecks.TramCornerKinds);
                else if (part == "lines") kinds.AddRange(UtilityCatalog.Lines.Select(l => "line:" + l.Id));
                else if (part.StartsWith("supplements@", StringComparison.Ordinal))
                {
                    string road = Full(part.Substring("supplements@".Length));
                    foreach (RoadSupplement supplement in (RoadSupplement[])Enum.GetValues(typeof(RoadSupplement))) kinds.Add(road + "+" + supplement);
                }
                else if (part.StartsWith("thirdrail@", StringComparison.Ordinal))
                {
                    // The third-rail kind with its conductor rail on each side and each contact (#1177).
                    kinds.AddRange(JunctionGridChecks.ThirdRailKinds(Side(part.Substring("thirdrail@".Length))));
                }
                else if (part.StartsWith("tramsurfaces@", StringComparison.Ordinal))
                {
                    // The road with its tram corridor in each surface the road tool offers (#1134).
                    string road = Full(part.Substring("tramsurfaces@".Length));
                    foreach (Surface surface in LaneStripChoices.TramSurfaces) kinds.Add(road + "+TramTracks:" + surface);
                }
                else if (part.Contains('@')) kinds.Add(Side(part.Substring(0, part.IndexOf('@'))) + part.Substring(part.IndexOf('@')));
                else if (part.Contains('*')) kinds.Add(string.Join("*", part.Split('*').Select(side => Side(side.Trim()))));
                else kinds.Add(part.StartsWith("line:", StringComparison.Ordinal) ? part : Side(part));
            }

            return kinds;
        }

        /// <summary>
        /// What <c>tunnels</c> stands for (#1763): a tunnel of every built-in road and path, and of a line of two tracks of
        /// every kind of railway, metro, maglev and vacuum tube.
        /// </summary>
        static List<string> TunnelKinds()
        {
            RailRules rules = RailRules.Current;
            List<string> ids = RoadPresets.Ids.Where(id => id.StartsWith("core.", StringComparison.Ordinal)).ToList();
            foreach (RailKind kind in (RailKind[])Enum.GetValues(typeof(RailKind)))
            {
                string id = null;
                foreach (Electrification e in new[] { Electrification.Overhead, Electrification.ThirdRail, Electrification.None })
                {
                    if (id == null && RailPresets.Allowed(kind, e, rules)) id = RailPresets.DefaultId(kind, 2, e, rules);
                }

                if (id != null && RailPresets.Get(id) != null) ids.Add(id);
            }

            return ids.Select(id => Mark(Level.Tunnel) + id).ToList();
        }

        /// <summary>
        /// What <c>gauges</c> stands for (#1151): the metro and the main line in every gauge and dual-gauge pair any region
        /// of the rules offers, and every gauge changer between two gauges, so a junction of each can be looked at.
        /// </summary>
        static List<string> GaugeKinds()
        {
            RailRules rules = RailRules.Current;
            var ids = new List<string>();
            foreach (RailKind kind in new[] { RailKind.Metro, RailKind.Heavy })
            {
                RailCrossSection start = RailPresets.Get(RailPresets.DefaultId(kind, 2, RailPresets.Allowed(kind, Electrification.Overhead, rules) ? Electrification.Overhead : Electrification.None, rules));
                if (start == null) continue;
                foreach ((int gauge, int second) in RailPicker.GaugesAnywhere(rules))
                {
                    string id = RailPicker.With(start, rules, gauge: (gauge, second));
                    if (id != null && RailPresets.Get(id) != null && !ids.Contains(id)) ids.Add(id);
                }
            }

            foreach ((int first, int second) in rules.AllDualGauges())
            {
                string id = GaugeChangers.Id(first, second);
                if (RoadPresets.Get(id) != null && !ids.Contains(id)) ids.Add(id);
            }

            return ids;
        }

        /// <summary>Where a kind's arms run: on the ground, down into a tunnel, or up onto a viaduct.</summary>
        enum Level { Ground, Tunnel, Viaduct }

        /// <summary>A road or rail kind written short, with its <c>tunnel:</c> or <c>viaduct:</c> mark kept.</summary>
        static string Side(string kind)
        {
            Level level = LevelOf(kind, out string inner);
            return level == Level.Ground ? Full(inner) : Mark(level) + Full(inner);
        }

        static string Mark(Level level) => level == Level.Tunnel ? "tunnel:" : level == Level.Viaduct ? "viaduct:" : "";

        /// <summary>Where a kind is marked to run, and the kind without the mark.</summary>
        static Level LevelOf(string kind, out string inner)
        {
            foreach (Level level in new[] { Level.Tunnel, Level.Viaduct })
            {
                if (!kind.StartsWith(Mark(level), StringComparison.Ordinal)) continue;
                inner = kind.Substring(Mark(level).Length);
                return level;
            }

            inner = kind;
            return Level.Ground;
        }

        /// <summary>
        /// Two straight lines crossing at every angle from <paramref name="step"/> to 90°, as the four gaps between
        /// their halves: θ, 180 − θ, θ, 180 − θ.
        /// </summary>
        public static List<int[]> Crossings(int step)
        {
            var list = new List<int[]>();
            for (int a = step; a <= 90; a += step) list.Add(new[] { a, 180 - a, a, 180 - a });
            return list;
        }

        /// <summary>
        /// How long an arm of <paramref name="section"/> must be to go from the ground at its end to
        /// <paramref name="depth"/> below it (a tunnel) or above it (a viaduct) at the centre, a few metres past where it
        /// goes into the tunnel or onto the viaduct (<paramref name="from"/>), at most at 80 % of its grade limit. A
        /// viaduct's centre is 12 m up: a road or a wired railway passes under it.
        /// </summary>
        static float Reach(CrossSection section, Level level, out float depth, out float from)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            float grade;
            if (level == Level.Tunnel)
            {
                from = UndergroundTunnels.TunnelFrom(section);
                depth = from + 4f;
                grade = UndergroundTunnels.GradesOf(section).Normal;   // as the road tool holds it (#1763)
            }
            else
            {
                from = RoadEngineering.ViaductFrom;
                depth = 12f;
                grade = rail != null ? RailRules.Current.MaxGradeOf(rail) : RoadEngineering.MaxGrade(section.Class);
            }

            grade = math.max(0.005f, grade * 0.8f);
            return math.clamp(depth / grade, ArmLength, 2400f);
        }

        static string Full(string id)
        {
            string[] parts = id.Split('+');
            parts[0] = parts[0].Contains('.') ? parts[0] : "core." + parts[0];
            return string.Join("+", parts);
        }

        /// <summary>
        /// Every distinct way of putting <paramref name="arms"/> arms round a node, the gaps between them multiples of
        /// <paramref name="step"/> degrees: a shape turned round or seen in a mirror is the same shape, given once.
        /// </summary>
        public static List<int[]> Shapes(int arms, int step)
        {
            int units = 360 / step;
            var seen = new HashSet<string>();
            var shapes = new List<int[]>();
            var gaps = new int[arms];

            void Place(int k, int left)
            {
                if (k == arms - 1)
                {
                    if (left < 1) return;
                    gaps[k] = left;
                    int[] canonical = Canonical(gaps);
                    string key = string.Join(",", canonical);
                    if (seen.Add(key)) shapes.Add(canonical.Select(g => g * step).ToArray());
                    return;
                }

                for (int g = 1; g <= left - (arms - 1 - k); g++)
                {
                    gaps[k] = g;
                    Place(k + 1, left - g);
                }
            }

            Place(0, units);
            shapes.Sort((a, b) => Compare(a, b));
            return shapes;
        }

        static int Compare(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++)
            {
                int c = a[i].CompareTo(b[i]);
                if (c != 0) return c;
            }

            return 0;
        }

        /// <summary>The least of a ring of gaps over every turn and both directions.</summary>
        static int[] Canonical(int[] gaps)
        {
            int n = gaps.Length;
            int[] best = null;
            for (int dir = 0; dir < 2; dir++)
            {
                for (int r = 0; r < n; r++)
                {
                    var form = new int[n];
                    for (int i = 0; i < n; i++) form[i] = dir == 0 ? gaps[(r + i) % n] : gaps[(r - i + n) % n];
                    if (best == null || Compare(form, best) < 0) best = form;
                }
            }

            return best;
        }

        static string ShortKind(string id) => RidgeKind.Is(id) ? RidgeKind.Short(id) : IsSwitch(id) ? SwitchShortKind(id) : string.Join("_x_", id.Split('*').Select(side =>
            Mark(LevelOf(side, out string inner)).Replace(':', '_') + (inner.StartsWith("core.", StringComparison.Ordinal) ? inner.Substring(5) : inner).Replace(':', '_').Replace('+', '_').Replace('@', '_').Replace('/', '_')));

        /// <summary>A road or rail kind with its supplements on, or null when the kind or a supplement is not known.</summary>
        static CrossSection Section(string kind, out bool buried)
        {
            buried = false;
            string[] parts = kind.Split('+');
            CrossSection section = RoadPresets.Get(parts[0]);
            for (int i = 1; section != null && i < parts.Length; i++)
            {
                // gauge:900 lays the kind's tram track to that gauge (#1257).
                if (JunctionGridChecks.TryParseGauge(parts[i], out int gaugeMm, out string badGauge))
                {
                    if (badGauge != null) return null;
                    section = section.WithTrackGauge(gaugeMm);
                    continue;
                }

                // thirdrail:inner:side lays the conductor rail as the track picker would (#1177).
                if (JunctionGridChecks.TryParseThirdRail(parts[i], out ThirdRailPlacement side, out ThirdRailContact? contact, out string badThirdRail))
                {
                    if (badThirdRail != null || !ThirdRailChoices.Offers(section)) return null;
                    if (contact.HasValue) section = section.WithThirdRailContact(contact);
                    CrossSection sided = section.WithThirdRailSide(side);
                    if (sided.ThirdRailSideChoice == 0) Debug.LogWarning(LogPrefix + $"{kind}: the third rail cannot lie {ThirdRailLayout.SideWord(side)} here ({ThirdRailChoices.Refusal(section, side, ThirdRailChoices.Contact(section))}); it follows the kind's rule");
                    section = sided;
                    continue;
                }

                // TramTracks:Grass gives the kind's tram corridor a surface (#1134).
                if (!RoadSupplements.TryParseSpec(parts[i], out RoadSupplement supplement, out Surface? tramSurface)) return null;
                section = RoadSupplements.ApplySpec(section, supplement, tramSurface);
                buried |= supplement <= RoadSupplement.DistrictHeating || supplement == RoadSupplement.Telephone || supplement == RoadSupplement.CableTv;
            }

            return section;
        }

        // ---------- Building ----------

        IEnumerator Build(List<Cell> cells)
        {
            GameSpeed.Paused = false;
            var context = TerraformContext.ScenarioEditor;

            // The ridges first of all (#1763): what is built near one is then built on the ground as it stays.
            yield return RaiseRidges(cells);

            // Tilted ground first (#1129), all of it, so every arm is drawn on the ground as it will stay.
            int tilted = 0;
            foreach (Cell cell in cells)
            {
                if (cell.Grade <= 0) continue;
                QueueTilt(cell, context);
                if (++tilted % 8 == 0)
                {
                    while (CommandQueue.PendingCount > 0) yield return null;
                }
            }

            if (tilted > 0)
            {
                while (CommandQueue.PendingCount > 0) yield return null;
                for (int f = 0; f < 10; f++) yield return null;
                foreach (Cell cell in cells) cell.Centre.y = MapSession.GroundHeight(cell.Centre.x, cell.Centre.z);
                Debug.Log(LogPrefix + $"tilted the ground of {tilted} cells");
            }

            foreach (Cell cell in cells)
            {
                if (RidgeKind.Is(cell.Kind))
                {
                    yield return BuildThroughRidge(cell, context);
                }
                else if (Mover(cell.Kind) != null)
                {
                    if (!QueueMover(cell)) continue;

                    // A funicular's hill is raised before the line is laid on it.
                    while (CommandQueue.PendingCount > 0) yield return null;
                }
                else if (IsSwitch(cell.Kind))
                {
                    if (!QueueSwitch(cell, context)) continue;
                }
                else if (cell.Kind.Contains('@'))
                {
                    if (!QueueBridge(cell, context)) continue;

                    // The ground is dug and the water let in before the next cell's: each its own few frames.
                    while (CommandQueue.PendingCount > 0) yield return null;
                }
                else if (cell.Kind.Contains('*'))
                {
                    if (!QueueCrossing(cell, context)) continue;
                }
                else if (IsOil(cell.Kind))
                {
                    if (!QueueOil(cell)) continue;
                }
                else
                {
                    LineType line = cell.Kind.StartsWith("line:", StringComparison.Ordinal) ? UtilityCatalog.Line(cell.Kind.Substring(5)) : null;
                    Level level = LevelOf(cell.Kind, out string inner);
                    CrossSection section = null;
                    if (line != null) cell.Buried = !line.Overhead;
                    else section = Section(inner, out cell.Buried);
                    if (section == null && line == null)
                    {
                        Debug.LogWarning(LogPrefix + "no road, rail or line kind " + cell.Kind);
                        continue;
                    }

                    float heading = 0f;
                    for (int k = 0; k < cell.Arms; k++)
                    {
                        if (line != null)
                        {
                            float a = math.radians(heading);
                            float3 end = cell.Centre + new float3(math.cos(a), 0f, math.sin(a)) * ArmLength;
                            end.y = MapSession.GroundHeight(end.x, end.z);
                            var arm = new Arm { Line = k % 2 == 0 ? new BuildUtilityLineCommand(line.Id, cell.Centre, end, true) : new BuildUtilityLineCommand(line.Id, end, cell.Centre, true) };
                            cell.Commands.Add(arm);
                            CommandQueue.EnqueueFromRules(arm.Line);
                        }
                        else QueueArm(cell, section, heading, level, k % 2 == 1, context);

                        heading += cell.Gaps[k];
                    }
                }

                // A few cells a frame, so the queue and the views keep up.
                if (cell.Index % 8 == 7)
                {
                    while (CommandQueue.PendingCount > 0) yield return null;
                }

                if (cell.Index % 200 == 199) Debug.Log(LogPrefix + $"built {cell.Index + 1} of {cells.Count} cells");
            }

            while (CommandQueue.PendingCount > 0) yield return null;

            // The lanes, junction shapes and meshes catch up.
            float since = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - since < 10f) yield return null;
            GameSpeed.Paused = true;
            ReadTunnels(World.DefaultGameObjectInjectionWorld.EntityManager, cells);
            ClearTrees(cells);
        }

        /// <summary>
        /// One arm from the centre out along <paramref name="heading"/>: on the ground, or from the ground at its end
        /// down to a node under the centre in the tunnel slope mode, or up to one above it in the elevated slope mode.
        /// <paramref name="inward"/> draws it towards the node: a one-way street's arms then lead in and out, not all away.
        /// </summary>
        static void QueueArm(Cell cell, CrossSection section, float heading, Level level, bool inward, TerraformContext context)
        {
            float reach = ArmLength, depth = 0f, from = 0f;
            if (level != Level.Ground) reach = Reach(section, level, out depth, out from);
            cell.Buried |= level == Level.Tunnel;

            float a = math.radians(heading);
            float3 dir = new float3(math.cos(a), 0f, math.sin(a));
            float3 centre = cell.Centre + new float3(0f, level == Level.Tunnel ? -depth : depth, 0f);
            float3 end = cell.Centre + dir * reach;
            end.y = MapSession.GroundHeight(end.x, end.z);
            if (level != Level.Ground)
            {
                // The depth or height falls evenly from the centre to the end: the road goes into the tunnel or onto the viaduct where it is `from` deep or high.
                float3 mouth = cell.Centre + dir * (reach * (1f - from / depth));
                mouth.y = MapSession.GroundHeight(mouth.x, mouth.z);
                cell.Mouths.Add((mouth, heading, level == Level.Tunnel ? "mouth" : "end"));
            }

            Bezier3 curve = inward ? Bezier3.Line(end, centre) : Bezier3.Line(centre, end);
            RoadVerticalMode mode = level == Level.Tunnel ? RoadVerticalMode.ConstantSlopeTunnel
                : level == Level.Viaduct ? RoadVerticalMode.ConstantSlopeElevated : RoadVerticalMode.FollowTerrain;
            // The ends' heights are the shape's elevations above the ground (the curve's own heights only pick
            // between stacked decks), as the road tool's Page Up and Page Down set them.
            float centreElevation = level == Level.Tunnel ? -depth : depth;
            RoadShape shape = inward ? new RoadShape(BridgeStyle.Auto, 0f, centreElevation) : new RoadShape(BridgeStyle.Auto, centreElevation, 0f);
            Queue(cell, new BuildRoadCommand(curve, context, section, mode, null, TunnelLayout.Auto, shape));
        }

        /// <summary>
        /// A crossing cell: two straight lines through the centre, the second at the cell's angle to the first. A line on
        /// the ground is one piece end to end, so the other splits it where they cross, as when a player draws it; a
        /// tunnel line is two arms down to a node under the centre, built first, so the line on the ground passes over it;
        /// a viaduct line two arms up to a node above the centre, built last, over the line on the ground.
        /// </summary>
        static bool QueueCrossing(Cell cell, TerraformContext context)
        {
            string[] sides = cell.Kind.Split('*');
            var sections = new CrossSection[sides.Length];
            var levels = new Level[sides.Length];
            for (int i = 0; i < sides.Length; i++)
            {
                levels[i] = LevelOf(sides[i], out string inner);
                sections[i] = Section(inner, out bool buried);
                cell.Buried |= buried;
                if (sections[i] == null)
                {
                    Debug.LogWarning(LogPrefix + "no road or rail kind " + sides[i]);
                    return false;
                }
            }

            foreach (Level order in new[] { Level.Tunnel, Level.Ground, Level.Viaduct })
            {
                for (int i = 0; i < sides.Length; i++)
                {
                    if (levels[i] != order) continue;
                    float heading = i == 0 ? 0f : cell.Gaps[0] * i;
                    if (order != Level.Ground)
                    {
                        QueueArm(cell, sections[i], heading, order, false, context);
                        QueueArm(cell, sections[i], heading + 180f, order, true, context);
                        continue;
                    }

                    float a = math.radians(heading);
                    float3 dir = new float3(math.cos(a), 0f, math.sin(a));
                    float3 from = cell.Centre - dir * ArmLength, to = cell.Centre + dir * ArmLength;
                    from.y = MapSession.GroundHeight(from.x, from.z);
                    to.y = MapSession.GroundHeight(to.x, to.z);
                    Queue(cell, new BuildRoadCommand(Bezier3.Line(from, to), context, sections[i]));
                }
            }

            return true;
        }

        /// <summary>A gap for a bridge cell: a river, a dry valley or a valley with a river, and the bridge type asked for.</summary>
        sealed class GapSpec
        {
            public bool Valley;
            public float Width, Depth, River;
            public BridgeStyle Style;

            /// <summary>Reads <c>&lt;kind&gt;@river:W</c>, <c>@valley:W:D</c> or <c>@valley:W:D:R</c>, then <c>/&lt;bridge&gt;</c>.</summary>
            public static bool TryParse(string kind, out string line, out GapSpec gap, out string why)
            {
                gap = null;
                why = null;
                int at = kind.IndexOf('@');
                line = kind.Substring(0, at);
                string rest = kind.Substring(at + 1), style = "auto";
                int slash = rest.IndexOf('/');
                if (slash >= 0)
                {
                    style = rest.Substring(slash + 1);
                    rest = rest.Substring(0, slash);
                }

                string[] p = rest.Split(':');
                var g = new GapSpec { Valley = p[0] == "valley" };
                bool ok = (p[0] == "river" && p.Length == 2) || (g.Valley && (p.Length == 3 || p.Length == 4));
                float F(int i) => i < p.Length && float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : float.NaN;
                if (ok && g.Valley)
                {
                    g.Width = F(1);
                    g.Depth = F(2);
                    g.River = p.Length == 4 ? F(3) : 0f;
                    ok = g.Width >= 20f && g.Width <= 800f && g.Depth >= 2f && g.Depth <= 120f && g.River >= 0f && g.River <= math.min(200f, g.Width * 0.5f);
                }
                else if (ok)
                {
                    g.River = g.Width = F(1);
                    ok = g.River >= 5f && g.River <= 200f;
                }

                g.Style = style switch
                {
                    "auto" => BridgeStyle.Auto, "viaduct" => BridgeStyle.Viaduct, "girder" => BridgeStyle.Girder, "arch" => BridgeStyle.Arch,
                    "cable" => BridgeStyle.CableStayed, "suspension" => BridgeStyle.Suspension, "bascule" => BridgeStyle.Bascule,
                    "swing" => BridgeStyle.Swing, "lift" => BridgeStyle.VerticalLift, _ => (BridgeStyle)255,
                };
                if (!ok || (int)g.Style == 255)
                {
                    why = $"cannot read the bridge kind {kind}: <kind>@river:W (5-200 m), @valley:W:D (20-800 m wide, 2-120 m deep) or @valley:W:D:R, then /auto|viaduct|girder|arch|cable|suspension|bascule|swing|lift";
                    return false;
                }

                gap = g;
                return true;
            }
        }

        /// <summary>Height of a river bridge's deck above the banks, metres: clear of the water for small boats.</summary>
        const float RiverDeck = 8f;

        /// <summary>The grade a bridge's approach climbs at: 80 % of the line's limit.</summary>
        static float ApproachGrade(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            float grade = rail != null ? RailRules.Current.MaxGradeOf(rail) : RoadEngineering.MaxGrade(section.Class);
            return math.max(0.005f, grade * 0.8f);
        }

        /// <summary>How far a bridge cell's line reaches each way from the centre, the gap crossing it at <paramref name="skew"/> degrees.</summary>
        static float GapReach(CrossSection section, GapSpec gap, float skew)
        {
            float across = gap.Width * 0.5f / math.max(0.2f, math.sin(math.radians(skew)));
            return gap.Valley ? across + ArmLength : across + 15f + RiverDeck / ApproachGrade(section) + 40f;
        }

        /// <summary>
        /// A bridge cell: the gap dug through the centre at the cell's angle to the line (a valley by flattening
        /// brushes along it, 5 m deeper each pass; a river as a drainage canal, filling to just under its banks), then
        /// the line across it along x. Over a valley it is one piece at the ground's height in the elevated mode, which
        /// stands on structures where the ground falls away; over a river, ramps up to <see cref="RiverDeck"/> on each
        /// bank and a span between, as a player draws it, the span of the bridge type asked for.
        /// </summary>
        static bool QueueBridge(Cell cell, TerraformContext context)
        {
            if (!GapSpec.TryParse(cell.Kind, out string line, out GapSpec gap, out string why))
            {
                Debug.LogWarning(LogPrefix + why);
                return false;
            }

            CrossSection section = Section(line, out cell.Buried);
            if (section == null)
            {
                Debug.LogWarning(LogPrefix + "no road or rail kind " + line);
                return false;
            }

            cell.Gap = gap;
            float skew = cell.Gaps[0];
            float reach = cell.Reach = GapReach(section, gap, skew);
            float a = math.radians(skew);
            float2 along = new float2(math.cos(a), math.sin(a)), centre = cell.Centre.xz;

            // The valley runs past where the line meets it, to the cell's edge.
            float valleyHalf = reach;
            if (gap.Valley)
            {
                float radius = gap.Width * 0.5f, target = cell.Centre.y - gap.Depth;
                int passes = (int)math.ceil(gap.Depth / Terraformer.MaxStepPerApplication) + 1;
                for (int pass = 0; pass < passes; pass++)
                {
                    for (float t = -valleyHalf; t <= valleyHalf + 0.1f; t += radius * 0.4f)
                    {
                        var brush = new TerraformBrush
                        {
                            Centre = centre + along * t, Radius = radius, Strength = 1f, Operation = TerraformOperation.Flatten, TargetHeight = target,
                        };
                        CommandQueue.EnqueueFromRules(new TerraformCommand(brush, context));
                    }
                }
            }

            if (gap.River > 0f)
            {
                // Short of the valley's ends, where its floor climbs back to the ground.
                float half = gap.Valley ? valleyHalf - gap.Width * 0.5f : valleyHalf;
                CommandQueue.EnqueueFromRules(new DigCanalCommand(new[] { centre - along * half, centre + along * half },
                    new[] { gap.River }, new[] { 4f }, CanalBank.Earth, CanalUse.Drainage, true));
            }

            float3 Point(float x, float up)
            {
                float3 p = cell.Centre + new float3(x, 0f, 0f);
                p.y = (gap.Valley ? cell.Centre.y : MapSession.GroundHeight(p.x, p.z)) + up;
                return p;
            }

            if (gap.Valley)
            {
                Queue(cell, new BuildRoadCommand(Bezier3.Line(Point(-reach, 0f), Point(reach, 0f)), context, section,
                    RoadVerticalMode.ConstantSlopeElevated, null, TunnelLayout.Auto, new RoadShape(gap.Style)));
                return true;
            }

            // The banks a few metres past the water, where the line crosses it at the skew.
            float bank = gap.River * 0.5f / math.max(0.2f, math.sin(a)) + 15f, ramp = RiverDeck / ApproachGrade(section);
            float3 p0 = Point(-bank - ramp, 0f), p1 = Point(-bank, RiverDeck), p2 = Point(bank, RiverDeck), p3 = Point(bank + ramp, 0f);
            p1.y = p0.y + RiverDeck;
            p2.y = p3.y + RiverDeck;
            // Heights as the shape's elevations above the ground: the curve's own heights only pick between stacked decks.
            Queue(cell, new BuildRoadCommand(Bezier3.Line(p0, p1), context, section, RoadVerticalMode.ConstantSlopeElevated, null,
                TunnelLayout.Auto, new RoadShape(BridgeStyle.Auto, 0f, RiverDeck)));
            Queue(cell, new BuildRoadCommand(Bezier3.Line(p1, p2), context, section, RoadVerticalMode.ConstantSlopeElevated, null,
                TunnelLayout.Auto, new RoadShape(gap.Style, RiverDeck, RiverDeck)));
            Queue(cell, new BuildRoadCommand(Bezier3.Line(p2, p3), context, section, RoadVerticalMode.ConstantSlopeElevated, null,
                TunnelLayout.Auto, new RoadShape(BridgeStyle.Auto, RiverDeck, 0f)));
            return true;
        }

        // ---------- Oil pipelines and tilted ground (#1129) ----------

        /// <summary>The mark of an oil pipeline cell's kind: <c>oil:&lt;type&gt;</c>, the type's <c>oil.</c> prefix optional.</summary>
        const string OilMark = "oil:";

        static bool IsOil(string kind) => kind.StartsWith(OilMark, StringComparison.Ordinal);

        static string FullOil(string kind)
        {
            string type = kind.Substring(OilMark.Length);
            return OilMark + (type.Contains('.') ? type : "oil." + type);
        }

        /// <summary>
        /// An oil pipeline cell: one straight segment an arm from the centre out (every other one drawn towards it),
        /// each joining the others' ends at the centre as a player's would (<see cref="OilPipelines.SnapM"/>).
        /// </summary>
        static bool QueueOil(Cell cell)
        {
            string type = cell.Kind.Substring(OilMark.Length);
            if (OilPipelines.Type(type) == null)
            {
                Debug.LogWarning(LogPrefix + "no oil pipeline type " + type + ": " + string.Join(", ", OilPipelines.Types.Select(t => t.Id)));
                return false;
            }

            float heading = 0f;
            for (int k = 0; k < cell.Arms; k++)
            {
                float a = math.radians(heading);
                float2 end = cell.Centre.xz + new float2(math.cos(a), math.sin(a)) * ArmLength;
                var command = k % 2 == 0 ? new BuildOilPipelineCommand(type, cell.Centre.xz, end) : new BuildOilPipelineCommand(type, end, cell.Centre.xz);
                cell.Commands.Add(new Arm { Oil = command });
                CommandQueue.EnqueueFromRules(command);
                heading += cell.Gaps[k];
            }

            return true;
        }

        /// <summary>
        /// How far either side of the centre a kind's cell is tilted, metres: past the ends of its arms. 0 for a kind
        /// that is not tilted: a bridge (it digs its own gap), a ridge, a mover (a funicular raises its own hill), or one whose
        /// arms reach further than an even slope can be graded across.
        /// </summary>
        static float TiltHalf(string kind)
        {
            if (RidgeKind.Is(kind) || kind.Contains('@') || Mover(kind) != null) return 0f;
            float reach = ArmLength;
            if (IsSwitch(kind)) reach = SwitchReach(kind);
            else
            {
                foreach (string side in kind.Split('*'))
                {
                    Level level = LevelOf(side, out string inner);
                    if (level == Level.Ground) continue;
                    CrossSection section = Section(inner, out _);
                    if (section != null) reach = math.max(reach, Reach(section, level, out _, out _));
                }
            }

            float half = reach + 10f;
            return half <= SlopeRun.MaxHalfWidth ? half : 0f;
        }

        /// <summary>
        /// Tilts a cell's ground to its grade, falling towards +x through the centre's height: the ground at the two
        /// ends along x brought to the plane's height by flatten brushes (5 m a pass), then an even slope graded between
        /// them as wide as the cell's arms reach, with its cuttings and embankments (<see cref="TerraformSlopeCommand"/>).
        /// </summary>
        static void QueueTilt(Cell cell, TerraformContext context)
        {
            float half = cell.TiltHalf, y = cell.Centre.y;
            float2 up = cell.Centre.xz - new float2(half, 0f), down = cell.Centre.xz + new float2(half, 0f);
            float upY = JunctionGridChecks.PlaneHeight(y, -half, cell.Grade), downY = JunctionGridChecks.PlaneHeight(y, half, cell.Grade);
            int passes = (int)math.ceil(math.abs(upY - y) / Terraformer.MaxStepPerApplication) + 1;
            for (int pass = 0; pass < passes; pass++)
            {
                foreach ((float2 at, float target) in new[] { (up, upY), (down, downY) })
                {
                    var brush = new TerraformBrush { Centre = at, Radius = 8f, Strength = 1f, Operation = TerraformOperation.Flatten, TargetHeight = target };
                    CommandQueue.EnqueueFromRules(new TerraformCommand(brush, context));
                }
            }

            CommandQueue.EnqueueFromRules(new TerraformSlopeCommand(up, down, half, context));
        }

        // ---------- Railway switches (#1147) ----------

        /// <summary>The mark of a switch cell's kind: <c>switch:&lt;main&gt;[,&lt;branch&gt;][#&lt;size&gt;]</c>.</summary>
        const string SwitchMark = "switch:";

        static bool IsSwitch(string kind) => kind.StartsWith(SwitchMark, StringComparison.Ordinal);

        /// <summary>
        /// The parts of a switch cell's kind (#1147): the line straight through the centre, the line branching off it
        /// (the same, when not given) and the switch size asked for (<c>auto</c>, the game's for the line's speed, when
        /// not given; <c>all</c> for every railway size). False for any other kind.
        /// </summary>
        public static bool TryParseSwitch(string kind, out string main, out string branch, out string size)
        {
            main = branch = null;
            size = "auto";
            if (kind == null || !kind.StartsWith(SwitchMark, StringComparison.Ordinal)) return false;
            string rest = kind.Substring(SwitchMark.Length);
            int hash = rest.IndexOf('#');
            if (hash >= 0)
            {
                size = rest.Substring(hash + 1).Trim();
                rest = rest.Substring(0, hash);
                if (size.Length == 0) size = "auto";
            }

            string[] lines = rest.Split(',');
            main = lines[0].Trim();
            branch = lines.Length > 1 && lines[1].Trim().Length > 0 ? lines[1].Trim() : main;
            return main.Length > 0 && lines.Length <= 2;
        }

        /// <summary>A switch cell's kind once per railway switch size where it asks for <c>all</c>; as it is otherwise.</summary>
        public static List<string> ExpandSwitch(string kind)
        {
            var kinds = new List<string>();
            if (!TryParseSwitch(kind, out string main, out string branch, out string size) || size != "all")
            {
                kinds.Add(kind);
                return kinds;
            }

            foreach (SwitchSize s in RailSwitches.Sizes)
            {
                if (!s.Tram) kinds.Add(SwitchMark + main + "," + branch + "#" + s.Name);
            }

            return kinds;
        }

        /// <summary>The size a switch cell asks for as kept in a junction's settings (<see cref="JunctionSettings.SwitchSize"/>): 0 for the game's, -1 for a name that is no railway switch.</summary>
        public static int SwitchSizeOf(string size)
        {
            if (string.IsNullOrEmpty(size) || size == "auto") return 0;
            for (int i = 0; i < RailSwitches.Sizes.Length; i++)
            {
                if (!RailSwitches.Sizes[i].Tram && RailSwitches.Sizes[i].Name == size) return i + 1;
            }

            return -1;
        }

        /// <summary>
        /// The shapes of a switch cell (#1147): a line straight through the centre and a branch leaving it at every
        /// angle from <paramref name="step"/> to the most a switch allows (<see cref="RailBends.SwitchDegrees"/>), as
        /// the gaps between the main line's east arm, the branch and the main line's west arm: θ, 180 − θ, 180.
        /// </summary>
        public static List<int[]> SwitchAngles(int step)
        {
            var list = new List<int[]>();
            for (int a = step; a <= (int)RailBends.SwitchDegrees; a += step) list.Add(new[] { a, 180 - a, 180 });
            return list;
        }

        static string FullSwitch(string kind)
        {
            if (!TryParseSwitch(kind, out string main, out string branch, out string size)) return kind;
            return SwitchMark + Full(main) + "," + Full(branch) + (size == "auto" ? "" : "#" + size);
        }

        static string SwitchShortKind(string kind)
        {
            TryParseSwitch(kind, out string main, out string branch, out string size);
            static string Short(string id) => (id.StartsWith("core.", StringComparison.Ordinal) ? id.Substring(5) : id).Replace(':', '_').Replace('+', '_');
            return "switch_" + Short(main) + (branch != main ? "_to_" + Short(branch) : "") + "_" + size.Replace(':', '-');
        }

        /// <summary>
        /// How far a switch cell's lines reach from the centre, metres: room for the switch the cell asks for, or the
        /// main line's own for its speed, inside the junction (it takes up to 45 % of an arm), and some track beyond.
        /// </summary>
        static float SwitchReach(string kind)
        {
            if (!TryParseSwitch(kind, out string main, out _, out string size)) return ArmLength;
            int chosen = SwitchSizeOf(size);
            RailCrossSection rail = RailSections.RailOf(Section(main, out _));
            if (chosen <= 0 && rail != null) chosen = RailSwitches.ForLine(rail.Kind, rail.SpeedLimit);
            SwitchSize? switchSize = RailSwitches.Of((byte)math.max(0, chosen));
            return switchSize == null ? ArmLength : math.max(ArmLength, switchSize.Value.Length / 0.45f + 30f);
        }

        /// <summary>
        /// A switch cell (#1147): the main line straight through the centre as one piece, as a player draws it, then the
        /// branch from the centre out at the cell's angle, which splits it there; then the switch size asked for, set on
        /// the junction as its page sets it. A quadruple-track line with a double-track branch puts six tracks beyond it.
        /// </summary>
        static bool QueueSwitch(Cell cell, TerraformContext context)
        {
            if (!TryParseSwitch(cell.Kind, out string main, out string branch, out string size))
            {
                Debug.LogWarning(LogPrefix + "not a switch kind " + cell.Kind);
                return false;
            }

            CrossSection mainSection = Section(main, out _), branchSection = Section(branch, out _);
            int chosen = SwitchSizeOf(size);
            if (mainSection == null || branchSection == null || RailSections.RailOf(mainSection) == null || RailSections.RailOf(branchSection) == null || chosen < 0)
            {
                Debug.LogWarning(LogPrefix + "no railway kind or switch size in " + cell.Kind);
                return false;
            }

            float reach = cell.Reach > 0f ? cell.Reach : ArmLength;
            float3 from = cell.Centre - new float3(reach, 0f, 0f), to = cell.Centre + new float3(reach, 0f, 0f);
            from.y = MapSession.GroundHeight(from.x, from.z);
            to.y = MapSession.GroundHeight(to.x, to.z);
            Queue(cell, new BuildRoadCommand(Bezier3.Line(from, to), context, mainSection));

            float a = math.radians(cell.Gaps[0]);
            float3 end = cell.Centre + new float3(math.cos(a), 0f, math.sin(a)) * reach;
            end.y = MapSession.GroundHeight(end.x, end.z);
            Queue(cell, new BuildRoadCommand(Bezier3.Line(cell.Centre, end), context, branchSection));

            if (chosen > 0)
            {
                JunctionSettings settings = JunctionSettings.Auto;
                settings.SwitchSize = (byte)chosen;
                CommandQueue.EnqueueFromRules(new SetJunctionCommand(cell.Centre, settings));
            }

            return true;
        }

        // ---------- Monorails, cable cars and funiculars ----------

        /// <summary>How far a monorail's or cable car's arms reach from the centre, metres: room for a 100 m bend and a tricable's 300 m between stations.</summary>
        const float MoverReach = 400f;

        /// <summary>The steepest grade a funicular cell asks for, percent: the hill type's limit.</summary>
        const int MaxFunicularGrade = 60;

        /// <summary>How far a funicular climbs across the map from bottom to top station, metres.</summary>
        const float FunicularRun = 200f;

        /// <summary>The sharpest turn a funicular bend cell asks for, degrees: the most a funicular may bend (#1144).</summary>
        const int MaxFunicularTurn = 90;

        /// <summary>The grade a funicular bend cell climbs at, percent: within both base types' limits.</summary>
        const float FunicularBendGrade = 20f;

        /// <summary><c>monorail</c>, <c>cablecar</c> or <c>funicular</c> for a kind written <c>monorail:&lt;type&gt;[@station|@branch|@depot]</c>, <c>cablecar:&lt;type&gt;</c> or <c>funicular:&lt;type&gt;</c>; null for any other.</summary>
        static string Mover(string kind)
        {
            foreach (string mode in new[] { "monorail", "cablecar", "funicular" })
            {
                if (kind.StartsWith(mode + ":", StringComparison.Ordinal)) return mode;
            }

            return null;
        }

        /// <summary>
        /// A monorail or cable car cell: one line from the first arm's end through the centre to the second's (round a
        /// bend there, or through a station: <c>@station</c>; a cable car's centre is always an angle station), and one
        /// more line from the centre out along each further arm, starting at the same place, as a player would lay
        /// branches from one station (they share its platforms, #1145). <c>monorail:&lt;type&gt;@branch</c>: the first line
        /// runs straight through the centre and each further arm branches off its beam there at a switch, at the arm's
        /// angle; every monorail line has a crossover (a loop, suspended) at each end. <c>@depot</c> (#1145): the first
        /// line straight through the centre, and for each further arm a depot whose switch is at the centre and whose
        /// yard lies at the arm's end. A funicular cell: a ridge raised
        /// to the cell's grade, a funicular up one side to a top station on the crest and a second down the other side
        /// from the same place. <c>@bend</c> (#1144): a cable car turns at the centre on a tower with deflection sheaves
        /// or, where the turn is larger, at an angle station without passengers; a funicular climbs a ramp at
        /// <see cref="FunicularBendGrade"/> round a bend there, its shapes every turn from the step to 90 degrees.
        /// </summary>
        static bool QueueMover(Cell cell)
        {
            string mode = Mover(cell.Kind);
            string type = cell.Kind.Substring(mode.Length + 1);
            bool atStation = type.EndsWith("@station", StringComparison.Ordinal);
            if (atStation) type = type.Substring(0, type.Length - "@station".Length);
            bool branch = mode == "monorail" && type.EndsWith("@branch", StringComparison.Ordinal);
            if (branch) type = type.Substring(0, type.Length - "@branch".Length);
            bool depot = mode == "monorail" && type.EndsWith("@depot", StringComparison.Ordinal);
            if (depot) type = type.Substring(0, type.Length - "@depot".Length);
            // A bend at the centre (#1144): a cable car's turning tower or angle station without passengers, a funicular's curve.
            bool bend = mode != "monorail" && type.EndsWith("@bend", StringComparison.Ordinal);
            if (bend) type = type.Substring(0, type.Length - "@bend".Length);
            bool known = mode == "monorail" ? OpenSquare.Core.Transit.MonorailCatalog.Type(type) != null
                : mode == "cablecar" ? OpenSquare.Core.Transit.RopewayCatalog.Type(type) != null : OpenSquare.Core.Transit.Funiculars.Type(type) != null;
            if (!known)
            {
                Debug.LogWarning(LogPrefix + $"no {mode} type {type}");
                return false;
            }

            float3 Ground(float3 p)
            {
                p.y = MapSession.GroundHeight(p.x, p.z);
                return p;
            }

            if (mode == "funicular")
            {
                if (bend) QueueFunicularBend(cell, type);
                else QueueFunicular(cell, type);
                return true;
            }

            var ends = new List<float3>();
            float heading = 0f;
            for (int k = 0; k < cell.Arms; k++)
            {
                float a = math.radians(heading);
                ends.Add(Ground(cell.Centre + new float3(math.cos(a), 0f, math.sin(a)) * MoverReach));
                heading += cell.Gaps[k];
            }

            float3 centre = Ground(cell.Centre);
            var lines = new List<(float3[] points, bool[] stations)>
            {
                branch || depot
                    ? (new[] { ends[0], centre, Ground(centre * 2f - ends[0]) }, new[] { true, false, true })
                    : (new[] { ends[0], centre, ends[1] }, new[] { true, (mode == "cablecar" && !bend) || atStation, true }),
            };
            for (int k = branch ? 1 : 2; k < ends.Count && !depot; k++) lines.Add((new[] { centre, ends[k] }, new[] { true, true }));

            foreach ((float3[] points, bool[] stations) in lines)
            {
                if (mode == "monorail")
                {
                    var add = new AddMonorailLineCommand(type, points, stations, 0, true);
                    QueueOther(cell, add, () => add.Line != Entity.Null, () => add.Reason);
                }
                else
                {
                    var add = new AddCableCarLineCommand(type, points, System.Array.ConvertAll(stations, station => !station), true);
                    QueueOther(cell, add, () => add.Line != Entity.Null, () => add.Reason);
                }
            }

            // A depot off the line's beam at the centre toward each further arm's end (#1145).
            for (int k = 1; depot && k < ends.Count; k++)
            {
                var add = new AddMonorailDepotCommand(type, centre, ends[k], true);
                QueueOther(cell, add, () => add.Number > 0, () => add.Reason);
            }

            return true;
        }

        /// <summary>A ridge across the cell along x, rising at the cell's grade from the ground to a crest at the centre, and a funicular up each side.</summary>
        static void QueueFunicular(Cell cell, string type)
        {
            float grade = cell.Gaps[0] / 100f, rise = grade * FunicularRun, top = cell.Centre.y + rise;
            const float Radius = 12f, Spacing = 5f;
            int passes = (int)math.ceil(rise / Terraformer.MaxStepPerApplication) + 1;
            for (int pass = 0; pass < passes; pass++)
            {
                // Higher each pass, so each brush lifts its ground at most one step on the way up to its height.
                float cap = math.min(top, cell.Centre.y + (pass + 1) * Terraformer.MaxStepPerApplication);
                for (float x = -FunicularRun; x <= FunicularRun + 0.1f; x += Spacing)
                {
                    float target = math.min(cap, top - grade * math.abs(x));
                    if (target <= cell.Centre.y + 0.05f) continue;
                    var brush = new TerraformBrush
                    {
                        Centre = cell.Centre.xz + new float2(x, 0f), Radius = Radius, Strength = 1f, Operation = TerraformOperation.Flatten, TargetHeight = target,
                    };
                    CommandQueue.EnqueueFromRules(new TerraformCommand(brush, TerraformContext.ScenarioEditor));
                }
            }

            float3 crest = cell.Centre + new float3(0f, rise, 0f);
            float3 west = cell.Centre - new float3(FunicularRun, 0f, 0f), east = cell.Centre + new float3(FunicularRun, 0f, 0f);
            var up = new PlaceFunicularCommand(type, west, crest, true);
            QueueOther(cell, up, () => up.Placed != Entity.Null, () => up.Reason);
            var down = new PlaceFunicularCommand(type, crest, east, true);
            QueueOther(cell, down, () => down.Placed != Entity.Null, () => down.Reason);
        }

        /// <summary>
        /// A funicular round a bend at the centre (#1144): a ramp raised at <see cref="FunicularBendGrade"/> along
        /// x to the centre, then on along the cell's turn, and a funicular from its foot up round the bend to its top.
        /// </summary>
        static void QueueFunicularBend(Cell cell, string type)
        {
            float turn = math.radians(cell.Gaps[0]), leg = FunicularRun * 0.5f, grade = FunicularBendGrade / 100f;
            float2 start = cell.Centre.xz - new float2(leg, 0f), centre = cell.Centre.xz, end = centre + new float2(math.cos(turn), math.sin(turn)) * leg;
            float top = cell.Centre.y + grade * 2f * leg;
            const float Radius = 12f, Spacing = 5f;
            int passes = (int)math.ceil((top - cell.Centre.y) / Terraformer.MaxStepPerApplication) + 1;
            for (int pass = 0; pass < passes; pass++)
            {
                float cap = math.min(top, cell.Centre.y + (pass + 1) * Terraformer.MaxStepPerApplication);
                for (float s = Spacing; s <= 2f * leg + 0.1f; s += Spacing)
                {
                    float2 at = s <= leg ? math.lerp(start, centre, s / leg) : math.lerp(centre, end, (s - leg) / leg);
                    float target = math.min(cap, cell.Centre.y + grade * s);
                    if (target <= cell.Centre.y + 0.05f) continue;
                    var brush = new TerraformBrush { Centre = at, Radius = Radius, Strength = 1f, Operation = TerraformOperation.Flatten, TargetHeight = target };
                    CommandQueue.EnqueueFromRules(new TerraformCommand(brush, TerraformContext.ScenarioEditor));
                }
            }

            var up = new PlaceFunicularCommand(type, new float3(start.x, cell.Centre.y, start.y), new float3(end.x, top, end.y), new[] { cell.Centre }, true);
            QueueOther(cell, up, () => up.Placed != Entity.Null, () => up.Reason);
        }

        static void QueueOther(Cell cell, ISimCommand command, Func<bool> built, Func<string> why)
        {
            cell.Commands.Add(new Arm { Built = built, Why = why });
            CommandQueue.EnqueueFromRules(command);
        }

        static void Queue(Cell cell, BuildRoadCommand road)
        {
            cell.Commands.Add(new Arm { Road = road });
            // As the rules: a player needs the central government's leave for state roads (motorways,
            // expressways, trunk roads) and the state's grid, and the test is of the junctions, not of the permissions.
            CommandQueue.EnqueueFromRules(road);
        }

        // ---------- The list ----------

        void WriteCells(List<Cell> cells)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            List<(float3 position, int arms)> nodes = Nodes(em);
            nodes.AddRange(UtilityPoints(em));
            nodes.AddRange(OilEnds());
            List<(float3 position, int ends)> unjoinedEnds = UnjoinedLaneEnds(em);
            List<(float3 position, bool lit)> lampSamples = LampSamples(em);
            List<(float3 position, int turns, float least)> tramTurns = TramTurns(em);
            var text = new StringBuilder();
            text.AppendLine("cell\trow\tcolumn\tkind\tarms\tgaps\tgrade\tx\tz\tground_range\tbuilt\tsegments_made\tnode_arms\tnodes_near\tunjoined\tparts\tfall\tnetwork\trefused\troad_m\tlit_m\ttram_turns\ttram_r\ttunnel\ttunnel_m\tentrances");
            int refusedCells = 0, wrongNodes = 0, unjoinedCells = 0, apartCells = 0, fallCells = 0, logged = 0;
            var whole = new Dictionary<Cell, bool>();
            var tramRadius = new Dictionary<Cell, float>();
            foreach (Cell cell in cells)
            {
                int built = cell.Commands.Count(c => c.Made > 0);
                int made = cell.Commands.Sum(c => c.Made);
                string refused = string.Join(" | ", cell.Commands.Select((c, k) => c.Made > 0 ? null : $"arm {k + 1}: {c.Reason ?? "never applied (refused before it ran)"}").Where(s => s != null));
                if (refused.Length > 0) refusedCells++;

                // The node at the centre and any other within the arms' reach: an arm that split another shows here.
                int nodeArms = 0, near = 0;
                foreach ((float3 p, int a) in nodes)
                {
                    float d = math.distance(p.xz, cell.Centre.xz);
                    if (d < 1f) nodeArms = math.max(nodeArms, a);
                    if (d < ArmLength + 5f) near++;
                }

                if (cell.Expected >= 0 && nodeArms != (cell.Expected > 0 ? cell.Expected : cell.Arms)) wrongNodes++;

                // Built but not joined (#1154): lanes that end at the centre node with no turn out of it.
                int unjoined = 0;
                foreach ((float3 p, int ends) in unjoinedEnds)
                {
                    if (math.distance(p.xz, cell.Centre.xz) < 1f) unjoined += ends;
                }

                if (unjoined > 0) unjoinedCells++;
                whole[cell] = refused.Length == 0 && unjoined == 0;

                // The utility lines, oil pipelines and supplements (#1129): one network part through the node, and sewers and drains falling to an outfall.
                (int parts, string fall, string why) = Network(em, cell);
                if (parts > 1) apartCells++;
                if (fall == "no") fallCells++;
                if ((parts > 1 || fall == "no") && logged++ < 100) Debug.LogWarning(LogPrefix + $"unjoined: {cell.Name}: {why}");

                // Street lamps (#1146): metres of road within the arms' reach, and how many of them are lit.
                int roadSamples = 0, litSamples = 0;
                foreach ((float3 p, bool lit) in lampSamples)
                {
                    if (math.distance(p.xz, cell.Centre.xz) >= ArmLength + 5f) continue;
                    roadSamples++;
                    if (lit) litSamples++;
                }

                // Tram corners (#1257): the tram turns through the centre node that turn, and the tightest of them.
                int tramCorners = 0;
                float tramLeast = float.PositiveInfinity;
                foreach ((float3 p, int turns, float least) in tramTurns)
                {
                    if (math.distance(p.xz, cell.Centre.xz) >= 1f) continue;
                    tramCorners += turns;
                    tramLeast = math.min(tramLeast, least);
                }

                tramRadius[cell] = tramLeast;

                text.AppendLine(string.Join("\t", cell.Name, cell.Row, cell.Column, cell.Kind, cell.Arms, string.Join(" ", cell.Gaps), cell.Grade,
                    F(cell.Centre.x), F(cell.Centre.z), F(GroundRange(cell.Centre.xz)), built, made, nodeArms, near, unjoined,
                    parts < 0 ? "-" : parts.ToString(CultureInfo.InvariantCulture), fall, why.Length > 0 ? why : "-", refused,
                    F(roadSamples * StreetLightMap.SampleMetres), F(litSamples * StreetLightMap.SampleMetres),
                    tramCorners, float.IsInfinity(tramLeast) ? "-" : F(tramLeast), TunnelColumns(cell)));
            }

            File.WriteAllText(Path.Combine(m_Folder, "cells.tsv"), text.ToString());
            Debug.Log(LogPrefix + $"cells.tsv: {cells.Count} cells, {refusedCells} with an arm refused, {wrongNodes} whose centre node does not have its arms, {unjoinedCells} built but not joined (lanes end at the centre with no turn), {apartCells} whose lines are not one network through the node (unjoined), {fallCells} whose sewers or drains do not fall to an outfall");
            RailSummary(cells, whole);
            TramSummary(cells, tramRadius);
            RidgeSummary(cells);
        }

        /// <summary>
        /// For each kind with tram track (at each grade, #1257): how many cells' trams turn at the centre, the
        /// tightest such turn, and how many are tighter than the rules let light rail curve, on the open line and on
        /// depot track, at the track's gauge.
        /// </summary>
        static void TramSummary(List<Cell> cells, Dictionary<Cell, float> tramRadius)
        {
            foreach (IGrouping<(string kind, int grade), Cell> group in cells.GroupBy(c => (c.Kind, c.Grade)))
            {
                string kind = group.Key.kind;
                if (RidgeKind.Is(kind) || kind.Contains('*') || kind.Contains('@') || Mover(kind) != null || IsOil(kind) || IsSwitch(kind) || kind.StartsWith("line:", StringComparison.Ordinal)) continue;
                LevelOf(kind, out string inner);
                CrossSection section = Section(inner, out _);
                if (section == null) continue;
                RailCrossSection rail = RailSections.RailOf(section);
                bool tram = section.Has(LaneType.LightRail) || (rail != null && rail.Kind == RailKind.LightRail);
                if (!tram) continue;
                int gauge = rail != null
                    ? rail.GaugeMm
                    : TrackGauges.OrStandard(section.TrackGaugeMm);
                float open = RailRules.Current.MinCurveRadius(RailKind.LightRail, 0f, gauge);
                float depot = RailRules.Current.ServiceMinRadius(RailKind.LightRail, gauge);
                (float least, int cornered, int tighter) = JunctionGridChecks.TramCorners(group.Select(c => tramRadius.TryGetValue(c, out float r) ? r : float.PositiveInfinity), depot);
                var (_, _, tighterThanOpen) = JunctionGridChecks.TramCorners(group.Select(c => tramRadius.TryGetValue(c, out float r) ? r : float.PositiveInfinity), open);
                Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture,
                    "tram: {0} at {1} %, {2} mm: {3} of {4} cells turn a tram at the centre, the tightest {5}; {6} tighter than the rules' open-line least {7:0} m, {8} than the depot least {9:0} m",
                    kind, group.Key.grade, gauge, cornered, group.Count(), float.IsInfinity(least) ? "none" : least.ToString("0.#", CultureInfo.InvariantCulture) + " m",
                    tighterThanOpen, open, tighter, depot));
            }
        }

        /// <summary>
        /// Every node where trams turn (#1257): how many tram turns through it turn by
        /// <see cref="JunctionGridChecks.TramCornerDegrees"/> or more, and the least radius of those turns' curves.
        /// </summary>
        static List<(float3, int, float)> TramTurns(EntityManager em)
        {
            var list = new List<(float3, int, float)>();
            LaneNetwork network = OpenSquare.Simulation.Roads.LaneNetworkSystem.Rebuild(em)?.Network;
            if (network?.Turns == null || network.Junctions == null) return list;
            var count = new int[network.Junctions.Length];
            var least = new float[network.Junctions.Length];
            for (int j = 0; j < least.Length; j++) least[j] = float.PositiveInfinity;
            foreach (NetTurn turn in network.Turns)
            {
                if (turn.Junction < 0 || turn.Junction >= count.Length) continue;
                if (!IsTram(network.Lanes[turn.From]) || !IsTram(network.Lanes[turn.To])) continue;
                float2 a = math.normalizesafe(turn.Curve.Direction(0f).xz), b = math.normalizesafe(turn.Curve.Direction(1f).xz);
                float degrees = math.degrees(math.acos(math.clamp(math.dot(a, b), -1f, 1f)));
                if (degrees < JunctionGridChecks.TramCornerDegrees) continue;
                count[turn.Junction]++;
                least[turn.Junction] = math.min(least[turn.Junction], RailSections.MinRadius(turn.Curve, 16));
            }

            for (int j = 0; j < count.Length; j++)
            {
                if (count[j] > 0) list.Add((network.Junctions[j].Position, count[j], least[j]));
            }

            return list;
        }

        static bool IsTram(in NetLane lane) =>
            lane.Type == LaneType.LightRail || (lane.Type == LaneType.Rail && lane.RailKind == (byte)(RailKind.LightRail + 1));

        /// <summary>
        /// For each railway or switch kind (at each grade), the least angle between two arms of a cell built whole,
        /// the greatest of a cell with an arm refused or not joined, and the rules' least curve radius for its speed (#1129).
        /// </summary>
        static void RailSummary(List<Cell> cells, Dictionary<Cell, bool> whole)
        {
            foreach (IGrouping<(string kind, int grade), Cell> group in cells.GroupBy(c => (c.Kind, c.Grade)))
            {
                string kind = group.Key.kind;
                string line = null;
                if (IsSwitch(kind)) TryParseSwitch(kind, out line, out _, out _);
                else if (!RidgeKind.Is(kind) && !kind.Contains('*') && !kind.Contains('@') && Mover(kind) == null && !IsOil(kind) && !kind.StartsWith("line:", StringComparison.Ordinal)) LevelOf(kind, out line);
                RailCrossSection rail = line != null ? RailSections.RailOf(Section(line, out _)) : null;
                if (rail == null) continue;
                (int least, int most) = JunctionGridChecks.Angles(group.Select(c => (c.Gaps, whole[c])));
                int gauge = rail.GaugeMm;
                float radius = RailRules.Current.MinCurveRadius(rail.Kind, rail.SpeedLimit, gauge);
                Debug.Log(LogPrefix + string.Format(CultureInfo.InvariantCulture,
                    "rail: {0} at {1} %: least angle built whole {2}, refused or unjoined up to {3}; the rules' least curve radius {4:0} m at {5:0} km/h",
                    kind, group.Key.grade, least < 0 ? "none" : least + "°", most < 0 ? "none" : most + "°", radius, rail.SpeedLimit * 3.6f));
            }
        }

        // ---------- Network parts (#1129) ----------

        /// <summary>
        /// A utility line, oil pipeline or supplement cell's network through its node: how many parts its arms make
        /// (-1 for a kind with no network), whether a sewer or drain falls to an outfall (<c>ok</c>, <c>no</c>, or
        /// <c>-</c>), and why not, as the utility graphs and the drainage solver see them.
        /// </summary>
        static (int parts, string fall, string why) Network(EntityManager em, Cell cell)
        {
            if (IsOil(cell.Kind)) return OilNetwork(cell);
            if (cell.Kind.StartsWith("line:", StringComparison.Ordinal)) return LineNetwork(em, cell);
            if (RidgeKind.Is(cell.Kind) || cell.Kind.Contains('*') || cell.Kind.Contains('@') || IsSwitch(cell.Kind) || Mover(cell.Kind) != null) return (-1, "-", "");
            LevelOf(cell.Kind, out string inner);
            string[] parts = inner.Split('+');
            var supplements = new List<RoadSupplement>();
            for (int i = 1; i < parts.Length; i++)
            {
                if (Enum.TryParse(parts[i], out RoadSupplement s) && RoadSupplements.Module(s).kind != UtilityKind.None) supplements.Add(s);
            }

            if (supplements.Count == 0) return (-1, "-", "");
            int most = 0;
            string fall = "-";
            var why = new List<string>();
            foreach (RoadSupplement s in supplements)
            {
                (int p, string f, string w) = SupplementNetwork(em, cell, s);
                most = math.max(most, p);
                if (f == "no" || (f == "ok" && fall == "-")) fall = f;
                if (w.Length > 0) why.Add(supplements.Count > 1 ? s + ": " + w : w);
            }

            return (most, fall, string.Join("; ", why));
        }

        /// <summary>A key for a network node, as the utility graphs key theirs: an entity (a point or a junction), a rating where it matters, and which.</summary>
        static long NodeKey(Entity e, int rating, bool junction) => ((long)e.Index << 24) | ((long)(rating & 0xFFFF) << 1) | (junction ? 1L : 0L);

        static long Millimetres(float3 p) => (long)math.round(MapSession.GroundHeight(p.x, p.z) * 1000f);

        /// <summary>The node a drawn line's end joins, as the utility system's graph builders find it: a road junction's (by voltage or gas pressure), else the point's own.</summary>
        static long PointKey(EntityManager em, Entity point, in UtilityPoint p, LineType type)
        {
            bool gravity = UtilityCatalog.IsGravity(type.Kind);
            int rating = gravity ? 0 : type.Kind == UtilityKind.Gas ? GasPressure.NodeKey(GasPressure.TierOf(type)) : p.Rating;
            if (p.RoadNode != Entity.Null && em.Exists(p.RoadNode) && em.HasComponent<RoadNode>(p.RoadNode))
            {
                return NodeKey(p.RoadNode, type.Kind == UtilityKind.Power || type.Kind == UtilityKind.Gas ? rating : 0, true);
            }

            return NodeKey(point, rating, false);
        }

        static (int, string, string) LineNetwork(EntityManager em, Cell cell)
        {
            LineType type = UtilityCatalog.Line(cell.Kind.Substring(5));
            if (type == null) return (-1, "-", "");
            bool gravity = UtilityCatalog.IsGravity(type.Kind) && !type.RisingMain;
            var links = new List<JoinLink>();
            var atNode = new Dictionary<int, (float3 at, ushort rating)>();
            for (int k = 0; k < cell.Commands.Count; k++)
            {
                Entity e = cell.Commands[k].Line?.Built ?? Entity.Null;
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<UtilityLine>(e)) continue;
                UtilityLine l = em.GetComponentData<UtilityLine>(e);
                if (!em.Exists(l.A) || !em.Exists(l.B) || !em.HasComponent<UtilityPoint>(l.A) || !em.HasComponent<UtilityPoint>(l.B)) continue;
                UtilityPoint pa = em.GetComponentData<UtilityPoint>(l.A), pb = em.GetComponentData<UtilityPoint>(l.B);
                links.Add(new JoinLink(k, PointKey(em, l.A, pa, type), PointKey(em, l.B, pb, type), Millimetres(pa.Position), Millimetres(pb.Position),
                    type.Rating, (long)math.max(1f, l.Length)));
                UtilityPoint near = math.distance(pa.Position.xz, cell.Centre.xz) <= math.distance(pb.Position.xz, cell.Centre.xz) ? pa : pb;
                atNode[k] = (near.Position, near.Rating);
            }

            JoinReport report = JunctionGridChecks.Parts(links, cell.Commands.Count);
            string why = JunctionGridChecks.WhyApart(report, false, k => atNode.TryGetValue(k, out var end)
                ? string.Format(CultureInfo.InvariantCulture, "its end at a point {0:0.0} m from the node, rated {1}", math.distance(end.at.xz, cell.Centre.xz), end.rating)
                : null);
            string fall = "-";
            if (gravity && links.Count > 0)
            {
                bool falls = JunctionGridChecks.Falls(links, Millimetres(cell.Centre), out string fallWhy);
                fall = falls ? "ok" : "no";
                if (!falls) why = why.Length > 0 ? why + "; " + fallWhy : fallWhy;
            }

            return (report.Parts, fall, why);
        }

        static (int, string, string) OilNetwork(Cell cell)
        {
            OilPipelines pipelines = OilPipelineSession.Current;
            var links = new List<JoinLink>();
            var atNode = new Dictionary<int, float>();
            for (int k = 0; k < cell.Commands.Count; k++)
            {
                PipelineSegment segment = cell.Commands[k].Oil?.Built;
                if (segment == null) continue;
                // A network is the pipelines' own: segments sharing ends.
                long key = pipelines.NetworkOf(segment.Id)?.Id ?? -segment.Id;
                links.Add(new JoinLink(k, key, key));
                float a = math.distance(new float2(segment.A.X, segment.A.Z), cell.Centre.xz), b = math.distance(new float2(segment.B.X, segment.B.Z), cell.Centre.xz);
                atNode[k] = math.min(a, b);
            }

            JoinReport report = JunctionGridChecks.Parts(links, cell.Commands.Count);
            string why = JunctionGridChecks.WhyApart(report, false, k => atNode.TryGetValue(k, out float d)
                ? string.Format(CultureInfo.InvariantCulture, "a network of its own, its end {0:0.0} m from the node", d)
                : null);
            return (report.Parts, "-", why);
        }

        /// <summary>
        /// A road cell's supplement through its node: each road at the centre junction that carries the supplement's
        /// line (a power line of its voltage class) joins the junction's node, as the utility graphs join them; a road
        /// there without it is a part of its own (the main stops at the junction).
        /// </summary>
        static (int, string, string) SupplementNetwork(EntityManager em, Cell cell, RoadSupplement supplement)
        {
            (UtilityKind kind, ushort rating) = RoadSupplements.Module(supplement);
            Entity node = CentreNode(em, cell.Centre);
            if (node == Entity.Null) return (0, "-", "no junction at the centre");
            bool gravity = UtilityCatalog.IsGravity(kind);
            float3 centre = em.GetComponentData<RoadNode>(node).Position;
            DynamicBuffer<NodeSegment> at = em.GetBuffer<NodeSegment>(node, true);
            var links = new List<JoinLink>();
            var without = new List<int>();
            var headings = new float[cell.Arms];
            for (int k = 1; k < cell.Arms; k++) headings[k] = headings[k - 1] + cell.Gaps[k - 1];
            var segments = new List<Entity>();
            for (int i = 0; i < at.Length; i++) segments.Add(at[i].Segment);
            foreach (Entity segment in segments)
            {
                if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                RoadSegment seg = em.GetComponentData<RoadSegment>(segment);
                Entity far = seg.Start == node ? seg.End : seg.Start;
                if (!em.Exists(far) || !em.HasComponent<RoadNode>(far)) continue;
                float3 farAt = em.GetComponentData<RoadNode>(far).Position;
                int arm = NearestArm(headings, math.degrees(math.atan2(farAt.z - centre.z, farAt.x - centre.x)));
                UndergroundModule? module = null;
                if (em.HasBuffer<SegmentUndergroundModule>(segment))
                {
                    foreach (SegmentUndergroundModule m in em.GetBuffer<SegmentUndergroundModule>(segment, true))
                    {
                        if (m.Module.Kind == kind && (kind != UtilityKind.Power || (m.Module.Rating >= 10) == (rating >= 10)))
                        {
                            module = m.Module;
                            break;
                        }
                    }
                }

                LineType type = module != null ? UtilityCatalog.ForModule(kind, module.Value.Rating) : null;
                if (type == null)
                {
                    if (!without.Contains(arm)) without.Add(arm);
                    continue;
                }

                // Keyed as the graph builders key a junction: power by voltage, gas by pressure, the rest shared.
                int key = gravity ? 0 : kind == UtilityKind.Power ? module.Value.Rating : kind == UtilityKind.Gas ? GasPressure.NodeKey(GasPressure.TierOf(type)) : 0;
                links.Add(new JoinLink(arm, NodeKey(node, key, true), NodeKey(far, key, true), Millimetres(centre), Millimetres(farAt), type.Rating, (long)math.max(1f, seg.Length)));
            }

            JoinReport report = JunctionGridChecks.Parts(links, cell.Arms);
            without.RemoveAll(a => report.PartOfArm[a] >= 0);
            var why = new List<string>();
            string apart = JunctionGridChecks.WhyApart(report, false);
            if (apart.Length > 0) why.Add(apart);
            foreach (int arm in without.OrderBy(a => a)) why.Add($"arm {arm + 1}'s road carries no {supplement} through the junction");
            string fall = "-";
            if (gravity && links.Count > 0)
            {
                bool falls = JunctionGridChecks.Falls(links, Millimetres(centre), out string fallWhy);
                fall = falls ? "ok" : "no";
                if (!falls) why.Add(fallWhy);
            }

            return (report.Parts + without.Count, fall, string.Join("; ", why));
        }

        /// <summary>The road junction at a cell's centre with the most roads at it, or Entity.Null.</summary>
        static Entity CentreNode(EntityManager em, float3 centre)
        {
            Entity best = Entity.Null;
            int most = -1;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (math.distance(em.GetComponentData<RoadNode>(e).Position.xz, centre.xz) >= 1f || !em.HasBuffer<NodeSegment>(e)) continue;
                int arms = em.GetBuffer<NodeSegment>(e, true).Length;
                if (arms > most)
                {
                    most = arms;
                    best = e;
                }
            }

            return best;
        }

        /// <summary>The arm whose heading (degrees, x = cos, z = sin) is nearest <paramref name="heading"/>.</summary>
        static int NearestArm(float[] headings, float heading)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int k = 0; k < headings.Length; k++)
            {
                float d = math.abs(((heading - headings[k]) % 360f + 540f) % 360f - 180f);
                if (d < least)
                {
                    least = d;
                    best = k;
                }
            }

            return best;
        }

        /// <summary>Every end of an oil pipeline with the number of segments at it, for the oil cells' node arms.</summary>
        static List<(float3, int)> OilEnds()
        {
            var count = new Dictionary<MapPoint, int>();
            foreach (PipelineSegment s in OilPipelineSession.Current.Segments)
            {
                count.TryGetValue(s.A, out int a);
                count[s.A] = a + 1;
                count.TryGetValue(s.B, out int b);
                count[s.B] = b + 1;
            }

            return count.Select(p => (new float3(p.Key.X, 0f, p.Key.Z), p.Value)).ToList();
        }

        /// <summary>
        /// Where lanes end at a junction of two or more arms with no turn leaving them (the audit's lane-no-exit),
        /// with how many: a railway or road built from every arm but not joined across the node (#1154).
        /// </summary>
        static List<(float3, int)> UnjoinedLaneEnds(EntityManager em)
        {
            var list = new List<(float3, int)>();
            LaneNetwork network = OpenSquare.Simulation.Roads.LaneNetworkSystem.Rebuild(em)?.Network;
            if (network == null) return list;
            var count = new int[network.Junctions.Length];
            foreach (NetLane lane in network.Lanes)
            {
                bool traffic = lane.Type == LaneType.Driving || lane.Type == LaneType.Bus || lane.Type == LaneType.LightRail || lane.Type == LaneType.Rail;
                if (!traffic || (lane.Allowed & ~VehicleMask.Pedestrian) == 0 || lane.TurnCount != 0) continue;
                bool twoWay = LaneNetworkBuilder.IsTwoWayTrack(lane);
                if (lane.Direction == LaneDirection.Both && !twoWay) continue;
                if (lane.ToJunction >= 0 && lane.ToJunction < count.Length && network.Junctions[lane.ToJunction].ArmCount >= 2) count[lane.ToJunction]++;
                if (twoWay && lane.FromJunction >= 0 && lane.FromJunction < count.Length && network.Junctions[lane.FromJunction].ArmCount >= 2) count[lane.FromJunction]++;
            }

            for (int j = 0; j < count.Length; j++)
            {
                if (count[j] > 0) list.Add((network.Junctions[j].Position, count[j]));
            }

            return list;
        }

        /// <summary>
        /// Every road sampled every <see cref="StreetLightMap.SampleMetres"/> metres, and whether its street lamps light it
        /// there (#1146): lamps the whole way, or an automatic road's lit stretches; railways are left out.
        /// </summary>
        static List<(float3, bool)> LampSamples(EntityManager em)
        {
            var list = new List<(float3, bool)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadCrossSectionInfo>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (section.Lanes.Count == 0 || section.Network != TrackNetwork.Road) continue;
                RoadSegment road = em.GetComponentData<RoadSegment>(e);
                IReadOnlyList<LampCoverage.LitSpan> spans = section.LampsAuto ? OpenSquare.Simulation.Roads.StreetLighting.LitSpans(em, e) : null;
                int pieces = math.max(1, (int)math.ceil(road.Length / StreetLightMap.SampleMetres));
                for (int p = 0; p < pieces; p++)
                {
                    float t = (p + 0.5f) / pieces;
                    list.Add((road.Curve.Position(t), section.Lit && LampCoverage.Covers(spans, t)));
                }
            }

            return list;
        }

        static List<(float3, int)> Nodes(EntityManager em)
        {
            var list = new List<(float3, int)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                int arms = em.HasBuffer<NodeSegment>(e) ? em.GetBuffer<NodeSegment>(e, true).Length : 0;
                list.Add((em.GetComponentData<RoadNode>(e).Position, arms));
            }

            return list;
        }

        /// <summary>Every utility point with the number of lines at it, for the line cells.</summary>
        static List<(float3, int)> UtilityPoints(EntityManager em)
        {
            var count = new Dictionary<Entity, int>();
            using (EntityQuery lines = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>()))
            using (NativeArray<UtilityLine> all = lines.ToComponentDataArray<UtilityLine>(Allocator.Temp))
            {
                foreach (UtilityLine l in all)
                {
                    count.TryGetValue(l.A, out int a);
                    count[l.A] = a + 1;
                    count.TryGetValue(l.B, out int b);
                    count[l.B] = b + 1;
                }
            }

            var list = new List<(float3, int)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityPoint>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                count.TryGetValue(e, out int n);
                list.Add((em.GetComponentData<UtilityPoint>(e).Position, n));
            }

            return list;
        }

        /// <summary>Highest less lowest ground over the cell's arms' reach: zero on a truly flat map.</summary>
        static float GroundRange(float2 centre)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = -4; i <= 4; i++)
            {
                for (int j = -4; j <= 4; j++)
                {
                    float h = MapSession.GroundHeight(centre.x + i * ArmLength / 4f, centre.y + j * ArmLength / 4f);
                    lo = math.min(lo, h);
                    hi = math.max(hi, h);
                }
            }

            return hi - lo;
        }

        static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        // ---------- Pictures ----------

        IEnumerator Pictures(List<Cell> cells)
        {
            var camera = FindAnyObjectByType<RtsCameraController>();
            if (camera == null || (Application.isBatchMode && !OffscreenShots.Active))
            {
                Debug.LogWarning(LogPrefix + "no camera or no graphics: no pictures");
                yield break;
            }

            string folder = Path.Combine(m_Folder, "shots");
            Directory.CreateDirectory(folder);
            bool photo = NetworkAudit.OpenPhotoMode(ShotHour);
            List<(VisualElement root, StyleEnum<DisplayStyle> display)> hidden = NetworkAudit.HideInterface();
            camera.Scripted = true;
            try
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    Cell cell = cells[i];
                    // A bridge's whole length shows from above: further up the longer it is.
                    camera.Pose(View(cell, math.max(TopDistance, cell.Reach * 1.3f), TopPitch, 0f));
                    yield return Picture(Path.Combine(folder, cell.Name + "-top.png"), i == 0 ? 5f : 0.6f);

                    // From low down, looking into the widest gap's opposite: the arms come towards the camera.
                    camera.Pose(View(cell, LowDistance, LowPitch, LowYaw(cell)));
                    yield return Picture(Path.Combine(folder, cell.Name + "-low.png"), 0.6f);

                    camera.Pose(View(cell, NearDistance, NearPitch, LowYaw(cell)));
                    yield return Picture(Path.Combine(folder, cell.Name + "-near.png"), 0.6f);

                    if (cell.Buried)
                    {
                        // What lies under the ground: the same close view, the ground made see-through.
                        UndergroundView.SetMode(UndergroundViewMode.XRay);
                        try
                        {
                            yield return Picture(Path.Combine(folder, cell.Name + "-xray.png"), 0.8f);
                        }
                        finally
                        {
                            UndergroundView.SetMode(UndergroundViewMode.Off);
                        }
                    }
                    if (cell.Gap != null)
                    {
                        // From down the valley or river, low: the piers, arches, towers and cables against the sky.
                        float far = math.max(LowDistance, math.min(cell.Reach, cell.Gap.Width * 1.5f + 60f));
                        camera.Pose(View(cell, far, SidePitch, YawFrom(cell.Gaps[0])));
                        yield return Picture(Path.Combine(folder, cell.Name + "-side.png"), 0.6f);
                    }

                    // Each tunnel mouth or viaduct end from outside, looking along its arm towards the centre.
                    for (int m = 0; m < cell.Mouths.Count; m++)
                    {
                        (float3 at, float heading, string name) = cell.Mouths[m];
                        camera.Pose(new CameraView
                        {
                            Focus = at, Yaw = YawFrom(heading), Distance = MouthDistance,
                            Tilt = MouthPitch - RtsCameraMath.AutoPitch(MouthDistance),
                        });
                        yield return Picture(Path.Combine(folder, cell.Name + $"-{name}{m + 1}.png"), 0.6f);

                        // And as one standing before it sees it (#1763).
                        if (cell.Tunnel == null || name != "mouth") continue;
                        camera.Pose(EyeView(at, heading));
                        yield return Picture(Path.Combine(folder, cell.Name + $"-{name}{m + 1}-eye.png"), 0.6f);
                    }

                    // Out of the tunnel's first entrance, from inside.
                    if (cell.Tunnel != null && cell.Tunnel.Mouths.Count > 0)
                    {
                        if (OutView(cell.Tunnel.Mouths[0].At, out CameraView outwards))
                        {
                            camera.Pose(outwards);
                            yield return Picture(Path.Combine(folder, cell.Name + "-inside.png"), 1.5f);
                        }
                        else Debug.LogWarning(LogPrefix + $"{cell.Name}: no bore opens at its first entrance: no picture from inside");
                    }

                    if (i % 100 == 99) Debug.Log(LogPrefix + $"pictured {i + 1} of {cells.Count} cells");
                }
            }
            finally
            {
                camera.Scripted = false;
                if (photo) PhotoMode.Instance.SetOpen(false);
                foreach ((VisualElement root, StyleEnum<DisplayStyle> display) in hidden) root.style.display = display;
            }
        }

        static CameraView View(Cell cell, float distance, float pitch, float yaw) => new CameraView
        {
            Focus = cell.Centre, Yaw = yaw, Distance = distance, Tilt = pitch - RtsCameraMath.AutoPitch(distance),
        };

        /// <summary>A yaw that looks across the junction from the middle of its widest gap.</summary>
        static float LowYaw(Cell cell)
        {
            float heading = 0f, best = 0f;
            int widest = -1;
            for (int k = 0; k < cell.Arms; k++)
            {
                if (widest < 0 || cell.Gaps[k] > cell.Gaps[widest])
                {
                    widest = k;
                    best = heading + cell.Gaps[k] * 0.5f;
                }

                heading += cell.Gaps[k];
            }

            return YawFrom(best);
        }

        /// <summary>The yaw of a camera standing out along <paramref name="heading"/> (x = cos, z = sin) and looking back at the node; Unity's yaw 0 looks along +z.</summary>
        static float YawFrom(float heading)
        {
            float h = math.radians(heading);
            return math.degrees(math.atan2(-math.cos(h), -math.sin(h)));
        }

        static IEnumerator Picture(string path, float settle)
        {
            yield return new WaitForSecondsRealtime(settle);
            for (int f = 0; f < 2; f++) yield return null;
            // The ground as it is, not the coarse pieces that stand in for it while it is built: those lie lower beside a cutting.
            yield return NetworkAudit.GroundDrawn(path);
            for (int f = 0; f < 3; f++) yield return null;
            if (OffscreenShots.Active)
            {
                string why = null;
                yield return OffscreenShots.TakePicture(path, (ok, detail) => why = ok ? null : detail);
                if (why != null) Debug.LogWarning(LogPrefix + $"no picture {path}: {why}");
                yield break;
            }

            while (Screenshots.Busy) yield return null;
            if (!Screenshots.Take(false, path))
            {
                Debug.LogWarning(LogPrefix + $"no picture {path}");
                yield break;
            }

            yield return null;
            while (Screenshots.Busy) yield return null;
        }
    }
}
