using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The lines overlay: every transit line (bus, trolleybus, tram, train)
    /// drawn over the city in its colour along the streets and track its
    /// vehicles take, with a disc at each stop; and the monorails, ferries,
    /// cable cars, funiculars and helicopter shuttles (issue #829), each along
    /// its beam, route, rope, track or straight between its pads, with a
    /// square at each station, pier or pad; and the fare zones' rings in
    /// force (#567), whose numbers the HUD writes in each zone (<see cref="ZoneLabels"/>). The HUD puts a pictogram over
    /// each stop and picks a line by clicking near it (<see cref="Pick"/>).
    /// Lines sharing a street are drawn side by side (#674). With
    /// <see cref="Ridership"/> on, each bus, tram and rail line is drawn leg by
    /// leg as wide as its riders a day, from its own colour through amber
    /// (vehicles over comfort load) to red (riders left behind).
    /// Reads the simulation only; paths are planned again when the lines or
    /// the roads change, the figures when the lens opens and as they change.
    /// </summary>
    public sealed class LineMapView : MonoBehaviour
    {
        /// <summary>Whether the overlay is on.</summary>
        public static bool Shown { get; set; }

        /// <summary>Whether the lines are drawn by their riders a day, leg by leg (#674): the lens's Ridership row.</summary>
        public static bool Ridership { get; set; }

        /// <summary>One leg of a line as drawn (#674): the stops it runs between (1 the line's first, 0 unknown), its path on the ground, and its figures.</summary>
        public sealed class DrawnLeg
        {
            public int FromStop;
            public int ToStop;
            public readonly List<(float x, float z)> Ground = new List<(float x, float z)>();

            /// <summary>Its figures for the day shown; default (no riders) before any are counted.</summary>
            public LegRidership Figures;
        }

        /// <summary>A line as drawn.</summary>
        public sealed class DrawnLine
        {
            public int Number;
            public int Colour;
            public TransitMode Mode;

            /// <summary>Which kind of line it is: <see cref="NamedLineKind.Transit"/> for bus, tram and rail lines, which have road or rail routes.</summary>
            public NamedLineKind Kind;

            /// <summary>The name the player gave it (issue #721), empty for none.</summary>
            public string Name = string.Empty;
            public readonly List<float3> Path = new List<float3>();
            public readonly List<(float x, float z)> Ground = new List<(float x, float z)>();
            public readonly List<float3> Stops = new List<float3>();

            /// <summary>The stops across the street it calls at the other way (#1321), and the number of the player's stop each goes with (0 for an imported line's own).</summary>
            public readonly List<(float3 at, int number)> Across = new List<(float3, int)>();

            /// <summary>A running bus, tram or rail line's legs, in round order (#674); empty for others and lines not running.</summary>
            public readonly List<DrawnLeg> Legs = new List<DrawnLeg>();

            /// <summary>Where in <see cref="Path"/> each leg starts.</summary>
            public readonly List<int> LegStarts = new List<int>();

            /// <summary>The key of the stops its legs run between (<see cref="BusService.LegLayoutOf"/>).</summary>
            public int Layout;

            /// <summary>Its figures are today's so far, not yesterday's: its stops changed since (or it is new), so it is counting since the change.</summary>
            public bool CountingSinceChange;

            /// <summary>Whether any leg has figures.</summary>
            public bool HasFigures;
        }

        static readonly List<DrawnLine> s_Lines = new List<DrawnLine>();

        /// <summary>The busiest leg on the map, riders a day, that the widest ribbon stands for (#674); 0 for none.</summary>
        public static long BusiestLeg { get; private set; }

        /// <summary>The lines drawn now, by number (empty while the overlay is off).</summary>
        public static IReadOnlyList<DrawnLine> Lines => s_Lines;

        static readonly List<(float3 at, int zone)> s_ZoneLabels = new List<(float3, int)>();

        /// <summary>Where the fare zones' numbers go on the map (#567), while the overlay is on and the fares have zones.</summary>
        public static IReadOnlyList<(float3 at, int zone)> ZoneLabels => s_ZoneLabels;

        const float RibbonHeight = 1.5f, HalfWidth = 2.2f, StopRadius = 4.5f, ZoneHalfWidth = 3f;

        /// <summary>Half widths of the ridership map's legs (#674): a leg nobody rode, and the busiest on the map.</summary>
        const float ThinnestHalfWidth = 1f, WidestHalfWidth = 9f;

        /// <summary>Real seconds between redrawing figures that are still counting (today's).</summary>
        const float FiguresRefreshSeconds = 30f;

        bool m_DrawnRidership;
        int m_FiguresDay = int.MinValue;
        float m_FiguresAt;

        Mesh m_Mesh;
        uint m_Version = uint.MaxValue;
        (uint monorails, uint ferries, uint ropeways, uint funiculars, uint helicopters, uint seaplanes, uint bases) m_OtherVersions;
        uint m_Terrain = uint.MaxValue;
        FareZones m_Zones;
        readonly List<BusService.Line> m_Running = new List<BusService.Line>();
        Material[] m_Materials;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Shown = false;
            Ridership = false;
            BusiestLeg = 0;
            s_Lines.Clear();
            s_ZoneLabels.Clear();
        }

        void Awake()
        {
            m_Mesh = new Mesh { name = "Transit lines" };
            m_Mesh.MarkDynamic();
        }

        void OnDestroy()
        {
            if (m_Mesh != null) Destroy(m_Mesh);
            s_Lines.Clear();
        }

        /// <summary>The number of the bus, tram or rail line drawn nearest a point on the ground, within reach; 0 for none.</summary>
        public static int Pick(float3 ground, float reach = 12f)
        {
            var candidates = new List<(int, IReadOnlyList<(float x, float z)>)>(s_Lines.Count);
            foreach (DrawnLine line in s_Lines)
            {
                if (line.Kind == NamedLineKind.Transit) candidates.Add((line.Number, line.Ground));
            }

            return LinePicking.Nearest(candidates, ground.x, ground.z, reach);
        }

        /// <summary>The line of any kind drawn nearest a point on the ground, within reach (issue #829); false for none.</summary>
        public static bool Pick(float3 ground, out NamedLineKind kind, out int number, float reach = 12f)
        {
            var candidates = new List<(NamedLineKind, int, IReadOnlyList<(float x, float z)>)>(s_Lines.Count);
            foreach (DrawnLine line in s_Lines) candidates.Add((line.Kind, line.Number, line.Ground));
            return LineMapShapes.Nearest(candidates, ground.x, ground.z, reach, out kind, out number);
        }

        /// <summary>
        /// The leg of a bus, tram or rail line drawn nearest a point on the ground, within reach
        /// (the ridership map's mouse-over, #674); false for none. Ties go to the lower line number.
        /// </summary>
        public static bool PickLeg(float3 ground, out DrawnLine line, out DrawnLeg leg, float reach = 12f)
        {
            line = null;
            leg = null;
            float best = reach;
            foreach (DrawnLine l in s_Lines)
            {
                if (l.Kind != NamedLineKind.Transit) continue;
                foreach (DrawnLeg g in l.Legs)
                {
                    float d = LinePicking.DistanceToPath(ground.x, ground.z, g.Ground);
                    if (d < best || (d == best && line != null && l.Number < line.Number))
                    {
                        best = d;
                        line = l;
                        leg = g;
                    }
                }
            }

            return leg != null;
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!Shown || world == null || !world.IsCreated)
            {
                if (s_Lines.Count > 0) s_Lines.Clear();
                s_ZoneLabels.Clear();
                m_Version = uint.MaxValue;
                return;
            }

            EntityManager em = world.EntityManager;
            BusService service = TransportSystem.Of(world)?.Buses;
            uint version = TransportEditor.Version(em);
            FareZones zones = ZonesInForce(em);
            HeliShuttleSystem helicopters = HeliShuttleSystem.Of(world);
            SeaplaneSystem seaplanes = SeaplaneSystem.Of(world);
            var others = (MonorailEditor.Version(em), FerryEditor.Version(em), RopewayEditor.Version(em), FunicularLines.Version, helicopters?.Lines.Version ?? 0u,
                seaplanes?.Lines.Version ?? 0u, seaplanes?.Book.Revision ?? 0u);
            // The ribbons and the zones' outlines lie on the ground: drawn again when disasters or terraforming move it (#838).
            uint terrain = MapSession.Current?.DeltaRevision ?? 0;
            if (version != m_Version || Changed(service) || !SameZones(zones, m_Zones) || !others.Equals(m_OtherVersions) || terrain != m_Terrain)
            {
                m_Version = version;
                m_Terrain = terrain;
                m_OtherVersions = others;
                m_Zones = zones?.Clone();
                Rebuild(em, service);
            }
            else if (FiguresDue(service))
            {
                // The lens opened or closed, a new day, or today's figures moved on: the same paths, new widths and colours.
                ReadFigures(service);
                BuildMesh();
            }

            if (m_Materials == null)
            {
                return;
            }

            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (m_Materials[i] != null && i < m_Mesh.subMeshCount && m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>The fare zones in force (the player's over the ruleset's, <see cref="FareState"/>), or null for one zone.</summary>
        static FareZones ZonesInForce(EntityManager em)
        {
            FareRules rules = TransitRules.Current?.Fares;
            FareZones zones = rules == null ? null : FareState.Effective(em, rules)?.Zones;
            return zones != null && zones.Rings.Count > 0 ? zones : null;
        }

        static bool SameZones(FareZones a, FareZones b)
        {
            if (a == null || b == null) return a == b;
            if (a.CentreX != b.CentreX || a.CentreZ != b.CentreZ || a.Rings.Count != b.Rings.Count) return false;
            for (int i = 0; i < a.Rings.Count; i++)
            {
                if (a.Rings[i] != b.Rings[i]) return false;
            }

            return true;
        }

        /// <summary>Whether the service rebuilt its lines (after a road change) since they were drawn.</summary>
        bool Changed(BusService service)
        {
            IReadOnlyList<BusService.Line> now = service?.Lines;
            int count = now?.Count ?? 0;
            if (count != m_Running.Count) return true;
            for (int i = 0; i < count; i++)
            {
                if (!ReferenceEquals(now[i], m_Running[i])) return true;
            }

            return false;
        }

        /// <summary>Whether the ridership figures should be read and drawn again.</summary>
        bool FiguresDue(BusService service)
        {
            if (Ridership != m_DrawnRidership)
            {
                return true;
            }

            if (!Ridership || service == null)
            {
                return false;
            }

            if (service.Book.Day != m_FiguresDay)
            {
                return true;
            }

            if (Time.unscaledTime - m_FiguresAt < FiguresRefreshSeconds)
            {
                return false;
            }

            foreach (DrawnLine line in s_Lines)
            {
                if (line.CountingSinceChange) return true;
            }

            m_FiguresAt = Time.unscaledTime;
            return false;
        }

        /// <summary>
        /// Each running line's legs' figures (#674): yesterday's, when they were counted over the
        /// stops it has now; else today's so far (counting since the change).
        /// </summary>
        void ReadFigures(BusService service)
        {
            m_DrawnRidership = Ridership;
            m_FiguresDay = service?.Book.Day ?? int.MinValue;
            m_FiguresAt = Time.unscaledTime;
            long busiest = 0;
            foreach (DrawnLine line in s_Lines)
            {
                line.HasFigures = false;
                line.CountingSinceChange = false;
                if (line.Legs.Count == 0 || service == null)
                {
                    continue;
                }

                TransitStatsBook book = service.Book;
                LegRidership[] legs = book.Yesterday.TryGetValue(line.Number, out LineDayStats y) ? Core.Transit.Ridership.Legs(y, line.Layout, book.TripsPerRider) : null;
                if (legs == null)
                {
                    legs = book.Today.TryGetValue(line.Number, out LineDayStats t) ? Core.Transit.Ridership.Legs(t, line.Layout, book.TripsPerRider) : null;
                    line.CountingSinceChange = true;
                }

                for (int k = 0; k < line.Legs.Count; k++)
                {
                    line.Legs[k].Figures = legs != null && k < legs.Length ? legs[k] : default;
                    busiest = System.Math.Max(busiest, line.Legs[k].Figures.Riders);
                }

                line.HasFigures = legs != null;
            }

            BusiestLeg = busiest;
        }

        void Rebuild(EntityManager em, BusService service)
        {
            s_Lines.Clear();
            m_Running.Clear();
            if (service != null) m_Running.AddRange(service.Lines);

            List<(Entity e, BusLine line)> lines = TransportEditor.Lines(em);
            lines.Sort((a, b) => a.line.Number.CompareTo(b.line.Number));
            foreach ((Entity e, BusLine line) in lines)
            {
                var drawn = new DrawnLine { Number = line.Number, Colour = line.ColourRgb, Mode = line.Mode, Name = TransitLineNames.Get(em, e) };
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
                {
                    if (em.Exists(s.Stop) && em.HasComponent<TransportFacility>(s.Stop))
                    {
                        drawn.Stops.Add(em.GetComponentData<TransportFacility>(s.Stop).Position);
                    }
                    else if (OpenSquare.Simulation.Stations.LinePlatforms.PositionOf(em, s.Stop, out float3 station))
                    {
                        drawn.Stops.Add(station); // a drawn station (#1392)
                    }
                }

                BusService.Line running = service?.LineByNumber(line.Number);
                if (running != null && running.Round.Count > 0)
                {
                    drawn.Path.AddRange(service.RoutePath(running, drawn.LegStarts));
                    AddAcross(drawn, running);
                    AddLegs(drawn, running);
                }
                else
                {
                    // Not running (yet): straight from stop to stop, round the loop or there and back.
                    drawn.Path.AddRange(drawn.Stops);
                    if (line.Shape == (byte)LineShape.Loop && drawn.Stops.Count > 2) drawn.Path.Add(drawn.Stops[0]);
                }

                foreach (float3 p in drawn.Path) drawn.Ground.Add((p.x, p.z));
                s_Lines.Add(drawn);
            }

            AddOtherKinds(em);
            ReadFigures(service);
            BuildMesh();
        }

        /// <summary>The stops a running line calls at besides those it was given (#1321): across the street, on its way back.</summary>
        static void AddAcross(DrawnLine drawn, BusService.Line running)
        {
            if (running.Named == null) return;
            var done = new HashSet<long>(running.Named);
            void Add(BusService.Point p, int number)
            {
                if (done.Add(p.Key)) drawn.Across.Add((new float3(p.Position.x, p.DeckHeight ?? MapSession.GroundHeight(p.Position.x, p.Position.y), p.Position.y), number));
            }

            for (int i = 0; i < running.Named.Length; i++)
            {
                if (running.OtherStop(i) is BusService.Point other) Add(other, i + 1);
            }

            foreach (BusService.Point p in running.Round) Add(p, 0);
        }

        /// <summary>A running line's legs (#674): the stops each runs between, by where they stand, and its stretch of the path.</summary>
        static void AddLegs(DrawnLine drawn, BusService.Line running)
        {
            drawn.Layout = BusService.LegLayoutOf(running);
            int n = running.Round.Count;
            if (drawn.LegStarts.Count != n)
            {
                drawn.LegStarts.Clear();
                return;
            }

            for (int i = 0; i < n; i++)
            {
                var leg = new DrawnLeg { FromStop = StopNumber(drawn, running.Round[i].Position), ToStop = StopNumber(drawn, running.Round[(i + 1) % n].Position) };
                int end = i + 1 < n ? drawn.LegStarts[i + 1] : drawn.Path.Count;
                for (int k = drawn.LegStarts[i]; k < end; k++) leg.Ground.Add((drawn.Path[k].x, drawn.Path[k].z));
                drawn.Legs.Add(leg);
            }
        }

        /// <summary>The number of the line's stop standing at a place (1 its first), 0 for none within a few metres.</summary>
        static int StopNumber(DrawnLine drawn, float2 at)
        {
            for (int i = 0; i < drawn.Stops.Count; i++)
            {
                if (math.distancesq(drawn.Stops[i].xz, at) < 9f) return i + 1;
            }

            foreach ((float3 across, int number) in drawn.Across)
            {
                if (math.distancesq(across.xz, at) < 9f) return number;
            }

            return 0;
        }

        void BuildMesh()
        {
            // Bucket 0: the white rim of each stop; then each line's colour; then each line's colour
            // half way to amber, then amber, amber half way to red, and red, shared (the ridership map, #674);
            // last, the fare zones' rings (#567).
            int count = s_Lines.Count;
            int amberBucket = 1 + 2 * count;
            int zoneBucket = amberBucket + 3;
            var builder = new UtilityMeshBuilder(zoneBucket + 1);
            m_Materials = new Material[zoneBucket + 1];
            m_Materials[0] = CityMaterials.Unlit(Color.white);
            m_Materials[zoneBucket] = CityMaterials.Unlit(new Color(0.35f, 0.35f, 0.4f));
            int amber = ToHex(ColourPalettes.Tone(UiTone.Warn)), red = ToHex(ColourPalettes.Tone(UiTone.Bad));
            bool ridership = Ridership;
            if (ridership)
            {
                for (int step = 2; step < Core.Transit.Ridership.Steps; step++)
                {
                    m_Materials[amberBucket + step - 2] = CityMaterials.Unlit(ViewColours.Of(Rgb.Hex(Core.Transit.Ridership.Colour(0, step, amber, red))));
                }
            }

            List<(float dx, float dz)[]> across = SideBySide(ridership);
            s_ZoneLabels.Clear();
            if (m_Zones != null)
            {
                for (int ring = 0; ring < m_Zones.Rings.Count; ring++)
                {
                    List<(float x, float z)> outline = m_Zones.Outline(ring);
                    for (int k = 0; k + 1 < outline.Count; k++)
                    {
                        var a = new float3(outline[k].x, MapSession.GroundHeight(outline[k].x, outline[k].z), outline[k].z);
                        var b = new float3(outline[k + 1].x, MapSession.GroundHeight(outline[k + 1].x, outline[k + 1].z), outline[k + 1].z);
                        builder.AddRibbon(zoneBucket, a, b, ZoneHalfWidth, RibbonHeight - 0.2f);
                    }
                }

                foreach ((float x, float z, int zone) in m_Zones.LabelPoints())
                {
                    s_ZoneLabels.Add((new float3(x, MapSession.GroundHeight(x, z), z), zone));
                }
            }

            for (int i = 0; i < s_Lines.Count; i++)
            {
                DrawnLine line = s_Lines[i];
                (float r, float g, float b) = LineColours.Rgb(line.Colour);
                m_Materials[1 + i] = CityMaterials.Unlit(new Color(r, g, b));
                if (ridership)
                {
                    m_Materials[1 + count + i] = CityMaterials.Unlit(ViewColours.Of(Rgb.Hex(Core.Transit.Ridership.Colour(line.Colour, 1, amber, red))));
                }

                // A little higher for each line, so lines sharing a street do not flicker.
                float lift = RibbonHeight + 0.03f * i;
                if (line.Kind != NamedLineKind.Transit)
                {
                    // A line with no street under it: along its own heights (the water, the rope, the beam), a square at each station.
                    for (int k = 0; k + 1 < line.Path.Count; k++)
                    {
                        builder.AddSpan(1 + i, line.Path[k] + new float3(0f, lift, 0f), line.Path[k + 1] + new float3(0f, lift, 0f), HalfWidth, false);
                    }

                    foreach (float3 stop in line.Stops)
                    {
                        var west = new float3(stop.x - StopRadius, stop.y + lift + 0.05f, stop.z);
                        var east = new float3(stop.x + StopRadius, stop.y + lift + 0.05f, stop.z);
                        builder.AddSpan(0, west, east, StopRadius, false);
                        var inner = new float3(StopRadius * 0.6f, 0f, 0f);
                        builder.AddSpan(1 + i, new float3(stop.x, stop.y + lift + 0.1f, stop.z) - inner, new float3(stop.x, stop.y + lift + 0.1f, stop.z) + inner, StopRadius * 0.6f, false);
                    }

                    continue;
                }

                (float dx, float dz)[] shift = across[i];
                int leg = -1;
                for (int k = 0; k + 1 < line.Path.Count; k++)
                {
                    while (leg + 1 < line.LegStarts.Count && line.LegStarts[leg + 1] <= k) leg++;
                    (float half, int step) = Looks(line, leg, ridership);
                    int bucket = step == 0 ? 1 + i : step == 1 ? 1 + count + i : amberBucket + step - 2;
                    var side = k < shift.Length ? new float3(shift[k].dx, 0f, shift[k].dz) : float3.zero;
                    float3 a = line.Path[k] + side, b2 = line.Path[k + 1] + side;
                    float groundA = MapSession.GroundHeight(a.x, a.z), groundB = MapSession.GroundHeight(b2.x, b2.z);
                    if (a.y > groundA + 2f && b2.y > groundB + 2f)
                    {
                        // On a bridge or viaduct: along the deck, not the ground under it.
                        builder.AddSpan(bucket, a + new float3(0f, lift, 0f), b2 + new float3(0f, lift, 0f), half, false);
                    }
                    else
                    {
                        builder.AddRibbon(bucket, a, b2, half, lift);
                    }
                }

                foreach (float3 stop in line.Stops)
                {
                    builder.AddDisc(0, stop, StopRadius, lift + 0.05f);
                    builder.AddDisc(1 + i, stop, StopRadius * 0.6f, lift + 0.1f);
                }

                // The stop across the street the line calls at the other way (#1321): smaller, a ring.
                foreach ((float3 stop, int _) in line.Across)
                {
                    builder.AddDisc(0, stop, StopRadius * 0.8f, lift + 0.05f);
                    builder.AddDisc(1 + i, stop, StopRadius * 0.6f, lift + 0.1f);
                    builder.AddDisc(0, stop, StopRadius * 0.35f, lift + 0.15f);
                }
            }

            builder.ToMesh(m_Mesh);
        }

        /// <summary>
        /// How a leg is drawn (#674): half its width and its colour step. Without the
        /// ridership map, every line at one width in its own colour; with it, as wide as
        /// its riders a day and coloured by how crowded it ran (a line with no figures yet thin).
        /// </summary>
        static (float half, int step) Looks(DrawnLine line, int leg, bool ridership)
        {
            if (!ridership)
            {
                return (HalfWidth, 0);
            }

            if (!line.HasFigures || leg < 0 || leg >= line.Legs.Count)
            {
                return (ThinnestHalfWidth, 0);
            }

            LegRidership f = line.Legs[leg].Figures;
            return (Core.Transit.Ridership.HalfWidth(f.Riders, BusiestLeg, ThinnestHalfWidth, WidestHalfWidth), Core.Transit.Ridership.Step(f.Crowding));
        }

        /// <summary>Each bus, tram and rail line's path pieces shifted across the street, so lines sharing it lie side by side (#674).</summary>
        static List<(float dx, float dz)[]> SideBySide(bool ridership)
        {
            var input = new List<(IReadOnlyList<(float x, float z)> path, IReadOnlyList<float> halfWidths)>(s_Lines.Count);
            foreach (DrawnLine line in s_Lines)
            {
                if (line.Kind != NamedLineKind.Transit)
                {
                    input.Add((System.Array.Empty<(float x, float z)>(), null));
                    continue;
                }

                var halves = new float[System.Math.Max(0, line.Path.Count - 1)];
                int leg = -1;
                for (int k = 0; k < halves.Length; k++)
                {
                    while (leg + 1 < line.LegStarts.Count && line.LegStarts[leg + 1] <= k) leg++;
                    halves[k] = Looks(line, leg, ridership).half;
                }

                input.Add((line.Ground, halves));
            }

            return SharedStreets.Offsets(input);
        }

        static int ToHex(Rgb c) =>
            ((int)System.Math.Round(math.saturate(c.R) * 255f) << 16) | ((int)System.Math.Round(math.saturate(c.G) * 255f) << 8) | (int)System.Math.Round(math.saturate(c.B) * 255f);

        /// <summary>The seaplane lines (issue #1437), along the way they fly between their bases.</summary>
        static void AddSeaplanes(EntityManager em)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            if (system == null) return;
            foreach (SeaplaneLine l in system.Lines.Lines)
            {
                Core.Air.SeaplaneBase from = system.Book.Find(l.FromBase), to = system.Book.Find(l.ToBase);
                if (from == null || to == null) continue;
                HeliRoute route = SeaplaneSystem.RouteOf(em.World, new SeaplaneStop(from).Pad, new SeaplaneStop(to).Pad);
                var points = new List<(float x, float y, float z, bool stop)>(route.Points.Count);
                for (int i = 0; i < route.Points.Count; i++)
                {
                    (float x, float z) = route.Points[i];
                    points.Add((x, RopewayEditor.Ground(x, z), z, i == 0 || i == route.Points.Count - 1));
                }

                AddOther(em, NamedLineKind.Seaplane, TransitMode.Ferry, l.Number, l.ColourRgb, LineMapShapes.Chain(points), l.Name);
            }
        }

        /// <summary>Adds the monorails, ferries, cable cars, funiculars, helicopter shuttles and seaplanes to the lines drawn (issue #829), by kind, then number.</summary>
        void AddOtherKinds(EntityManager em)
        {
            AddSeaplanes(em);
            foreach ((Entity e, MonorailLine l) in MonorailEditor.Lines(em))
            {
                var points = new List<(float x, float y, float z, bool stop)>();
                foreach (MonorailSupport s in MonorailEditor.Supports(em, e)) points.Add((s.X, s.Y, s.Z, s.Station));
                AddOther(em, NamedLineKind.Monorail, TransitMode.Monorail, l.Number, l.ColourRgb, LineMapShapes.Chain(points));
            }

            foreach ((Entity e, FerryLine l) in FerryEditor.Lines(em))
            {
                FerryRoute route = FerryEditor.Route(em, e);
                var isPier = new HashSet<int>(route.PierPoints);
                var points = new List<(float x, float y, float z, bool stop)>();
                for (int i = 0; i < route.Points.Count; i++)
                {
                    (float x, float z) = route.Points[i];
                    points.Add((x, RopewayEditor.Ground(x, z), z, isPier.Contains(i)));
                }

                AddOther(em, NamedLineKind.Ferry, TransitMode.Ferry, l.Number, l.ColourRgb, LineMapShapes.Chain(points));
            }

            foreach ((Entity e, CableCarLine l) in RopewayEditor.Lines(em))
            {
                var points = new List<(float x, float y, float z, bool stop)>();
                foreach (RopewaySupport s in RopewayEditor.Supports(em, e)) points.Add((s.X, s.Y, s.Z, s.Station));
                AddOther(em, NamedLineKind.CableCar, TransitMode.CableCar, l.Number, l.ColourRgb, LineMapShapes.Chain(points));
            }

            foreach ((Entity e, Funicular l) in FunicularLines.All(em))
            {
                // Round its bends (#1144): every point of its track, the stations at the ends.
                FunicularTrack track = FunicularLines.Track(em, e, l);
                var points = new List<(float x, float y, float z, bool stop)>(track.Count);
                for (int i = 0; i < track.Count; i++)
                {
                    float t = track.HorizontalM > 0f ? track.S[i] / track.HorizontalM : 0f;
                    points.Add((track.X[i], math.lerp(l.Bottom.y, l.Top.y, t), track.Z[i], i == 0 || i == track.Count - 1));
                }

                AddOther(em, NamedLineKind.Funicular, TransitMode.Funicular, l.Number, l.ColourRgb,
                    track.Count > 2 ? LineMapShapes.Chain(points) : LineMapShapes.Between((l.Bottom.x, l.Bottom.y, l.Bottom.z), (l.Top.x, l.Top.y, l.Top.z)));
            }

            HeliShuttleSystem helicopters = HeliShuttleSystem.Of(em.World);
            if (helicopters != null && helicopters.Lines.Count > 0)
            {
                Dictionary<long, HeliPad> pads = helicopters.Pads(em, out _);
                var lines = new List<HeliLine>(helicopters.Lines.Lines);
                lines.Sort((a, b) => a.Number.CompareTo(b.Number));
                foreach (HeliLine l in lines)
                {
                    if (pads.TryGetValue(l.FromPad, out HeliPad from) && pads.TryGetValue(l.ToPad, out HeliPad to))
                    {
                        AddOther(em, NamedLineKind.Helicopter, TransitMode.Bus, l.Number, l.ColourRgb,
                            LineMapShapes.Between((from.X, MapSession.GroundHeight(from.X, from.Z) + from.HeightM, from.Z),
                                (to.X, MapSession.GroundHeight(to.X, to.Z) + to.HeightM, to.Z)), l.Name);
                    }
                }
            }
        }

        static void AddOther(EntityManager em, NamedLineKind kind, TransitMode mode, int number, int colour, MapShape shape, string name = null)
        {
            if (shape.Path.Count < 2)
            {
                return;
            }

            var drawn = new DrawnLine { Number = number, Colour = colour, Mode = mode, Kind = kind, Name = name ?? TransitLineNames.Get(em, kind, number) };
            foreach ((float x, float y, float z) in shape.Path) drawn.Path.Add(new float3(x, y, z));
            foreach ((float x, float y, float z) in shape.Stops) drawn.Stops.Add(new float3(x, y, z));
            foreach (var g in LineMapShapes.Ground(shape)) drawn.Ground.Add(g);
            s_Lines.Add(drawn);
        }
    }
}
