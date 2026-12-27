using System.Collections.Generic;
using System.Diagnostics;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Terrain;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace OpenSquare.Presentation.Underground
{
    /// <summary>
    /// The inside of the bores that can be looked into (#1679): behind the open mouths near the camera, and all round it
    /// while it is in one. Section by section, each built when first needed and let go when long out of sight, with the
    /// blocks that darken what stands in it (TunnelDark.shader). With no mouth near, nothing is built, drawn or asked for.
    /// </summary>
    public sealed class TunnelInsideDrawer
    {
        /// <summary>How far into a bore is drawn, metres: seen through its mouth, and with the camera in it.</summary>
        const float FromOutside = 260f, FromInside = 1300f;

        /// <summary>Milliseconds a frame for building sections; the nearest one always.</summary>
        const double BudgetMs = 3.0;

        /// <summary>Frames a section not drawn is kept.</summary>
        const int KeepFrames = 1200;

        sealed class Section
        {
            public Mesh Walls, Dark;
            public Matrix4x4 At;
            public float BeyondStart, BeyondEnd;
            public MaterialPropertyBlock Doors;
            public int LastFrame;
        }

        readonly Material m_Inside, m_Room, m_Dark;
        readonly Dictionary<(TunnelBore bore, int section), Section> m_Sections = new Dictionary<(TunnelBore bore, int section), Section>();
        readonly List<(TunnelBore bore, float from, float to)> m_Seen = new List<(TunnelBore bore, float from, float to)>();
        readonly List<(TunnelBore bore, bool atEnd)> m_Mouths = new List<(TunnelBore bore, bool atEnd)>();
        readonly HashSet<(TunnelBore bore, int section)> m_Wanted = new HashSet<(TunnelBore bore, int section)>();
        readonly List<(TunnelBore bore, int section)> m_Old = new List<(TunnelBore bore, int section)>();
        readonly List<InsideVertex> m_Build = new List<InsideVertex>();
        readonly List<DarkCell> m_Cells = new List<DarkCell>();
        readonly List<Vector3> m_Vertices = new List<Vector3>(), m_Normals = new List<Vector3>();
        readonly List<Vector4> m_A = new List<Vector4>(), m_B = new List<Vector4>(), m_C = new List<Vector4>(), m_D = new List<Vector4>(), m_E = new List<Vector4>();
        readonly List<Vector2> m_F = new List<Vector2>();
        readonly List<int> m_Indices = new List<int>();
        readonly Stopwatch m_Watch = new Stopwatch();
        HashSet<TunnelBore> m_InSight = new HashSet<TunnelBore>(), m_InSightNow = new HashSet<TunnelBore>();
        uint m_For = uint.MaxValue;

        public TunnelInsideDrawer()
        {
            Shader inside = Resources.Load<Shader>("Shaders/TunnelInside");
            m_Inside = new Material(inside) { name = "Tunnel inside" };
            m_Room = new Material(inside) { name = "Tunnel chamber" };
            m_Room.EnableKeyword(GroundHoles.Keyword);
            m_Dark = new Material(Resources.Load<Shader>("Shaders/TunnelDark")) { name = "Tunnel dark" };
        }

        /// <summary>Sections drawn last frame.</summary>
        public int Drawn { get; private set; }

        public void Destroy()
        {
            Clear();
            Object.Destroy(m_Inside);
            Object.Destroy(m_Room);
            Object.Destroy(m_Dark);
        }

        public void Clear()
        {
            foreach (Section s in m_Sections.Values) Forget(s);
            m_Sections.Clear();
            Drawn = 0;
            NoneInSight();
        }

        /// <summary>The ground no longer has to be cut for bores seen from inside.</summary>
        void NoneInSight()
        {
            if (m_InSight.Count == 0) return;
            m_InSight.Clear();
            GroundHoles.InSight(m_InSight);
        }

        /// <summary>Tells the ground which bores are seen from inside, when they are others than last frame: its skirts are cut out of them.</summary>
        void TellGround()
        {
            m_InSightNow.Clear();
            foreach ((TunnelBore bore, float _, float _) in m_Seen) m_InSightNow.Add(bore);
            if (m_InSightNow.SetEquals(m_InSight)) return;
            (m_InSight, m_InSightNow) = (m_InSightNow, m_InSight);
            GroundHoles.InSight(m_InSight);
        }

        static void Forget(Section s)
        {
            Object.Destroy(s.Walls);
            Object.Destroy(s.Dark);
        }

        /// <param name="inside">The bore the camera is in, and how far along it; null when it is outside.</param>
        public void Draw(TunnelEntranceDrawer entrances, TunnelBore inside, float along, int layer)
        {
            if (m_For != TunnelBoreRegistry.Version)
            {
                m_For = TunnelBoreRegistry.Version;
                Check();
            }

            m_Seen.Clear();
            m_Mouths.Clear();
            m_Wanted.Clear();
            if (inside != null) TunnelBoreRegistry.Reachable(inside, along, FromInside, m_Seen);
            entrances.OpenMouths(m_Mouths);
            foreach ((TunnelBore bore, bool atEnd) in m_Mouths) TunnelBoreRegistry.Reachable(bore, atEnd ? bore.Length : 0f, FromOutside, m_Seen);
            if (m_Seen.Count > 0) AddRooms();
            TellGround();

            m_Watch.Restart();
            int frame = Time.frameCount, drawn = 0;
            bool built = false;
            foreach ((TunnelBore bore, float from, float to) in m_Seen)
            {
                int sections = TunnelInsides.Sections(bore);
                float each = bore.Length / sections;
                for (int i = Mathf.Clamp((int)(from / each), 0, sections - 1); i < sections && i * each < to; i++)
                {
                    if (!m_Wanted.Add((bore, i))) continue;
                    if (!m_Sections.TryGetValue((bore, i), out Section s))
                    {
                        if (built && m_Watch.Elapsed.TotalMilliseconds > BudgetMs) continue;
                        m_Sections.Add((bore, i), s = Build(bore, i));
                        built = true;
                    }

                    s.LastFrame = frame;
                    drawn++;
                    if (s.Walls.vertexCount > 0)
                    {
                        var walls = new RenderParams(bore.Room ? m_Room : m_Inside) { layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, matProps = s.Doors };
                        Graphics.RenderMesh(walls, s.Walls, 0, s.At);
                    }

                    if (s.Dark.vertexCount > 0)
                    {
                        var dark = new RenderParams(m_Dark) { layer = layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                        Graphics.RenderMesh(dark, s.Dark, 0, s.At);
                    }
                }
            }

            Drawn = drawn;
            SceneDepth.Use(this, drawn > 0);
            if (m_Sections.Count > 0 && frame % 120 == 0) LetGo(frame);
        }

        /// <summary>Nothing is drawn this frame.</summary>
        public void Rest()
        {
            Drawn = 0;
            NoneInSight();
            SceneDepth.Use(this, false);
            if (m_Sections.Count > 0 && Time.frameCount % 120 == 0) LetGo(Time.frameCount);
        }

        /// <summary>The chambers the bores in sight run into.</summary>
        void AddRooms()
        {
            int count = m_Seen.Count;
            for (int i = 0; i < count; i++)
            {
                (TunnelBore bore, float from, float to) = m_Seen[i];
                // One seen twice is drawn once.
                foreach ((TunnelBore room, float gapFrom, float gapTo) in TunnelBoreRegistry.Rooms(bore))
                {
                    if (gapFrom <= to && gapTo >= from) m_Seen.Add((room, 0f, room.Length));
                }
            }
        }

        /// <summary>After the bores changed: sections of bores that are gone, or whose way to the daylight is another now, are let go.</summary>
        void Check()
        {
            var bores = new HashSet<TunnelBore>(TunnelBoreRegistry.All);
            m_Old.Clear();
            foreach (KeyValuePair<(TunnelBore bore, int section), Section> p in m_Sections)
            {
                TunnelBore b = p.Key.bore;
                // A room's openings are other bores': simply built again.
                if (!bores.Contains(b) || b.Room || !Alike(p.Value.BeyondStart, TunnelBoreRegistry.Beyond(b, false)) || !Alike(p.Value.BeyondEnd, TunnelBoreRegistry.Beyond(b, true))) m_Old.Add(p.Key);
            }

            LetOldGo();
        }

        static bool Alike(float a, float b) => a == b || Mathf.Abs(a - b) < 0.5f;

        void LetGo(int frame)
        {
            m_Old.Clear();
            foreach (KeyValuePair<(TunnelBore bore, int section), Section> p in m_Sections)
            {
                if (frame - p.Value.LastFrame > KeepFrames) m_Old.Add(p.Key);
            }

            LetOldGo();
        }

        void LetOldGo()
        {
            foreach ((TunnelBore bore, int section) key in m_Old)
            {
                Forget(m_Sections[key]);
                m_Sections.Remove(key);
            }
        }

        Section Build(TunnelBore bore, int section)
        {
            (float from, float to) = TunnelInsides.Range(bore, section);
            System.Numerics.Vector3 o = bore.At((from + to) * 0.5f, out _);
            var origin = new Vector3(o.X, o.Y, o.Z);   // near its own middle, so far from the map's centre nothing trembles
            var s = new Section
            {
                At = Matrix4x4.Translate(origin), BeyondStart = TunnelBoreRegistry.Beyond(bore, false), BeyondEnd = TunnelBoreRegistry.Beyond(bore, true),
                Walls = new Mesh { name = "Tunnel inside", indexFormat = IndexFormat.UInt32 }, Dark = new Mesh { name = "Tunnel dark", indexFormat = IndexFormat.UInt32 },
            };

            m_Build.Clear();
            TunnelInsides.Build(bore, from, to, m_Build);
            Restart();
            foreach (InsideVertex v in m_Build)
            {
                m_Indices.Add(m_Vertices.Count);
                m_Vertices.Add(new Vector3(v.Position.X, v.Position.Y, v.Position.Z) - origin);
                m_Normals.Add(new Vector3(v.Normal.X, v.Normal.Y, v.Normal.Z));
                m_A.Add(new Vector4(v.Light.X, v.Light.Y, v.Light.Z, v.Light.W));
                m_B.Add(new Vector4(v.Colour.X, v.Colour.Y, v.Colour.Z, v.Colour.W));
                m_C.Add(new Vector4(v.Place.X, v.Place.Y, v.Place.Z, v.Place.W));
            }

            s.Walls.SetVertices(m_Vertices);
            s.Walls.SetNormals(m_Normals);
            s.Walls.SetUVs(0, m_A);
            s.Walls.SetUVs(1, m_B);
            s.Walls.SetUVs(2, m_C);
            s.Walls.SetTriangles(m_Indices, 0, calculateBounds: true);

            m_Cells.Clear();
            TunnelInsides.Dark(bore, from, to, m_Cells);
            Restart();
            foreach (DarkCell c in m_Cells) AddCell(c, origin);
            s.Dark.SetVertices(m_Vertices);
            s.Dark.SetUVs(0, m_A);
            s.Dark.SetUVs(1, m_B);
            s.Dark.SetUVs(2, m_C);
            s.Dark.SetUVs(3, m_D);
            s.Dark.SetUVs(4, m_E);
            s.Dark.SetUVs(5, m_F);
            s.Dark.SetTriangles(m_Indices, 0, calculateBounds: true);

            if (bore.Room)
            {
                s.Doors = new MaterialPropertyBlock();
                GroundHoles.Set(s.Doors, HolePiece.Into(bore, TunnelBoreRegistry.All));
            }

            return s;
        }

        void Restart()
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            m_A.Clear();
            m_B.Clear();
            m_C.Clear();
            m_D.Clear();
            m_E.Clear();
            m_F.Clear();
            m_Indices.Clear();
        }

        // A block's faces, clockwise seen from outside: corners by bits, 1 right, 2 up, 4 at the far end.
        static readonly int[] s_Block = { 0, 2, 3, 0, 3, 1, 5, 7, 6, 5, 6, 4, 4, 6, 2, 4, 2, 0, 1, 3, 7, 1, 7, 5, 2, 6, 7, 2, 7, 3, 4, 0, 1, 4, 1, 5 };

        void AddCell(in DarkCell c, Vector3 origin)
        {
            int first = m_Vertices.Count;
            for (int i = 0; i < 8; i++)
            {
                bool far = (i & 4) != 0;
                System.Numerics.Vector4 end = far ? c.B : c.A;
                System.Numerics.Vector2 normal = far ? c.NormalB : c.NormalA;
                // A little wider, for the bends' slanted planes; the shader has the exact outline.
                float side = ((i & 1) != 0 ? 1f : -1f) * (Mathf.Max(c.HalfWidth, c.HalfWidthB) * 1.15f + 0.2f), beyond = far ? 0.3f : -0.3f;
                m_Vertices.Add(new Vector3(end.X + normal.Y * side + normal.X * beyond, end.Y + ((i & 2) != 0 ? c.Roof + 0.2f : c.Floor - 0.2f), end.Z - normal.X * side + normal.Y * beyond) - origin);
                m_A.Add(new Vector4(c.A.X, c.A.Y, c.A.Z, c.A.W));
                m_B.Add(new Vector4(c.B.X, c.B.Y, c.B.Z, c.B.W));
                m_C.Add(new Vector4(c.NormalA.X, c.NormalA.Y, c.NormalB.X, c.NormalB.Y));
                m_D.Add(new Vector4(c.HalfWidth, c.Floor, c.Roof, c.Lamps));
                m_E.Add(new Vector4(c.HalfWidthB, c.AlongA, c.AlongB, c.Spacing));
                m_F.Add(new Vector2(c.Lamp.X, c.Lamp.Y));
            }

            foreach (int i in s_Block) m_Indices.Add(first + i);
        }
    }
}
