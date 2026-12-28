using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws car parks, bus depots and stops with their models from the
    /// starter pack (<see cref="AssetModels"/>; a box until a model has
    /// loaded, or where it cannot be), and the cars parked
    /// on the kerbs and in surface car parks: the catalog's car models
    /// (<see cref="Traffic.TrafficPresenter.ModelsFor"/>, as the traffic draws), one
    /// picked for each bay so it keeps its look, a box while none is loaded.
    /// Reads the simulation only.
    /// </summary>
    public sealed partial class TransportView : MonoBehaviour
    {
        const int Batch = 1023;

        static readonly Color ParkedColor = new(0.55f, 0.58f, 0.62f);
        static readonly Color FallbackColor = new(0.6f, 0.6f, 0.62f);

        readonly List<(Vector3 position, float yaw, string type, float platformEdge)> m_Facilities = new();

        /// <summary>
        /// Which of <see cref="m_Facilities"/> are stops beside tram track, with their form and, for a cape, its
        /// width across the street (#1262): drawn as <see cref="TramStopModel"/> or a model of their form.
        /// </summary>
        readonly Dictionary<int, (Core.Transit.TramStopForm form, float depth, float length, float lean, float lift)> m_TramStops = new();

        /// <summary>
        /// The other forms of tram stop (#1262, <see cref="Core.Transit.TramStops.Layout"/>): the kerbside stop's
        /// shelter, totem and sign on the pavement; the boarding cape's raised slab, made <see cref="CapeModelDepth"/>
        /// deep and drawn stretched across to the track, the kerbside stop's furniture on it; the central platform.
        /// </summary>
        public const string KerbsideStopModel = "core.europe-transit/tram-stop-kerbside", CapeModel = "core.europe-transit/tram-stop-cape",
            CentralStopModel = "core.europe-transit/tram-stop-central";

        /// <summary>How deep the cape's slab model is made, metres, and how high (its furniture stands on it).</summary>
        const float CapeModelDepth = 1f, CapeHeight = 0.3f;

        /// <summary>How deep the island's and the central platform's models are, metres.</summary>
        const float IslandModelDepth = 3f;

        /// <summary>How far under a platform's model the paving that lengthens it lies, metres (#1322): enough for neither to flicker.</summary>
        const float UnderModel = 0.01f;

        /// <summary>How far in from the cape's pavement end the furniture on it stands, metres.</summary>
        const float CapeFurnitureIn = 1.2f;

        /// <summary>How long the furniture on a cape is (the kerbside stop's model), and the share of the cape's slab that is level between its ramps: on a short drawn cape it is made shorter to stand on it.</summary>
        const float FurnitureMetres = 12f, CapeLevelShare = 0.8f;

        /// <summary>The road network the tram stops' forms were read on: a road edit can change them.</summary>
        uint m_FormRoads = uint.MaxValue;

        /// <summary>
        /// The tram stop's platform with its shelter (#436), drawn for a stop
        /// beside tram track; the taxi rank's shelter and sign, on the pavement
        /// at each taxi rank's kerb (#436, <see cref="Core.Transit.TaxiRank"/>).
        /// </summary>
        public const string TramStopModel = "core.europe-transit/tram-stop", TaxiRankModel = "core.europe-transit/taxi-rank";

        /// <summary>How far along the rank's kerb from its first bay the shelter stands, and how far from the kerb lane's middle when no pavement is known, metres.</summary>
        const float RankAlong = 2f, RankAside = 2.6f;
        readonly List<Matrix4x4> m_Parked = new();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[Batch];
        Mesh m_Cube;
        uint m_Version = uint.MaxValue;

        /// <summary>Rail stations' platform sections and the canopies over them, laid along their track (#1121), and the road network and map they were laid on.</summary>
        readonly List<Matrix4x4> m_Platforms = new(), m_Canopies = new();
        uint m_PlatformRoads = uint.MaxValue;
        int m_DrawnPlatforms = -1;
        TerrainMap m_PlatformMap;

        static readonly List<(float x, float z)> s_PlatformMiddles = new();

        /// <summary>The middle of every platform section laid now, on the ground plane: where trains open their doors (#1192, <c>ModelMotion.PlatformSideAt</c>).</summary>
        public static IReadOnlyList<(float x, float z)> PlatformMiddles => s_PlatformMiddles;

        /// <summary>Counts up each time the platforms are laid again, so a reader of <see cref="PlatformMiddles"/> knows its answers are stale.</summary>
        public static int PlatformVersion { get; private set; }

        /// <summary>The car models parked cars are drawn as, for <see cref="m_CarsFor"/> and <see cref="m_CarsSide"/>.</summary>
        CatalogAsset[] m_CarModels = System.Array.Empty<CatalogAsset>();
        CatalogAsset[] m_MotorcycleModels = System.Array.Empty<CatalogAsset>();
        int m_CarsFor = -1;
        Core.Setup.TrafficSide m_CarsSide;

        void Awake()
        {
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            uint version = TransportEditor.Version(em);
            uint roads = Simulation.Roads.RoadNetworkEditor.GetVersion(em);
            bool platforms = version != m_Version || roads != m_PlatformRoads || MapSession.Current != m_PlatformMap
                || PlatformView.Version != m_DrawnPlatforms; // the station tool's platforms (#1389)
            if (version != m_Version || roads != m_FormRoads)
            {
                m_Version = version;
                m_FormRoads = roads;
                m_Facilities.Clear();
                m_TramStops.Clear();
                Dictionary<Entity, float> trams = null; // the longest at each stop (#1322)
                HashSet<Entity> converted = Simulation.Stations.LegacyStations.ConvertedFacilities(em); // old stations rebuilt from parts: no old building (#1396)
                converted.UnionWith(Simulation.Freight.YardConversion.ConvertedFacilities(em)); // nor of old freight yards (#1363)
                foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
                {
                    if (converted.Contains(e)) continue;
                    TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                    if (type != null && type.IsUndergroundStation)
                    {
                        // Underground (issue #203): only its stair heads show at street level; the box is in the underground view.
                        if (em.HasBuffer<Simulation.Underground.StationEntrance>(e))
                        {
                            foreach (Simulation.Underground.StationEntrance x in em.GetBuffer<Simulation.Underground.StationEntrance>(e, true))
                            {
                                m_Facilities.Add((x.Position, math.degrees(x.Yaw), f.Type.ToString(), -1f));
                            }
                        }

                        continue;
                    }

                    m_Facilities.Add((f.Position, math.degrees(f.Yaw), f.Type.ToString(), -1f));
                    // A stop beside tram track is a tram stop: drawn as one (#436), of its form (#1262).
                    if (type != null && type.Kind == TransportFacilityKind.BusStop && !type.OffStreet && TransportEditor.BesideTramTrack(em, e))
                    {
                        Core.Transit.TramStopLayout layout = TransportEditor.StopLayout(em, e, out Entity street, out float along);
                        float length = Core.Transit.TramStops.PlatformMetres;
                        if (layout != null && !Core.Transit.TramStops.BusesCall(layout.Form))
                        {
                            length = TransportEditor.PlatformLength(em, e, street, along, trams ??= TransportEditor.LongestTrams(em));
                        }

                        // A drawn platform with a height is drawn with its road (#1561): the model stands on it.
                        float lift = TransportEditor.IsDrawnStreetStop(em, e) && !Simulation.Roads.RoadNetworkEditor.IsLandmarkDeck(em, em.GetComponentData<StreetStop>(e).Segment)
                            ? Core.Transit.StreetStopDrawing.ModelLift(TransportEditor.StopLookOf(em, e), CapeHeight) : 0f;
                        m_TramStops[m_Facilities.Count - 1] = layout != null
                            ? (layout.Form, math.abs(layout.Far - layout.Near), length, Lean(em, street, along, f.Yaw, length), lift)
                            : (Core.Transit.TramStopForm.Pavement, 0f, length, 0f, 0f);
                    }
                    else if (TransportEditor.OnBusMedian(em, e) && !Simulation.Roads.RoadNetworkEditor.IsLandmarkDeck(em, em.GetComponentData<StreetStop>(e).Segment))
                    {
                        // Buses' own island or median (#1561): its platform is drawn with its road too, and the bus stop stands on it.
                        Vector3 on = (Vector3)f.Position + Vector3.up * Core.Transit.StreetStopDrawing.ModelLift(TransportEditor.StopLookOf(em, e), 0f);
                        m_Facilities[m_Facilities.Count - 1] = (on, math.degrees(f.Yaw), f.Type.ToString(), -1f);
                    }
                }

                // The stairs of stops in tunnels (#1679), as an underground station's.
                string stairs = null;
                foreach (TransportFacilityType t in TransportCatalog.Types)
                {
                    if (t.IsUndergroundStation) { stairs = t.Id; break; }
                }

                foreach (Entity hall in Simulation.Underground.TunnelHallEditor.All(em))
                {
                    foreach (Simulation.Underground.StationEntrance x in em.GetBuffer<Simulation.Underground.StationEntrance>(hall, true))
                    {
                        if (stairs != null) m_Facilities.Add((x.Position, math.degrees(x.Yaw), stairs, -1f));
                    }
                }
            }

            if (platforms)
            {
                // The platforms follow the track: laid again when the railways change, or the map (#1121).
                m_PlatformRoads = roads;
                m_PlatformMap = MapSession.Current;
                m_DrawnPlatforms = PlatformView.Version;
                LayPlatforms(em);
            }

            DrawPlatforms();
            DrawAirlocks();
            for (int i = 0; i < m_Facilities.Count; i++)
            {
                (Vector3 position, float yaw, string typeId, float _) = m_Facilities[i];
                if (m_TramStops.TryGetValue(i, out var tram) && DrawTramStop(position, yaw, tram.form, tram.depth, tram.length, tram.lean, tram.lift)) continue;
                DrawFacility(position, yaw, TransportCatalog.Type(typeId));
            }

            DrawParked(TransportSystem.Of(world), em);
        }

        /// <summary>
        /// A tram stop of its form (#1262), its front (+Z) towards the track: false when its model has not
        /// loaded, for the box to stand in. A form whose own model is missing is drawn as the island platform.
        /// One longer than its model (#1322) has its raised paving stretched to <paramref name="length"/>:
        /// a cape is that paving, an island or a central platform keeps its model in the middle of it.
        /// One drawn shorter than its model has the model shortened (<see cref="Core.Transit.TramStops.ModelShare"/>).
        /// </summary>
        static bool DrawTramStop(Vector3 position, float yaw, Core.Transit.TramStopForm form, float depth, float length, float lean, float lift = 0f)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, lean);
            float share = Core.Transit.TramStops.ModelShare(length);
            if (lift != 0f) return DrawOnPlatform(position + Vector3.up * lift, turn, form, depth, length, share);
            switch (form)
            {
                case Core.Transit.TramStopForm.Kerbside:
                    return DrawLeaning(KerbsideStopModel, position, turn) || DrawLeaning(TramStopModel, position, turn);
                case Core.Transit.TramStopForm.CentralPlatform:
                    // A tactile strip along each track: two halves back to back.
                    float half = math.min(depth, Core.Transit.TramStops.CentralPlatformMetres) * 0.5f;
                    Vector3 aside = turn * Vector3.forward * (half * 0.5f - UnderModel);
                    DrawLonger(position + aside, turn, half, length);
                    DrawLonger(position - aside, turn * Quaternion.Euler(0f, 180f, 0f), half, length);
                    return DrawLeaning(CentralStopModel, position, turn, share) || DrawLeaning(TramStopModel, position, turn, share);
                case Core.Transit.TramStopForm.Cape:
                    CatalogAsset slab = AssetCatalog.Current?.Find(CapeModel);
                    if (slab == null || depth <= 0f)
                    {
                        return DrawLeaning(TramStopModel, position, turn, share);
                    }

                    if (!AssetModels.Draw(slab.Key, Matrix4x4.TRS(position, turn, new Vector3(length / Core.Transit.TramStops.PlatformMetres, 1f, depth / CapeModelDepth))))
                    {
                        return false;
                    }

                    // The shelter, totem and sign on the cape, near its pavement end.
                    Vector3 back = position - turn * Vector3.forward * math.max(0f, depth * 0.5f - CapeFurnitureIn) + turn * Vector3.up * CapeHeight;
                    DrawLeaning(KerbsideStopModel, back, turn, math.min(1f, length * CapeLevelShare / FurnitureMetres));
                    return true;
                case Core.Transit.TramStopForm.Pavement:
                    return AssetModels.Draw(TramStopModel, position, yaw);
                default:
                    DrawLonger(position, turn, depth, length);
                    return DrawLeaning(TramStopModel, position, turn, share);
            }
        }

        /// <summary>
        /// A stop whose platform is drawn with its road at the stop's own height (#1561, <c>StreetStopDrawing</c>): the
        /// model lifted so its shelter, signs and tactile strips stand on that platform, its own paving just under the top
        /// and within the sides; at a cape only what stands on it.
        /// </summary>
        static bool DrawOnPlatform(Vector3 position, Quaternion turn, Core.Transit.TramStopForm form, float depth, float length, float share)
        {
            if (form == Core.Transit.TramStopForm.Cape)
            {
                Vector3 back = position - turn * Vector3.forward * math.max(0f, depth * 0.5f - CapeFurnitureIn) + turn * Vector3.up * CapeHeight;
                return DrawLeaning(KerbsideStopModel, back, turn, math.min(1f, length * CapeLevelShare / FurnitureMetres));
            }

            string id = form == Core.Transit.TramStopForm.CentralPlatform && AssetCatalog.Current?.Find(CentralStopModel) != null ? CentralStopModel : TramStopModel;
            CatalogAsset model = AssetCatalog.Current?.Find(id);
            float across = depth > 0f ? math.min(1f, (depth - 2f * UnderModel) / IslandModelDepth) : 1f;
            return model != null && AssetModels.Draw(model.Key, Matrix4x4.TRS(position, turn, new Vector3(share, 1f, across)));
        }

        /// <summary>The raised paving of a platform longer than its model, under the model; nothing for one no longer.</summary>
        static void DrawLonger(Vector3 position, Quaternion turn, float depth, float length)
        {
            if (length <= Core.Transit.TramStops.PlatformMetres + 0.01f || depth <= 0f) return;
            CatalogAsset slab = AssetCatalog.Current?.Find(CapeModel);
            if (slab == null) return;
            AssetModels.Draw(slab.Key, Matrix4x4.TRS(position - turn * Vector3.up * UnderModel, turn,
                new Vector3(length / Core.Transit.TramStops.PlatformMetres, 1f, (depth - 2f * UnderModel) / CapeModelDepth)));
        }

        /// <summary>How long a stop on the pavement is taken to be when its street's slope is measured, metres; a longer platform leans with all of it.</summary>
        const float LeanOver = 20f;

        /// <summary>How far a platform leans with its street, degrees about its front (#1328).</summary>
        static float Lean(EntityManager em, Entity street, float along, float yaw, float length) =>
            math.degrees(math.atan(TransportEditor.SlopeAlong(em, street, along, yaw, length > Core.Transit.TramStops.PlatformMetres ? length : LeanOver)));

        /// <summary>A model leaning with its street, drawn at <paramref name="share"/> of its length along it.</summary>
        static bool DrawLeaning(string fullId, Vector3 position, Quaternion turn, float share = 1f)
        {
            CatalogAsset asset = AssetCatalog.Current?.Find(fullId);
            return asset != null && AssetModels.Draw(asset.Key, Matrix4x4.TRS(position, turn, new Vector3(share, 1f, 1f)));
        }

        /// <summary>
        /// Lays every surface rail station's platforms (#1121, <see cref="StationPlatforms"/>):
        /// 20 m sections along the building's front, each beside the railway that runs past
        /// it, at the track's height and grade, with a canopy over the middle third; and
        /// its twin across the line where no other track stands there. A section with no
        /// track beside it is not laid, nor its canopy.
        /// </summary>
        void LayPlatforms(EntityManager em)
        {
            m_Platforms.Clear();
            m_Canopies.Clear();
            ClearAirlocks(); // a vacuum tube station's (#1179, TransportView.Airlocks.cs)
            m_PlatformColumns.Clear();
            foreach ((Vector3 position, float yaw, string typeId, float _) in m_Facilities)
            {
                TransportFacilityType type = TransportCatalog.Type(typeId);
                if (type == null || !(type.PlatformMetres > 0f) || type.IsUndergroundStation) continue;
                if (type.Airlocks > 0) LayAirlocks(em, position, yaw, type);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                float near = type.Depth * 0.5f + TransportFacilityType.PlatformGap + TransportFacilityType.PlatformWidth * 0.5f;
                int sections = StationPlatforms.Sections(type.PlatformMetres);
                for (int i = 0; i < sections; i++)
                {
                    Vector3 middle = position + turn * new Vector3((float)StationPlatforms.SectionAlong(i, sections), 0f, near);
                    bool canopy = StationPlatforms.HasCanopy(i, sections);
                    if (!LaySection(em, middle, position, yaw, Entity.Null, canopy, out Entity track, out Vector3 trackAt)) continue;
                    // Its twin across the line, where no other track stands (each track of an imported railway is its own).
                    Vector3 laid = m_Platforms[m_Platforms.Count - 1].GetColumn(3);
                    Vector3 across = trackAt + (trackAt - laid);
                    LaySection(em, across, across, yaw, track, canopy, out _, out _);
                }
            }

            s_PlatformMiddles.Clear();
            foreach (Matrix4x4 m in m_Platforms)
            {
                Vector4 middle = m.GetColumn(3);
                s_PlatformMiddles.Add((middle.x, middle.z));
            }

            // Underground stations' platforms too (#1192): their boxes hold the platforms the trains stop at.
            var underground = new List<Core.Underground.UndergroundVolume>();
            Simulation.Underground.UndergroundStationEditor.AddPlatformVolumes(em, underground);
            s_PlatformMiddles.AddRange(Core.Underground.UndergroundStations.PlatformSectionMiddles(underground));
            // And the platforms drawn with the station tool (#1389): every 20 m of them, as a section.
            s_PlatformMiddles.AddRange(PlatformView.Middles);

            PlatformVersion++;
        }

        /// <summary>
        /// Lays one platform section whose middle would be at <paramref name="middle"/>, beside the
        /// nearest railway, on its side towards <paramref name="towards"/>. With <paramref name="only"/>
        /// it is laid only beside that track (a twin across it). False when no track serves it.
        /// </summary>
        bool LaySection(EntityManager em, Vector3 middle, Vector3 towards, float yaw, Entity only, bool canopy, out Entity track, out Vector3 trackAt)
        {
            trackAt = default;
            // Far enough to find the track of a platform beside the widest railway.
            const float reach = 30f;
            track = Simulation.Roads.RoadNetworkEditor.FindSegment(em, new float3(middle.x, 0f, middle.z), reach, out float t, Core.Roads.Lanes.TrackNetwork.Rail);
            if (track == Entity.Null || (only != Entity.Null && track != only)) return false;
            Core.Roads.Bezier3 curve = em.GetComponentData<Core.Roads.RoadSegment>(track).Curve;
            float3 at = curve.Position(t), direction = curve.Derivative(t);
            Core.Roads.Lanes.CrossSection section = Core.Roads.SegmentCrossSection.Read(em, track);
            float edge = Core.Roads.Lanes.RailSections.PlatformEdge(section);
            float2 flat = math.normalizesafe(direction.xz), off = new float2(middle.x, middle.z) - at.xz;
            double along = math.dot(off, flat), across = math.abs(flat.x * off.y - flat.y * off.x);
            if (!StationPlatforms.Serves(across, along, edge)) return false;
            if (!StationPlatforms.Beside(at.x, at.y, at.z, direction.x, direction.y, direction.z, towards.x, towards.z, edge, yaw, out StationPlatforms.Placement p)) return false;
            trackAt = new Vector3(at.x, at.y, at.z);
            // Beside a maglev's guideway the platform stands at the cars' floor, over the beam (#1178), on columns where it is in the air.
            float lift = Presentation.Roads.RoadMeshBuilder.IsMaglevGuideway(section) ? Core.Rail.MaglevGuideway.PlatformLift(RailPlatformTop) : 0f;
            Matrix4x4 m = Matrix4x4.TRS(new Vector3((float)p.X, (float)p.Y + lift, (float)p.Z), Quaternion.Euler(0f, (float)p.YawDegrees, (float)p.RollDegrees), Vector3.one);
            m_Platforms.Add(m);
            if (lift > 0f) AddPlatformColumns((float)p.X, (float)p.Y + lift, (float)p.Z, (float)p.YawDegrees);
            if (canopy) m_Canopies.Add(m);
            return true;
        }

        public const string PlatformModel = "core.europe-transit/rail-platform", CanopyModel = "core.europe-transit/platform-canopy";

        /// <summary>The rail platform model's top over its origin, metres (Tools/assets/europe_transit.py RAIL_PLATFORM).</summary>
        const float RailPlatformTop = 0.55f;

        /// <summary>Columns under platforms raised beside a maglev's guideway (#1178), as boxes: one matrix each.</summary>
        readonly List<Matrix4x4> m_PlatformColumns = new();
        static readonly Color PlatformColumnColor = new(0.66f, 0.66f, 0.64f);

        /// <summary>
        /// Two concrete columns under a raised platform section whose top is at <paramref name="top"/>,
        /// down to the ground, where it stands a metre or more over it (an elevated maglev's has no deck under it).
        /// </summary>
        void AddPlatformColumns(float x, float top, float z, float yawDegrees)
        {
            Quaternion turn = Quaternion.Euler(0f, yawDegrees, 0f);
            float bottom = top - RailPlatformTop;
            foreach (float along in new[] { -(float)StationPlatforms.SectionMetres * 0.3f, (float)StationPlatforms.SectionMetres * 0.3f })
            {
                Vector3 at = new Vector3(x, 0f, z) + turn * new Vector3(along, 0f, 0f);
                float ground = MapSession.GroundHeight(at.x, at.z);
                if (bottom - ground < 1f) continue;
                m_PlatformColumns.Add(Matrix4x4.TRS(new Vector3(at.x, (ground + bottom) * 0.5f, at.z), turn, new Vector3(0.8f, bottom - ground + 0.3f, 2.4f)));
            }
        }

        void DrawPlatforms()
        {
            CatalogAsset platform = AssetCatalog.Current?.Find(PlatformModel), canopy = AssetCatalog.Current?.Find(CanopyModel);
            if (platform != null) foreach (Matrix4x4 m in m_Platforms) AssetModels.Draw(platform.Key, m);
            if (canopy != null) foreach (Matrix4x4 m in m_Canopies) AssetModels.Draw(canopy.Key, m);
            if (m_PlatformColumns.Count > 0 && m_Cube != null)
            {
                var parameters = new RenderParams(CityMaterials.Lit(PlatformColumnColor));
                foreach (Matrix4x4 m in m_PlatformColumns) Graphics.RenderMesh(parameters, m_Cube, 0, m);
            }
        }

        void DrawFacility(Vector3 position, float yaw, TransportFacilityType type)
        {

            if (type == null || AssetModels.Draw(type.AssetId, position, yaw))
            {
                return;
            }

            float height = type.Kind == TransportFacilityKind.BusStop ? 2.5f : type.IsUnderground ? 0.2f : 6f;
            Matrix4x4 box = Matrix4x4.TRS(position, Quaternion.Euler(0f, yaw, 0f), Vector3.one)
                            * Matrix4x4.TRS(new Vector3(0f, height * 0.5f, 0f), Quaternion.identity, new Vector3(type.Width, height, type.Depth));
            Graphics.RenderMesh(new RenderParams(CityMaterials.Lit(FallbackColor)), m_Cube, 0, box);
        }

        /// <summary>
        /// One parked car standing on the ground at <paramref name="ground"/>, facing <paramref name="heading"/>:
        /// a car model picked from its place and bay (so it keeps its look while it stays), or a box
        /// of <paramref name="size"/> while none is loaded.
        /// </summary>
        void DrawCar(long placeKey, int bay, Vector3 ground, Quaternion heading, Vector3 size)
        {
            if (m_CarModels.Length > 0)
            {
                uint pick = math.hash(new int3((int)placeKey, (int)(placeKey >> 32), bay));
                CatalogAsset model = m_CarModels[(int)(pick % (uint)m_CarModels.Length)];
                if (AssetModels.Draw(model.Key, ground, heading.eulerAngles.y))
                {
                    return;
                }
            }

            m_Parked.Add(Matrix4x4.TRS(ground + Vector3.up * (size.y * 0.5f), heading, size));
        }

        static readonly Vector3 MotorcycleSize = new(0.7f, 1.1f, 2.1f);

        /// <summary>One parked motorcycle (issue #935), as <see cref="DrawCar"/>.</summary>
        void DrawMotorcycle(long placeKey, int spot, Vector3 ground, Quaternion heading)
        {
            if (m_MotorcycleModels.Length > 0)
            {
                uint pick = math.hash(new int3((int)placeKey, (int)(placeKey >> 32), spot));
                CatalogAsset model = m_MotorcycleModels[(int)(pick % (uint)m_MotorcycleModels.Length)];
                if (AssetModels.Draw(model.Key, ground, heading.eulerAngles.y))
                {
                    return;
                }
            }

            m_Parked.Add(Matrix4x4.TRS(ground + Vector3.up * (MotorcycleSize.y * 0.5f), heading, MotorcycleSize));
        }

        /// <summary>
        /// The motorcycles of a kerb stretch (issue #935): side by side, nose to the kerb, in their own bays from the
        /// start and in cars' bays from the far end; on a pavement one behind the other along its road side.
        /// </summary>
        void DrawMotorcycles(ParkingPlace place, TrafficNetwork network)
        {
            Lane lane = network.Lanes[place.KerbLane];
            Polyline path = lane.Path;
            int per = place.MotorcyclesPerBay;
            for (int i = 0; i < place.MotorcyclesParked; i++)
            {
                int bay = place.Use == BayUse.Motorcycle ? i : place.Capacity - 1 - i / per;
                float d = math.clamp(place.KerbStart + (bay + (i % per + 0.5f) / per) * place.BayMetres, 0f, path.Length);
                float3 p = path.PointAt(d);
                float3 ahead = math.normalizesafe(path.DirectionAt(d) * new float3(1f, 0f, 1f), new float3(0f, 0f, 1f));
                if (place.Pavement && place.DriveLane >= 0 && place.DriveLane < network.Lanes.Count)
                {
                    float3 right = new float3(ahead.z, 0f, -ahead.x);
                    float side = math.dot(network.Lanes[place.DriveLane].Path.PointAt(place.DriveDistance) - p, right) >= 0f ? 1f : -1f;
                    p += right * side * math.max(0f, lane.PavementMetres * 0.5f - 0.6f);
                }

                p = Traffic.TrafficPresenter.OnLane(lane, p, TravelMode.Car); // on the paving of its lane, as the traffic is (#1746)
                float turn = place.Pavement ? 0f : place.BayAngle > 0f && place.Use != BayUse.Motorcycle ? place.BayAngle : 90f;
                DrawMotorcycle(place.Key, i, p, Quaternion.LookRotation(ahead) * Quaternion.Euler(0f, turn, 0f));
            }
        }

        /// <summary>The private cars' models, as the traffic picks them (fitting the road traffic side), again when the catalog or the side changes.</summary>
        void RefreshCarModels()
        {
            Core.Setup.TrafficSide side = Core.Setup.GameSetup.Current?.TrafficSides.Road ?? Core.Setup.TrafficSide.Right;
            if (m_CarsFor == AssetCatalog.Generation && m_CarsSide == side) return;
            m_CarModels = Traffic.TrafficPresenter.ModelsFor(Simulation.Traffic.AgentProfile.Car);
            m_MotorcycleModels = Traffic.TrafficPresenter.ModelsFor(Simulation.Traffic.AgentProfile.Motorcycle);
            m_CarsFor = AssetCatalog.Generation;
            m_CarsSide = side;
        }

        /// <summary>
        /// A taxi rank's shelter and sign on the pavement by its first bay,
        /// facing the kerb: on the walkway the rank is reached by, else beside
        /// the kerb lane on the kerb's side of the traffic.
        /// </summary>
        static void DrawTaxiRank(ParkingPlace place, TrafficNetwork network)
        {
            if (place.KerbLane < 0 || place.KerbLane >= network.Lanes.Count) return;
            Polyline kerb = network.Lanes[place.KerbLane].Path;
            float d = math.clamp(place.KerbStart + RankAlong, 0f, kerb.Length);
            float3 bay = kerb.PointAt(d);
            float3 ahead = kerb.DirectionAt(d);
            float3 at;
            if (place.WalkLane >= 0 && place.WalkLane < network.Lanes.Count && network.Lanes[place.WalkLane].IsWalkway)
            {
                Polyline walk = network.Lanes[place.WalkLane].Path;
                at = walk.PointAt(math.clamp(place.WalkDistance, 0f, walk.Length));
            }
            else
            {
                bool leftHand = Traffic.TrafficPresenter.SidesOfLane(place.KerbLane).Road == Core.Setup.TrafficSide.Left; // #1729
                float3 right = math.normalizesafe(new float3(ahead.z, 0f, -ahead.x));
                at = bay + right * (leftHand ? -RankAside : RankAside);
            }

            float3 toKerb = bay - at;
            if (math.lengthsq(toKerb.xz) < 1e-4f) return;
            at.y = MapSession.GroundHeight(at.x, at.z);
            AssetModels.Draw(TaxiRankModel, at, AssetModels.YawOf(math.normalize(toKerb.xz)));
        }

        void DrawParked(TransportSystem system, EntityManager em)
        {
            ParkingTraffic parking = system?.Parking;
            TrafficNetwork network = parking?.Traffic?.Network;
            if (network == null)
            {
                return;
            }

            m_Parked.Clear();
            RefreshCarModels();
            var size = new Vector3(1.8f, 1.5f, 4.5f);
            foreach (ParkingPlace place in parking.Supply.Places)
            {
                if (place.Use == BayUse.Taxi && place.Kind == ParkingPlaceKind.Kerb && place.Capacity > 0)
                {
                    DrawTaxiRank(place, network);
                }

                if (place.MotorcyclesParked > 0 && place.Kind == ParkingPlaceKind.Kerb && place.KerbLane >= 0 && place.KerbLane < network.Lanes.Count)
                {
                    DrawMotorcycles(place, network);
                }

                if (place.Parked == 0)
                {
                    continue;
                }

                if (place.Kind == ParkingPlaceKind.Kerb && place.KerbLane >= 0 && place.KerbLane < network.Lanes.Count)
                {
                    Lane kerbLane = network.Lanes[place.KerbLane];
                    Polyline path = kerbLane.Path;
                    for (int i = 0; i < place.Parked; i++)
                    {
                        float d = math.min(place.KerbStart + (i + 0.5f) * place.BayMetres, path.Length);
                        float3 p = path.PointAt(d);
                        float3 ahead = path.PointAt(math.min(d + 1f, path.Length)) - path.PointAt(math.max(d - 1f, 0f));
                        p = Traffic.TrafficPresenter.OnLane(kerbLane, p, TravelMode.Car); // on the paving of its lane, as the traffic is (#1746)
                        var heading = Quaternion.LookRotation(new Vector3(ahead.x, 0f, ahead.z).normalized + new Vector3(0f, 0f, 1e-4f)) *
                            Quaternion.Euler(0f, place.BayAngle, 0f);
                        DrawCar(place.Key, i, p, heading, size);
                    }
                }
            }

            // Cars in surface car parks fill the bays from the entrance back.
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.Kind != TransportFacilityKind.SurfaceParking)
                {
                    continue;
                }

                ParkingPlace place = parking.Supply.ByKey((long)Core.Saving.PersistentIds.Of(em, e));
                if (place == null)
                {
                    continue;
                }

                int rows = type.SpacesPerLevel / 2;
                var rotation = Quaternion.Euler(0f, math.degrees(f.Yaw), 0f);
                for (int i = 0; i < place.Parked; i++)
                {
                    int side = i % 2 == 0 ? 1 : -1;
                    int bay = rows - 1 - i / 2;
                    var local = new Vector3(side * 5.5f, 0f, -type.Depth * 0.5f + 1f + (bay + 0.5f) * 2.5f);
                    Vector3 world = (Vector3)f.Position + rotation * local;
                    DrawCar(place.Key, i, world, rotation * Quaternion.Euler(0f, 90f * side, 0f), size);
                }

                // Motorcycles fill the bays nearest the entrance, three to a bay (issue #935).
                for (int i = 0; i < place.MotorcyclesParked; i++)
                {
                    int slot = i / place.MotorcyclesPerBay;
                    int side = slot % 2 == 0 ? 1 : -1;
                    float across = ((i % place.MotorcyclesPerBay + 0.5f) / place.MotorcyclesPerBay - 0.5f) * 2.5f;
                    var local = new Vector3(side * 5.5f, 0f, -type.Depth * 0.5f + 1f + (slot / 2 + 0.5f) * 2.5f + across);
                    DrawMotorcycle(place.Key, i, (Vector3)f.Position + rotation * local, rotation * Quaternion.Euler(0f, 90f * side, 0f));
                }
            }

            var parameters = new RenderParams(CityMaterials.Lit(ParkedColor)) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < m_Parked.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, m_Parked.Count - start);
                m_Parked.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = Rendering.InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }
    }
}
