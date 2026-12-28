using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the monorails (issue #199): the two beams as generated shapes,
    /// the stations, piers and trains with the models their type names
    /// (<see cref="MonorailType.StationAsset"/>, <see cref="MonorailType.PierAsset"/>,
    /// <see cref="MonorailType.CarAsset"/>; core.europe-transit's), and simple
    /// shapes for a type without models or while they load. The trains run
    /// on the movement clock while the line is open (they wait where they
    /// stopped overnight), one model a car; astride the beam, or hanging
    /// under it for a suspended line. Switches, crossovers and loops (issue
    /// #1145) are drawn as shapes; what a line shares with the one it starts
    /// on is drawn once, by that line. Depots (issue #1145): the switch, the
    /// access beam ramping down on its piers, and the yard on the ground with
    /// its stabling beams under an open shed, fed by a traverser (straddle) or
    /// a fan of switches (suspended); while the lines are closed their trains
    /// stand in the depots. Reads the simulation only.
    /// </summary>
    public sealed class MonorailView : MonoBehaviour
    {
        const int Batch = 1023;
        const int StationBucket = 0, PierBucket = 1, BeamBucket = 2;

        /// <summary>Depth of a beam under its running surface, metres.</summary>
        const float BeamDepth = 1.5f;

        /// <summary>
        /// A station model's platform height above its origin
        /// (core.europe-transit/monorail-station and monorail-station-suspended,
        /// Tools/assets/transit_lines.py), and where the cars' floors are: a
        /// straddle car's above its beam's top, a suspended car's below its
        /// rail. The model is drawn with its platforms at the cars' floor.
        /// A pier model is built with its running surface the type's
        /// beam_height_m above its foot, and drawn with it at the line's.
        /// What of either stands on the ground is carried on down to it where
        /// that is lower (<c>s_Feet</c>).
        /// </summary>
        public const float StationModelFloor = 7.5f, StraddleCarFloor = 0.75f, SuspendedCarFloor = 4.5f;

        /// <summary>
        /// What of each station and pier model stands on its origin, to carry
        /// on down to the ground as boxes: x and z of the middle, width and
        /// depth (model axes); a model not listed gets none.
        /// </summary>
        static readonly Dictionary<string, float4[]> s_Feet = new Dictionary<string, float4[]>
        {
            ["core.europe-transit/monorail-station"] = new[]
            {
                new float4(-6.4f, -30f, 1f, 1f), new float4(-6.4f, -15f, 1f, 1f), new float4(-6.4f, 0f, 1f, 1f), new float4(-6.4f, 15f, 1f, 1f), new float4(-6.4f, 30f, 1f, 1f),
                new float4(6.4f, -30f, 1f, 1f), new float4(6.4f, -15f, 1f, 1f), new float4(6.4f, 0f, 1f, 1f), new float4(6.4f, 15f, 1f, 1f), new float4(6.4f, 30f, 1f, 1f),
                new float4(0f, -20f, 1.2f, 1.2f), new float4(0f, 0f, 1.2f, 1.2f), new float4(0f, 20f, 1.2f, 1.2f),
                new float4(-8f, -33.9f, 1.8f, 1.8f), new float4(8f, -33.9f, 1.8f, 1.8f),
                new float4(-8.3f, 34.5f, 1.3f, 1f), new float4(8.3f, 34.5f, 1.3f, 1f),
            },
            ["core.europe-transit/monorail-station-suspended"] = new[]
            {
                new float4(-4.9f, -15f, 1f, 1f), new float4(-4.9f, -5f, 1f, 1f), new float4(-4.9f, 5f, 1f, 1f), new float4(-4.9f, 15f, 1f, 1f),
                new float4(4.9f, -15f, 1f, 1f), new float4(4.9f, -5f, 1f, 1f), new float4(4.9f, 5f, 1f, 1f), new float4(4.9f, 15f, 1f, 1f),
                new float4(-6f, -18.9f, 1.8f, 1.8f), new float4(6f, -18.9f, 1.8f, 1.8f),
                new float4(-6.3f, 19.5f, 1.3f, 1f), new float4(6.3f, 19.5f, 1.3f, 1f),
            },
            ["core.europe-transit/monorail-pier"] = new[] { new float4(0f, 0f, 1.6f, 1.6f) },
            ["core.europe-transit/monorail-pier-suspended"] = new[] { new float4(-4.4f, 0f, 0.8f, 1f), new float4(4.4f, 0f, 0.8f, 1f) },
        };

        /// <summary>Carries the feet of a model standing at <paramref name="origin"/> on down to the ground, when that is lower.</summary>
        void AddFeet(int bucket, string asset, float3 at, float origin, float ground, float yaw)
        {
            if (ground >= origin || asset == null || !s_Feet.TryGetValue(asset, out float4[] feet))
            {
                return;
            }

            quaternion q = quaternion.RotateY(yaw);
            foreach (float4 foot in feet)
            {
                float3 p = at + math.mul(q, new float3(foot.x, 0f, foot.y));
                m_Builder.AddBoxAt(bucket, p, ground - 0.5f, yaw, new float3(foot.z, origin - ground + 0.55f, foot.w));
            }
        }

        sealed class LineView
        {
            public MonorailType Type;
            public MonorailRun Run;
            public Color Colour;
            public double Seconds;

            /// <summary>Its trains go to a depot while the line is closed (#1145; not a line from before depots).</summary>
            public bool Stabled;
        }

        /// <summary>A depot's stabling places (#1145): each bay's middle on the running surface and its heading, and how many trains stand there overnight.</summary>
        sealed class DepotView
        {
            public MonorailType Type;
            public Color Colour;
            public readonly List<(float3 at, float yaw)> Bays = new List<(float3, float)>();
            public int Trains;
        }

        readonly List<LineView> m_Lines = new List<LineView>();
        readonly List<DepotView> m_Depots = new List<DepotView>();
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(3);
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[Batch];
        readonly List<(uint key, Matrix4x4 world)> m_Models = new List<(uint, Matrix4x4)>();
        readonly LiveryModels m_Cars = new LiveryModels();
        Mesh m_Mesh, m_Cube;
        Material[] m_Materials;
        uint m_Version = uint.MaxValue;
        uint m_PlacedVersion = uint.MaxValue;
        readonly GroundWatch m_Ground = new GroundWatch();
        World m_World;

        // A model was still loading when the shapes were built: build them again once it has.
        bool m_Waiting;
        int m_ModelsVersion = -1;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Monorails" };
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.80f, 0.79f, 0.76f)),
                CityMaterials.Lit(new Color(0.66f, 0.66f, 0.64f)),
                CityMaterials.Lit(new Color(0.58f, 0.58f, 0.57f)),
            };
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            uint version = MonorailEditor.Version(em);
            // A landmark placed or removed may carry a line on its monorail deck (#592).
            uint placed = Simulation.Assets.PlacedAssets.Version(em);
            // Piers and station feet reach down to the ground: built again when disasters or terraforming move it (#838).
            TerrainMap map = MapSession.Current; // only where the last build read it (issue #1028)
            if (version != m_Version || world != m_World || placed != m_PlacedVersion || m_Ground.Moved(map) || (m_Waiting && AssetModels.Version != m_ModelsVersion))
            {
                m_Version = version;
                m_PlacedVersion = placed;
                m_World = world;
                using (m_Ground.Watching(map)) Rebuild(em);
            }

            if (m_Lines.Count == 0)
            {
                return;
            }

            for (int i = 0; i < m_Builder.Buckets; i++)
            {
                if (m_Mesh.subMeshCount > i && m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    Graphics.RenderMesh(new RenderParams(m_Materials[i]), m_Mesh, i, Matrix4x4.identity);
                }
            }

            foreach ((uint key, Matrix4x4 at) in m_Models)
            {
                AssetModels.Draw(key, at);
            }

            DrawTrains(em);
        }

        void Rebuild(EntityManager em)
        {
            m_Lines.Clear();
            m_Depots.Clear();
            m_Builder.Clear();
            m_Models.Clear();
            m_Waiting = false;
            m_ModelsVersion = AssetModels.Version;
            List<List<(double X, double Y, double Z)>> decks = MonorailDecks.All(em);
            foreach ((Entity e, MonorailLine line) in MonorailEditor.Lines(em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null)
                {
                    continue;
                }

                List<MonorailSupport> supports = MonorailEditor.Supports(em, e);
                AddLine(type, supports, decks, LineBridges.Of(em, e), line.Shared, line.EndShared);
                MonorailLayout built = MonorailEditor.Built(em, e);
                foreach (MonorailSwitch w in built.Switches(type))
                {
                    AddSwitch(type, w);
                }

                int rgb = line.ColourRgb;
                int inService = MonorailDepotEditor.InService(em, line.Number);   // only those its depots have room for (#1145)
                m_Lines.Add(new LineView
                {
                    Type = type,
                    Run = inService > 0 ? new MonorailRun(type, supports, inService, built.BranchSwitches) : new MonorailRun(type, null, 0),
                    Colour = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f),
                    Stabled = !line.NoDepot,
                });
            }

            // Depots (#1145), each with the trains of the lines on its beams that stand in it overnight.
            var stabled = new Dictionary<int, int>();
            foreach ((Entity e, MonorailDepot d) in MonorailDepotEditor.Depots(em))
            {
                MonorailType type = MonorailCatalog.Type(d.TypeId);
                if (type == null)
                {
                    continue;
                }

                MonorailDepotLayout layout = MonorailDepotEditor.Built(em, e);
                var view = new DepotView { Type = type };
                Entity lineEntity = MonorailEditor.FindLine(em, d.Line);
                int rgb = lineEntity != Entity.Null ? em.GetComponentData<MonorailLine>(lineEntity).ColourRgb : 0x808080;
                view.Colour = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
                AddDepot(type, layout, view);

                // The trains in service of the lines sharing its beams fill their depots' bays in turn.
                var family = MonorailEditor.Family(em, d.Line);
                if (lineEntity != Entity.Null) family.Add((lineEntity, em.GetComponentData<MonorailLine>(lineEntity)));
                int key = d.Line;
                foreach ((Entity _, MonorailLine l) in family) key = math.min(key, l.Number);
                if (!stabled.TryGetValue(key, out int left))
                {
                    left = 0;
                    foreach ((Entity _, MonorailLine l) in family)
                    {
                        if (!l.NoDepot) left += MonorailDepotEditor.InService(em, l.Number);
                    }
                }

                view.Trains = math.min(left, view.Bays.Count);
                stabled[key] = left - view.Trains;
                m_Depots.Add(view);
            }

            m_Builder.ToMesh(m_Mesh);
        }

        static float Heading(MonorailSupport a, MonorailSupport b) => math.atan2(b.X - a.X, b.Z - a.Z);

        /// <summary>
        /// A depot (issue #1145) as shapes: its switch on the line's beam, the access beam
        /// on its piers ramping down to the yard, the yard's slab, its stabling beams under
        /// an open shed, and the traverser's table and pit (straddle) or the fan of rails
        /// from the access to each stabling rail (suspended). Notes each bay's place in
        /// <paramref name="view"/>.
        /// </summary>
        void AddDepot(MonorailType type, MonorailDepotLayout d, DepotView view)
        {
            var down = new float3(0f, BeamDepth * 0.5f, 0f);
            if (d.Switch)
            {
                AddSwitch(type, new MonorailSwitch
                {
                    Kind = MonorailSwitchKind.Branch, X = d.SwitchX, Y = d.SwitchY, Z = d.SwitchZ,
                    Yaw = math.atan2(d.SwitchDirX, d.SwitchDirZ), Side = d.Side,
                });
            }

            // The access beam, one track, on its piers (a plinth where it is low).
            for (int i = 0; i < d.Access.Count; i++)
            {
                MonorailSupport p = d.Access[i];
                MonorailSupport before = d.Access[math.max(0, i - 1)], after = d.Access[math.min(d.Access.Count - 1, i + 1)];
                float yaw = Heading(before, after);
                var at = new float3(p.X, p.Y, p.Z);
                float ground = MapSession.HasMap ? MapSession.GroundHeight(p.X, p.Z) : 0f;
                if (p.Pier)
                {
                    if (type.Suspended)
                    {
                        float top = p.Y + 1.2f;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float3 across = new float3(math.cos(yaw), 0f, -math.sin(yaw)) * 1.8f * side;
                            m_Builder.AddBoxAt(PierBucket, at + across, ground - 0.5f, yaw, new float3(0.8f, top - ground + 0.5f, 0.8f));
                        }

                        m_Builder.AddBoxAt(PierBucket, at, p.Y + 0.2f, yaw, new float3(4.4f, 1f, 1f));
                    }
                    else
                    {
                        float cap = p.Y - BeamDepth - 0.6f;
                        m_Builder.AddBoxAt(PierBucket, at, ground - 0.5f, yaw, new float3(1.4f, math.max(0.5f, cap - ground + 0.5f), 1.4f));
                    }
                }

                if (i == 0)
                {
                    continue;
                }

                MonorailSupport a = d.Access[i - 1];
                float3 p0 = new float3(a.X, a.Y, a.Z), p1 = at;
                m_Builder.AddSpan(BeamBucket, p0, p1, 0.45f, false);
                m_Builder.AddSpan(BeamBucket, p0 - down, p1 - down, BeamDepth * 0.5f, true);
            }

            // The yard: a slab on the ground, levelled.
            float yardYaw = math.atan2(d.YardDirX, d.YardDirZ);
            var yard = new float3(d.YardX, d.YardGround, d.YardZ);
            var forward = new float3(d.YardDirX, 0f, d.YardDirZ);
            var right = new float3(forward.z, 0f, -forward.x);
            m_Builder.AddBoxAt(StationBucket, yard, d.YardGround - 0.4f, yardYaw, new float3(d.YardWidth, 0.6f, d.YardLength));

            // The stabling beams, each a train long, on low plinths (straddle) or hung from portals (suspended).
            float approach = MonorailDepots.ApproachLength(type), bayLength = MonorailDepots.BayLength(type);
            float start = -d.YardLength * 0.5f + approach;
            for (int bay = 0; bay < d.Bays; bay++)
            {
                MonorailDepots.BayLine(type, d.YardX, d.YardZ, d.YardDirX, d.YardDirZ, d.YardLength, d.Bays, bay, out float x0, out float z0, out float x1, out float z1);
                var b0 = new float3(x0, d.YardY, z0);
                var b1 = new float3(x1, d.YardY, z1);
                m_Builder.AddSpan(BeamBucket, b0, b1, 0.45f, false);
                if (type.Suspended)
                {
                    m_Builder.AddSpan(BeamBucket, b0 + new float3(0f, 0.6f, 0f), b1 + new float3(0f, 0.6f, 0f), 0.35f, true);
                }
                else
                {
                    m_Builder.AddBoxAt(PierBucket, (b0 + b1) * 0.5f, d.YardGround, yardYaw, new float3(0.9f, math.max(0.2f, d.YardY - d.YardGround), bayLength));
                }

                view.Bays.Add(((b0 + b1) * 0.5f, yardYaw));
            }

            // An open shed over the stabling beams and the workshop beyond: a roof on columns, a back wall.
            float roofY = type.Suspended ? d.YardY + 2.5f : d.YardY + 5.5f;
            float shedLength = bayLength + MonorailDepots.ShedRoom;
            float3 shed = yard + forward * (start + shedLength * 0.5f);
            m_Builder.AddBoxAt(StationBucket, shed, roofY, yardYaw, new float3(d.YardWidth - 1f, 0.5f, shedLength));
            m_Builder.AddBoxAt(PierBucket, yard + forward * (d.YardLength * 0.5f - 0.5f), d.YardGround, yardYaw, new float3(d.YardWidth - 1f, roofY - d.YardGround, 0.6f));
            for (int k = 0; k <= 3; k++)
            {
                float along = start + shedLength * k / 3f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float3 column = yard + forward * along + right * ((d.YardWidth * 0.5f - 1f) * side);
                    m_Builder.AddBoxAt(PierBucket, column, d.YardGround, yardYaw, new float3(0.6f, roofY - d.YardGround, 0.6f));
                }
            }

            // Where the access beam comes in: the middle of the yard's near end.
            float3 entry = yard - forward * (d.YardLength * 0.5f);
            entry.y = d.YardY;
            if (type.DepotFormOf == MonorailDepotForm.Fan)
            {
                // A fan of switches in the hanging rail: from the entry to each stabling rail's start.
                for (int bay = 0; bay < d.Bays; bay++)
                {
                    MonorailDepots.BayLine(type, d.YardX, d.YardZ, d.YardDirX, d.YardDirZ, d.YardLength, d.Bays, bay, out float x0, out float z0, out float _, out float _);
                    m_Builder.AddSpan(BeamBucket, entry, new float3(x0, d.YardY, z0), 0.35f, false);
                }

                // Portals carrying the fan and the stabling rails.
                for (int k = 0; k <= 4; k++)
                {
                    float along = -d.YardLength * 0.5f + (approach + bayLength) * k / 4f;
                    float3 mid = yard + forward * along;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        m_Builder.AddBoxAt(PierBucket, mid + right * ((d.YardWidth * 0.5f - 2f) * side), d.YardGround, yardYaw, new float3(0.7f, d.YardY + 1.2f - d.YardGround, 0.7f));
                    }

                    m_Builder.AddBoxAt(PierBucket, mid, d.YardY + 1f, yardYaw, new float3(d.YardWidth - 3f, 0.6f, 0.7f));
                }
            }
            else
            {
                // A traverser: a pit across the yard, and the table with its train-long section of beam, waiting in line with the access.
                float3 pit = yard + forward * (-d.YardLength * 0.5f + approach * 0.5f);
                m_Builder.AddBoxAt(PierBucket, pit, d.YardGround - 0.3f, yardYaw, new float3(d.YardWidth - 2f, 0.35f, approach - 2f));
                var table = new float3(pit.x, d.YardY, pit.z);
                m_Builder.AddBoxAt(StationBucket, table, d.YardGround, yardYaw, new float3(5f, 0.5f, approach - 3f));
                m_Builder.AddSpan(BeamBucket, table - forward * ((approach - 3f) * 0.5f), table + forward * ((approach - 3f) * 0.5f), 0.45f, false);
                m_Builder.AddSpan(BeamBucket, entry, table - forward * ((approach - 3f) * 0.5f), 0.45f, false);
            }
        }

        /// <summary>The key of a model by its full id, 0 when there is none.</summary>
        static uint KeyOf(string fullId) => string.IsNullOrEmpty(fullId) ? 0u : AssetCatalog.Current?.Find(fullId)?.Key ?? 0u;

        /// <summary>True when the model can be drawn now; notes one still loading, to build again when it is.</summary>
        bool Ready(uint key)
        {
            if (key == 0) return false;
            if (AssetModels.TryGet(key, out _)) return true;
            m_Waiting = true;
            return false;
        }

        static Matrix4x4 Place(float3 at, float y, float yaw) =>
            Matrix4x4.TRS(new Vector3(at.x, y, at.z), Quaternion.Euler(0f, math.degrees(yaw), 0f), Vector3.one);

        // shared: the first supports are another line's (#1145), drawn by it; the span after them too. endShared: so are the last, and the span before them.
        void AddLine(MonorailType type, List<MonorailSupport> s, List<List<(double X, double Y, double Z)>> decks, List<LineBridgeSpan> bridges, int shared, int endShared = 0)
        {
            float covered = 0f;   // the first support drawn, along the line
            for (int i = 1; i <= shared && i < s.Count; i++) covered += math.distance(new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z));
            float half = type.BeamGaugeM * 0.5f;
            uint stationKey = KeyOf(type.StationAsset), pierKey = KeyOf(type.PierAsset);
            bool carriedBefore = false;
            for (int i = shared; i < s.Count - endShared; i++)
            {
                // On a landmark's monorail deck its model carries the beams: no piers or beams of the game's own there (#592).
                bool carried = MonorailDecks.OnDeck(decks, s[i].X, s[i].Y, s[i].Z);
                if (i > shared) covered += math.distance(new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z));
                bool bridged = LineBridges.OnDeck(bridges, covered, 0.6f); // the bridge's own piers hold it there (#1765)
                MonorailSupport before = s[math.max(0, i - 1)], after = s[math.min(s.Count - 1, i + 1)];
                float yaw = Heading(before, after);
                var at = new float3(s[i].X, s[i].Y, s[i].Z);
                float ground = MapSession.HasMap ? MapSession.GroundHeight(s[i].X, s[i].Z) : 0f;
                // Where the beam comes down to a tunnel (#1679) it has no piers of its own height, only footings.
                float over = s[i].Y - ground;
                bool low = !s[i].Pier && !s[i].Station && over > 1f && over < type.BeamHeightM * 0.9f;
                if (s[i].Station && MapSession.HasMap && MonorailTunnels.IsBelow(s[i].Y, ground))
                {
                    // Below ground (#1679): the building its stairs and lift come up in. The hall is the tunnel view's.
                    float2 size = MonorailEditor.EntranceSize;
                    m_Builder.AddBoxAt(StationBucket, at, ground - 0.5f, yaw, new float3(size.x - 0.8f, 3.9f, size.y - 0.9f));
                    m_Builder.AddBoxAt(StationBucket, at, ground + 3.4f, yaw, new float3(size.x, 0.3f, size.y));
                }
                else if (s[i].Station && Ready(stationKey))
                {
                    // The model, its platforms at the cars' floor; what stands on the ground carried on down to it.
                    float floor = type.Suspended ? s[i].Y - SuspendedCarFloor : s[i].Y + StraddleCarFloor;
                    float origin = floor - StationModelFloor;
                    m_Models.Add((stationKey, Place(at, origin, yaw)));
                    AddFeet(StationBucket, type.StationAsset, at, origin, ground, yaw);
                }
                else if (s[i].Pier && !carried && !bridged && Ready(pierKey))
                {
                    // The model, its running surface (beam_height_m above its foot) at the line's: seats under straddle beams, a portal over suspended ones.
                    float foot = s[i].Y - type.BeamHeightM;
                    m_Models.Add((pierKey, Place(at, foot, yaw)));
                    AddFeet(PierBucket, type.PierAsset, at, foot, ground, yaw);
                }
                else if (s[i].Station)
                {
                    // Platforms either side of the beams at the cars' floor, under a roof, on columns.
                    float floor = type.Suspended ? s[i].Y - 4.5f : s[i].Y - 0.6f;
                    float roof = type.Suspended ? s[i].Y + 1.5f : s[i].Y + 4.5f;
                    m_Builder.AddBoxAt(StationBucket, at, floor - 0.8f, yaw, new float3(type.StationWidth, 0.8f, type.StationLength));
                    m_Builder.AddBoxAt(StationBucket, at, roof, yaw, new float3(type.StationWidth + 1f, 0.6f, type.StationLength + 1f));
                    for (int end = -1; end <= 1; end += 2)
                    {
                        float3 along = new float3(math.sin(yaw), 0f, math.cos(yaw)) * (type.StationLength * 0.4f) * end;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float3 across = new float3(math.cos(yaw), 0f, -math.sin(yaw)) * (type.StationWidth * 0.5f - 0.8f) * side;
                            m_Builder.AddBoxAt(StationBucket, at + along + across, ground - 0.5f, yaw, new float3(1f, roof - ground + 0.5f, 1f));
                        }
                    }
                }
                else if ((s[i].Pier || low) && !carried && !bridged)
                {
                    if (type.Suspended)
                    {
                        // A portal: two legs and a cross-girder above the beams they hang from.
                        float top = s[i].Y + 1.2f;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float3 across = new float3(math.cos(yaw), 0f, -math.sin(yaw)) * (half + 1.5f) * side;
                            m_Builder.AddBoxAt(PierBucket, at + across, ground - 0.5f, yaw, new float3(0.8f, top - ground + 0.5f, 0.8f));
                        }

                        m_Builder.AddBoxAt(PierBucket, at, s[i].Y + 0.2f, yaw, new float3(type.BeamGaugeM + 4f, 1f, 1f));
                    }
                    else
                    {
                        // A column and a cap carrying both beams.
                        float cap = s[i].Y - BeamDepth - 1f;
                        m_Builder.AddBoxAt(PierBucket, at, ground - 0.5f, yaw, new float3(1.6f, math.max(0.3f, cap - ground + 0.5f), 1.6f));
                        m_Builder.AddBoxAt(PierBucket, at, cap, yaw, new float3(type.BeamGaugeM + 2f, 1f, 1.6f));
                    }
                }

                bool both = carried && carriedBefore;
                carriedBefore = carried;
                if (i == 0 || i <= shared || both)
                {
                    continue;
                }

                // The two beams from the point before to this one.
                MonorailSupport a = s[i - 1], b = s[i];
                float2 dir = math.normalizesafe(new float2(b.X - a.X, b.Z - a.Z));
                float3 right = new float3(dir.y, 0f, -dir.x) * half;
                float depth = LineBridges.BeamDepthAt(bridges, covered - math.distance(new float2(a.X, a.Z), new float2(b.X, b.Z)) * 0.5f, BeamDepth); // a longer steel beam is deeper (#1765)
                for (int side = -1; side <= 1; side += 2)
                {
                    float3 p0 = new float3(a.X, a.Y, a.Z) + right * side;
                    float3 p1 = new float3(b.X, b.Y, b.Z) + right * side;
                    var down = new float3(0f, depth * 0.5f, 0f);
                    m_Builder.AddSpan(BeamBucket, p0, p1, 0.45f, false);
                    m_Builder.AddSpan(BeamBucket, p0 - down, p1 - down, depth * 0.5f, true);
                }
            }
        }

        /// <summary>
        /// A switch (issue #1145) as shapes: a branch's moving beam section
        /// on each beam with its drive beside it (a housing round the rail on
        /// a suspended line); a crossover's section from one beam to the
        /// other, its drive and a pier; a suspended line's turning loop, round
        /// on portals, joined to the ends of the beams.
        /// </summary>
        void AddSwitch(MonorailType type, in MonorailSwitch w)
        {
            float half = type.BeamGaugeM * 0.5f, length = type.SwitchLengthM;
            var at = new float3(w.X, w.Y, w.Z);
            var forward = new float3(math.sin(w.Yaw), 0f, math.cos(w.Yaw));
            var right = new float3(forward.z, 0f, -forward.x);
            float ground = MapSession.HasMap ? MapSession.GroundHeight(w.X, w.Z) : 0f;
            var down = new float3(0f, BeamDepth * 0.5f, 0f);
            switch (w.Kind)
            {
                case MonorailSwitchKind.Branch:
                case MonorailSwitchKind.ThreeWay:   // the second branch's section, swinging to the other side over the first's (#1145)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 beam = at + right * (half * side);
                        if (type.Suspended)
                        {
                            m_Builder.AddBoxAt(PierBucket, beam, w.Y - 0.3f, w.Yaw, new float3(1.4f, 2.2f, length));
                            continue;
                        }

                        // The moving section, a little wider and deeper than the beam, angled a touch toward the branch, on its drive.
                        float3 swing = right * (w.Side * 0.6f);
                        m_Builder.AddSpan(BeamBucket, beam - forward * (length * 0.5f), beam + forward * (length * 0.5f) + swing, 0.6f, false);
                        m_Builder.AddSpan(BeamBucket, beam - forward * (length * 0.5f) - down, beam + forward * (length * 0.5f) + swing - down, BeamDepth * 0.6f, true);
                        m_Builder.AddBoxAt(PierBucket, beam + right * (side * 1.4f), w.Y - BeamDepth - 1.2f, w.Yaw, new float3(1.2f, 1f, length * 0.6f));
                    }

                    m_Builder.AddBoxAt(PierBucket, at, ground - 0.5f, w.Yaw, new float3(2.2f, w.Y - BeamDepth - 1.2f - ground + 0.5f, 2.2f));
                    break;
                case MonorailSwitchKind.Crossover:
                {
                    float3 from = at - forward * (length * 0.5f) - right * half, to = at + forward * (length * 0.5f) + right * half;
                    m_Builder.AddSpan(BeamBucket, from, to, type.Suspended ? 0.35f : 0.6f, false);
                    m_Builder.AddSpan(BeamBucket, from - down, to - down, BeamDepth * 0.5f, true);
                    m_Builder.AddBoxAt(PierBucket, at, w.Y - BeamDepth - 1.2f, w.Yaw, new float3(type.BeamGaugeM + 1f, 1f, 2f));
                    if (!type.Suspended && w.Y > ground)   // none in a tunnel (#1679)
                    {
                        m_Builder.AddBoxAt(PierBucket, at, ground - 0.5f, w.Yaw, new float3(1.8f, w.Y - BeamDepth - 1.2f - ground + 0.5f, 1.8f));
                    }

                    break;
                }

                case MonorailSwitchKind.Loop:
                {
                    // The loop's centre is beyond the station: round from one beam's end at the platform to the other's, the near side open.
                    float r = type.LoopRadiusM;
                    float3 stationEnd = at - forward * r;
                    const int Steps = 24;
                    float3 Ring(int k)
                    {
                        float a = k * 2f * math.PI / Steps;
                        return at + (forward * math.cos(a) + right * math.sin(a)) * r;
                    }

                    for (int k = -Steps / 2 + 1; k < Steps / 2 - 1; k++)
                    {
                        m_Builder.AddSpan(BeamBucket, Ring(k + Steps), Ring(k + Steps + 1), 0.45f, false);
                        m_Builder.AddSpan(BeamBucket, Ring(k + Steps) - down, Ring(k + Steps + 1) - down, BeamDepth * 0.5f, true);
                    }

                    for (int side = -1; side <= 1; side += 2)
                    {
                        float3 a = stationEnd + right * (half * side), b = Ring(side > 0 ? Steps / 2 - 1 : Steps / 2 + 1);
                        m_Builder.AddSpan(BeamBucket, a, b, 0.45f, false);
                        m_Builder.AddSpan(BeamBucket, a - down, b - down, BeamDepth * 0.5f, true);
                    }

                    // Portals over the loop, as along the line.
                    for (int k = 0; k < Steps; k += 6)
                    {
                        float3 p = Ring(k);
                        m_Builder.AddBoxAt(PierBucket, p, ground - 0.5f, w.Yaw, new float3(0.8f, w.Y + 1.2f - ground + 0.5f, 0.8f));
                    }

                    break;
                }
            }
        }

        void DrawTrains(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            long day = GameCalendar.DayNumber(clock.CalendarMs);
            int minute = (int)((clock.CalendarMs - day * GameCalendar.MsPerDay) / GameCalendar.MsPerMinute);
            double now = clock.Tick / (double)SimConstants.TicksPerSecond;
            foreach (LineView line in m_Lines)
            {
                // The trains run on the movement clock while the line is open, so they go at their true speed beside the traffic.
                if (line.Type.OpenAt(minute))
                {
                    line.Seconds = now;
                }
                else if (line.Stabled)
                {
                    continue;   // closed: its trains stand in its depots (#1145)
                }

                // One car model after another along the train, each on the running surface at its middle, its livery in the line's colour; drawn instanced.
                uint car = KeyOf(line.Type.CarAsset);
                if (car != 0 && AssetModels.TryGet(car, out AssetModel carModel))
                {
                    Material livery = CityMaterials.Lit(line.Colour, 0.3f);
                    int cars = math.max(1, line.Type.CarsPerTrain);
                    for (int t = 0; t < line.Run.Trains; t++)
                    {
                        if (!line.Run.TrainAt(t, line.Seconds, out float x, out float y, out float z, out float yaw))
                        {
                            continue;
                        }

                        Quaternion turn = Quaternion.Euler(0f, math.degrees(yaw), 0f);
                        Vector3 forward = turn * Vector3.forward, middle = new Vector3(x, y, z);
                        for (int c = 0; c < cars; c++)
                        {
                            float along = ((cars - 1) * 0.5f - c) * line.Type.CarLengthM;
                            m_Cars.Add(carModel, Matrix4x4.TRS(middle + forward * along, turn, Vector3.one), livery);
                        }
                    }

                    continue;
                }

                // Until it has loaded, or for a type without one: the whole train as a box in the line's colour.
                var size = new Vector3(3f, 3.4f, line.Type.TrainLengthM);
                float lift = line.Type.Suspended ? -1.5f - size.y * 0.5f : -1.2f + size.y * 0.5f;
                var material = new RenderParams(CityMaterials.Lit(line.Colour, 0.3f));
                int n = 0;
                for (int t = 0; t < line.Run.Trains; t++)
                {
                    if (!line.Run.TrainAt(t, line.Seconds, out float x, out float y, out float z, out float yaw))
                    {
                        continue;
                    }

                    m_Buffer[n++] = Matrix4x4.TRS(new Vector3(x, y + lift, z), Quaternion.Euler(0f, math.degrees(yaw), 0f), size);
                    if (n == Batch)
                    {
                        GraphicsGuard.RenderMeshInstanced(material, m_Cube, 0, m_Buffer, n);
                        n = 0;
                    }
                }

                if (n > 0)
                {
                    GraphicsGuard.RenderMeshInstanced(material, m_Cube, 0, m_Buffer, n);
                }
            }

            DrawStabled(minute);
            m_Cars.Flush();
        }

        /// <summary>While their lines are closed, the trains standing on the depots' stabling beams (#1145).</summary>
        void DrawStabled(int minute)
        {
            foreach (DepotView depot in m_Depots)
            {
                if (depot.Trains <= 0 || depot.Type.OpenAt(minute))
                {
                    continue;
                }

                uint car = KeyOf(depot.Type.CarAsset);
                AssetModel carModel = default;
                bool model = car != 0 && AssetModels.TryGet(car, out carModel);
                Material livery = CityMaterials.Lit(depot.Colour, 0.3f);
                int cars = math.max(1, depot.Type.CarsPerTrain);
                var size = new Vector3(3f, 3.4f, depot.Type.TrainLengthM);
                float lift = depot.Type.Suspended ? -1.5f - size.y * 0.5f : -1.2f + size.y * 0.5f;
                for (int t = 0; t < depot.Trains; t++)
                {
                    (float3 at, float yaw) = depot.Bays[t];
                    Quaternion turn = Quaternion.Euler(0f, math.degrees(yaw), 0f);
                    if (model)
                    {
                        Vector3 forward = turn * Vector3.forward, middle = new Vector3(at.x, at.y, at.z);
                        for (int c = 0; c < cars; c++)
                        {
                            float along = ((cars - 1) * 0.5f - c) * depot.Type.CarLengthM;
                            m_Cars.Add(carModel, Matrix4x4.TRS(middle + forward * along, turn, Vector3.one), livery);
                        }
                    }
                    else
                    {
                        Graphics.RenderMesh(new RenderParams(livery), m_Cube, 0, Matrix4x4.TRS(new Vector3(at.x, at.y + lift, at.z), turn, size));
                    }
                }
            }
        }
    }
}
