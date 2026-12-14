using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Debugging;
using OpenSquare.Presentation.Underground;
using OpenSquare.Simulation;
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
    /// wires). Shorthands: <c>all</c> (the built-in roads), <c>rail</c> (every rail preset), <c>lines</c> (every utility
    /// line type), <c>supplements@&lt;road&gt;</c> (every supplement on that road).
    /// </summary>
    public sealed class JunctionGrid : MonoBehaviour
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
            public readonly List<Arm> Commands = new List<Arm>();

            /// <summary>Whether anything of it lies under the ground: it gets a picture in the x-ray view too.</summary>
            public bool Buried;
            public int Arms => Gaps.Length;
            public string Name => string.Format(CultureInfo.InvariantCulture, "{0:0000}-{1}-{2}", Index, ShortKind(Kind), string.Join("_", Gaps));
        }

        /// <summary>One arm as queued: a road or rail piece, or a utility line.</summary>
        sealed class Arm
        {
            public BuildRoadCommand Road;
            public BuildUtilityLineCommand Line;
            public int Made => Road != null ? Road.SegmentsCreated : Line.Built != Entity.Null ? 1 : 0;
            public string Reason => Road != null ? Road.Reason : Line.Reason;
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
            if (code == 0) GameFlow.Quit();
            else Application.Quit(code);
        }

        static int Number(string flag, int otherwise) =>
            int.TryParse(DevCommandLine.Value(flag), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : otherwise;

        // ---------- The plan ----------

        List<Cell> Plan()
        {
            int arms = math.clamp(Number("-osjunctionarms", 2), 2, 8);
            int step = math.clamp(Number("-osjunctionstep", 5), 1, 90);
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

            List<string> kinds = Kinds();
            List<int[]> shapes = Shapes(arms, step);
            Debug.Log(LogPrefix + $"{arms} arms, {step}° steps: {shapes.Count} shapes × {kinds.Count} kinds = {shapes.Count * kinds.Count} cells");

            MapDefinition map = MapSession.Current.Definition;
            // Each kind's shapes wrap onto rows of so many cells (-osjunctioncolumns): 432 shapes of 3 arms in one row would run 130 km.
            int columns = math.clamp(Number("-osjunctioncolumns", 36), 1, shapes.Count);
            int rowsPerKind = (shapes.Count + columns - 1) / columns;
            float width = columns * CellSpacing, length = kinds.Count * rowsPerKind * CellSpacing;
            if (width > map.Width - CellSpacing || length > map.Length - CellSpacing)
            {
                Debug.LogError(LogPrefix + string.Format(CultureInfo.InvariantCulture,
                    "the grid needs {0:0} × {1:0} m and the map is {2:0} × {3:0} m: make it bigger (-osnewmap) or ask fewer kinds",
                    width + CellSpacing, length + CellSpacing, map.Width, map.Length));
                return null;
            }

            float2 origin = (map.Min + map.Max) * 0.5f - new float2(width, length) * 0.5f + CellSpacing * 0.5f;
            var cells = new List<Cell>();
            for (int k = 0; k < kinds.Count; k++)
            {
                for (int i = 0; i < shapes.Count; i++)
                {
                    int r = k * rowsPerKind + i / columns, c = i % columns;
                    float2 xz = origin + new float2(c, r) * CellSpacing;
                    cells.Add(new Cell
                    {
                        Index = cells.Count, Row = r, Column = c, Kind = kinds[k], Gaps = shapes[i],
                        Centre = new float3(xz.x, MapSession.GroundHeight(xz.x, xz.y), xz.y),
                    });
                }
            }

            return cells;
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
                if (part == "all") kinds.AddRange(RoadPresets.Ids.Where(id => id.StartsWith("core.", StringComparison.Ordinal)));
                else if (part == "rail") kinds.AddRange(RailPresets.Ids);
                else if (part == "lines") kinds.AddRange(UtilityCatalog.Lines.Select(l => "line:" + l.Id));
                else if (part.StartsWith("supplements@", StringComparison.Ordinal))
                {
                    string road = Full(part.Substring("supplements@".Length));
                    foreach (RoadSupplement supplement in (RoadSupplement[])Enum.GetValues(typeof(RoadSupplement))) kinds.Add(road + "+" + supplement);
                }
                else kinds.Add(part.StartsWith("line:", StringComparison.Ordinal) ? part : Full(part));
            }

            return kinds;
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

        static string ShortKind(string id) => (id.StartsWith("core.", StringComparison.Ordinal) ? id.Substring(5) : id).Replace(':', '_').Replace('+', '_');

        /// <summary>A road or rail kind with its supplements on, or null when the kind or a supplement is not known.</summary>
        static CrossSection Section(string kind, out bool buried)
        {
            buried = false;
            string[] parts = kind.Split('+');
            CrossSection section = RoadPresets.Get(parts[0]);
            for (int i = 1; section != null && i < parts.Length; i++)
            {
                if (!Enum.TryParse(parts[i], out RoadSupplement supplement)) return null;
                section = RoadSupplements.Apply(section, supplement, true);
                buried |= supplement <= RoadSupplement.DistrictHeating || supplement == RoadSupplement.Telephone || supplement == RoadSupplement.CableTv;
            }

            return section;
        }

        // ---------- Building ----------

        IEnumerator Build(List<Cell> cells)
        {
            GameSpeed.Paused = false;
            var context = TerraformContext.ScenarioEditor;
            foreach (Cell cell in cells)
            {
                LineType line = cell.Kind.StartsWith("line:", StringComparison.Ordinal) ? UtilityCatalog.Line(cell.Kind.Substring(5)) : null;
                CrossSection section = null;
                if (line != null) cell.Buried = !line.Overhead;
                else section = Section(cell.Kind, out cell.Buried);
                if (section == null && line == null)
                {
                    Debug.LogWarning(LogPrefix + "no road, rail or line kind " + cell.Kind);
                    continue;
                }

                float heading = 0f;
                for (int k = 0; k < cell.Arms; k++)
                {
                    float a = math.radians(heading);
                    float3 end = cell.Centre + new float3(math.cos(a), 0f, math.sin(a)) * ArmLength;
                    end.y = MapSession.GroundHeight(end.x, end.z);
                    // Every other arm drawn towards the node: a one-way street's arms then lead in and out, not all away.
                    Bezier3 curve = k % 2 == 0 ? Bezier3.Line(cell.Centre, end) : Bezier3.Line(end, cell.Centre);
                    var arm = new Arm();
                    if (line != null) arm.Line = new BuildUtilityLineCommand(line.Id, curve.A, curve.D, true);
                    else arm.Road = new BuildRoadCommand(curve, context, section);
                    cell.Commands.Add(arm);

                    // As the rules: a player needs the central government's leave for state roads (motorways,
                    // expressways, trunk roads) and the state's grid, and the test is of the junctions, not of the permissions.
                    CommandQueue.EnqueueFromRules(line != null ? arm.Line : arm.Road);
                    heading += cell.Gaps[k];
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
        }

        // ---------- The list ----------

        void WriteCells(List<Cell> cells)
        {
            EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
            List<(float3 position, int arms)> nodes = Nodes(em);
            nodes.AddRange(UtilityPoints(em));
            var text = new StringBuilder();
            text.AppendLine("cell\trow\tcolumn\tkind\tarms\tgaps\tx\tz\tground_range\tbuilt\tsegments_made\tnode_arms\tnodes_near\trefused");
            int refusedCells = 0, wrongNodes = 0;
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

                if (nodeArms != cell.Arms) wrongNodes++;
                text.AppendLine(string.Join("\t", cell.Name, cell.Row, cell.Column, cell.Kind, cell.Arms, string.Join(" ", cell.Gaps),
                    F(cell.Centre.x), F(cell.Centre.z), F(GroundRange(cell.Centre.xz)), built, made, nodeArms, near, refused));
            }

            File.WriteAllText(Path.Combine(m_Folder, "cells.tsv"), text.ToString());
            Debug.Log(LogPrefix + $"cells.tsv: {cells.Count} cells, {refusedCells} with an arm refused, {wrongNodes} whose centre node does not have its arms");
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
                    camera.Pose(View(cell, TopDistance, TopPitch, 0f));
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

            // The camera stands out along that heading (x = cos, z = sin) and looks back at the node; Unity's yaw 0 looks along +z.
            float h = math.radians(best);
            return math.degrees(math.atan2(-math.cos(h), -math.sin(h)));
        }

        static IEnumerator Picture(string path, float settle)
        {
            yield return new WaitForSecondsRealtime(settle);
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
