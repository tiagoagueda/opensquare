using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the airports (issue #219) with the models of core.europe-airports
    /// where their layout puts them (<see cref="AirportLayout.Pieces"/>): the
    /// runway pieces on the runway's grade, everything else on the ground.
    /// An airport still being built (issue #570, <see cref="AirportWorks"/>) is a
    /// fenced site until its opening day: first earthworks (a strip of bare
    /// ground along the runway, earth movers and site cabins), then the paved
    /// runway, taxiways and stands with a mobile crane, cabins and materials
    /// where each building will stand. The taxiways are drawn as one pavement
    /// (AirportView.Paving.cs), the car parks from their own bays and decks
    /// (AirportView.CarParks.cs, issue #1703). The world matrices are rebuilt only
    /// when the airports or a site's stage change. Reads the simulation only.
    /// </summary>
    public sealed partial class AirportView : MonoBehaviour
    {
        /// <summary>How far outside the layout the site fence runs, the fence's height and its panels' length, metres.</summary>
        const float FenceMargin = 40f, FenceHeight = 2f, FencePanel = 3.5f;

        static readonly Color EarthColor = new(0.46f, 0.37f, 0.27f), FenceColor = new(0.72f, 0.74f, 0.7f);

        /// <summary>The plain blocks drawn for airport parts whose models are not there yet (#1415, #1425): pavement, and plant (fuel tanks, bowser bays).</summary>
        static readonly Color PavementColor = new(0.42f, 0.42f, 0.41f), PlantColor = new(0.8f, 0.8f, 0.76f);

        readonly ModelSet m_Models = new ModelSet();
        /// <summary>The runways' painted numbers (issue #1447).</summary>
        static readonly Color PaintColor = new(0.92f, 0.92f, 0.88f);

        readonly List<Matrix4x4> m_Earth = new(), m_Fence = new(), m_Pavement = new(), m_Plant = new(), m_Paint = new();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();
        uint m_Revision = uint.MaxValue;
        int m_Stages = int.MinValue;
        uint m_Terrain = uint.MaxValue;
        AirportBook m_Book;
        AssetCatalog m_Catalog;
        Mesh m_Cube;

        void Awake() => m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportBook book = AirportSystem.Of(world)?.Book;
            if (book == null)
            {
                return;
            }

            int stages = Stages(book) * 2 + (TerminalView.Shown > 0 ? 1 : 0);   // the inside view draws the terminals itself (#1450)
            // Buildings, earthworks and fences stand on the ground: placed again when disasters or terraforming move it (#838).
            uint terrain = MapSession.Current?.DeltaRevision ?? 0;
            if (book != m_Book || book.Revision != m_Revision || AssetCatalog.Current != m_Catalog || stages != m_Stages || terrain != m_Terrain)
            {
                m_Stages = stages;
                m_Terrain = terrain;
                Rebuild(book);
            }

            m_Models.Draw();
            Render(m_Earth, EarthColor);
            Render(m_Fence, FenceColor);
            Render(m_Pavement, PavementColor);
            Render(m_Plant, PlantColor);
            Render(m_Paint, PaintColor);
            DrawPaving();
            DrawCarParks();
        }

        static AirportSiteStage StageOf(Airport a, long day) => AirportWorks.StageOn(day, a.OpensDay,
            OpenSquare.Core.Setup.ConstructionSpeeds.Days(a.Type?.ConstructionDays ?? 1, OpenSquare.Core.Setup.GameSetup.Current.ConstructionSpeed));

        /// <summary>A stamp of every airport's stage today, so a site is drawn again when its works move on.</summary>
        static int Stages(AirportBook book)
        {
            int stamp = 17;
            int speed = OpenSquare.Core.Setup.ConstructionSpeeds.Permille(OpenSquare.Core.Setup.GameSetup.Current.ConstructionSpeed);
            foreach (Airport a in book.All)
            {
                stamp = stamp * 31 + (int)StageOf(a, book.Day);
                if (a.Plan == null) continue;
                foreach (AirportPart p in a.Plan.Parts) stamp = stamp * 31 + (int)AirportWorks.StageOf(p, book.Day, speed);
            }

            return stamp;
        }

        uint Key(string fullId)
        {
            if (!m_Keys.TryGetValue(fullId, out uint key))
            {
                key = m_Catalog?.Find(fullId)?.Key ?? 0;
                m_Keys[fullId] = key;
            }

            return key;
        }

        void Rebuild(AirportBook book)
        {
            m_Book = book;
            m_Revision = book.Revision;
            m_Catalog = AssetCatalog.Current;
            m_Keys.Clear();
            m_Models.Clear();
            m_Earth.Clear();
            m_Fence.Clear();
            m_Pavement.Clear();
            m_Plant.Clear();
            m_Paint.Clear();
            m_EdgeLights.Clear();
            ClearCarParks();
            foreach (Paved p in m_Paved.Values) p.Used = false;
            int speed = OpenSquare.Core.Setup.ConstructionSpeeds.Permille(OpenSquare.Core.Setup.GameSetup.Current.ConstructionSpeed);
            var sites = new HashSet<int>();
            foreach (Airport a in book.All)
            {
                sites.Clear();
                // An airport of parts is drawn whole, each part at its own stage (#1415).
                AirportLayout layout = a.WholeLayout;
                if (layout == null) continue;
                AirportSiteStage stage = StageOf(a, book.Day);
                int site = 0;
                foreach (AirportPiece p in layout.Pieces)
                {
                    if (p.Kind == AirportPieceKind.Taxiway) continue;   // Pave
                    AirportPart part = a.Plan != null && p.PartId != 0 ? a.Plan.Find(p.PartId) : null;
                    AirportSiteStage at = part != null ? AirportWorks.StageOf(part, book.Day, speed) : stage;
                    float y = p.OnRunway ? layout.RunwayHeightAt(p) : MapSession.HasMap ? MapSession.GroundHeight(p.X, p.Z) : a.Runway.Elevation;
                    if (AirportWorks.IsSiteOf(at, p.Kind))
                    {
                        // A cargo part is many pieces (#1421): one site for all of them.
                        if (part != null && AirportCargo.Is(part.Kind) && !sites.Add(part.Id)) continue;
                        AddBuildingSite(new Vector3(p.X, y, p.Z), p.YawDeg, site++);
                        continue;
                    }

                    if (!AirportWorks.Shows(at, p.Kind) || (at == AirportSiteStage.Open && TerminalView.Hides(a, part))) continue;
                    Quaternion turn = Quaternion.Euler(0f, p.YawDeg, 0f);
                    uint key = Key(p.AssetId);
                    if (key == 0 && p.Kind == AirportPieceKind.CarPark && part != null)
                    {
                        AddCarPark(a, part, y);
                        continue;
                    }

                    if (key == 0)
                    {
                        (float sx, float sz, float sh) = AirportPartCatalog.SlabOf(p, part);
                        if (sh <= 0f) continue;
                        List<Matrix4x4> into = p.Kind == AirportPieceKind.FuelFarm || p.Kind == AirportPieceKind.BowserBay ||
                            p.Kind == AirportPieceKind.CargoBuilding || p.Kind == AirportPieceKind.TruckDock || p.Kind == AirportPieceKind.HighBay ? m_Plant : m_Pavement;
                        into.Add(Matrix4x4.TRS(new Vector3(p.X, y + sh * 0.5f, p.Z), turn, new Vector3(sx, sh, sz)));
                        continue;
                    }

                    m_Models.Add(key, Matrix4x4.TRS(new Vector3(p.X, y, p.Z), turn, new Vector3(p.ScaleX, 1f, p.ScaleZ)));
                }

                Pave(a, layout, stage, book.Day, speed);
                AddDesignators(a, layout, stage, book.Day, speed);
                if (stage == AirportSiteStage.Open) continue;
                if (stage == AirportSiteStage.Earthworks) AddEarthworks(a);
                AddFence(a, layout);
            }

            ForgetUnpaved();
        }

        /// <summary>Each runway end's number and letter painted on the runway (issue #1447, <see cref="RunwayMarks"/>), once the runway is paved.</summary>
        void AddDesignators(Airport a, AirportLayout layout, AirportSiteStage stage, long day, int speed)
        {
            const float thick = 0.02f, above = 0.06f;
            foreach (RunwayStroke s in RunwayMarks.Designators(layout))
            {
                LaidRunway r = layout.Runways[s.Runway];
                AirportSiteStage at = r.Part != null ? AirportWorks.StageOf(r.Part, day, speed) : stage;
                if (!AirportWorks.Shows(at, AirportPieceKind.RunwaySection)) continue;
                var from = new float2(s.Line.X0, s.Line.Z0);
                float2 d = new float2(s.Line.X1, s.Line.Z1) - from, middle = from + d * 0.5f;
                // Each stroke half its width longer at both ends, so corners close.
                m_Paint.Add(Matrix4x4.TRS(new Vector3(middle.x, s.Elevation + above, middle.y), Quaternion.Euler(0f, math.degrees(math.atan2(d.x, d.y)), 0f),
                    new Vector3(s.WidthM, thick, math.length(d) + s.WidthM)));
            }
        }

        /// <summary>The kit at a building's place while it rises: a mobile crane, two cabins and materials, turned with the building.</summary>
        void AddBuildingSite(Vector3 at, float yaw, int index)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            void Put(string id, Vector3 offset, float extraYaw)
            {
                uint key = Key(SiteStages.KitPackage + "/" + id);
                if (key == 0) return;
                Vector3 p = at + turn * offset;
                if (MapSession.HasMap) p.y = MapSession.GroundHeight(p.x, p.z);
                m_Models.Add(key, p, yaw + extraYaw);
            }

            Put(SiteStages.MobileCraneAsset, Vector3.zero, 30f * (index % 3));
            Put(SiteStages.Cabin, new Vector3(-12f, 0f, -10f), 90f);
            Put(SiteStages.Cabin, new Vector3(-12f, 0f, -16.5f), 90f);
            Put(index % 2 == 0 ? SiteStages.Bricks : SiteStages.Rebar, new Vector3(10f, 0f, -8f), 0f);
            if (index % 2 == 1) Put(SiteStages.MixerAsset, new Vector3(14f, 0f, 6f), 90f);
        }

        /// <summary>The runway's line graded to bare earth, with earth movers along it and the site cabins at its middle.</summary>
        void AddEarthworks(Airport a)
        {
            AirportRunway r = a.Runway;
            float h = math.radians(r.HeadingDeg);
            var along = new Vector3(math.sin(h), 0f, math.cos(h));
            var right = new Vector3(along.z, 0f, -along.x);
            var centre = new Vector3(r.CentreX, r.Elevation, r.CentreZ);
            Quaternion turn = Quaternion.Euler(0f, r.HeadingDeg, 0f);
            m_Earth.Add(Matrix4x4.TRS(centre + Vector3.up * 0.05f, turn, new Vector3(r.WidthM * 2f, 0.3f, r.LengthM)));
            uint excavator = Key(SiteStages.KitPackage + "/" + SiteStages.ExcavatorAsset), mixer = Key(SiteStages.KitPackage + "/" + SiteStages.MixerAsset);
            uint cabin = Key(SiteStages.KitPackage + "/" + SiteStages.Cabin);
            for (float d = -r.LengthM * 0.4f; d <= r.LengthM * 0.4f; d += r.LengthM * 0.2f)
            {
                Vector3 p = centre + along * d + right * (r.WidthM * 0.3f);
                if (MapSession.HasMap) p.y = MapSession.GroundHeight(p.x, p.z);
                if (excavator != 0) m_Models.Add(excavator, p, r.HeadingDeg + 70f);
                Vector3 q = centre + along * (d + r.LengthM * 0.05f) - right * (r.WidthM * 0.4f);
                if (MapSession.HasMap) q.y = MapSession.GroundHeight(q.x, q.z);
                if (mixer != 0) m_Models.Add(mixer, q, r.HeadingDeg);
            }

            for (int i = 0; i < 3; i++)
            {
                Vector3 p = centre + right * (a.Side * (r.WidthM + 30f)) + along * (i * 6.5f);
                if (MapSession.HasMap) p.y = MapSession.GroundHeight(p.x, p.z);
                if (cabin != 0) m_Models.Add(cabin, p, r.HeadingDeg);
            }
        }

        /// <summary>A site fence round the whole layout, square to the runway, in panels standing on the ground.</summary>
        void AddFence(Airport a, AirportLayout layout)
        {
            float minA = float.MaxValue, maxA = float.MinValue, minC = float.MaxValue, maxC = float.MinValue;
            foreach (AirportPiece p in layout.Pieces)
            {
                minA = math.min(minA, p.Along);
                maxA = math.max(maxA, p.Along);
                minC = math.min(minC, p.Across);
                maxC = math.max(maxC, p.Across);
            }

            if (minA > maxA) return;
            // In the layout's own frame (along the runway from its middle, across towards the terminal).
            float2 Corner(float u, float v)
            {
                (float x, float z) = layout.Point(u, v);
                return new float2(x, z);
            }

            float a0 = minA - FenceMargin, a1 = maxA + FenceMargin, c0 = minC - FenceMargin, c1 = maxC + FenceMargin;
            AddFenceSide(Corner(a0, c0), Corner(a1, c0));
            AddFenceSide(Corner(a1, c0), Corner(a1, c1));
            AddFenceSide(Corner(a1, c1), Corner(a0, c1));
            AddFenceSide(Corner(a0, c1), Corner(a0, c0));
        }

        void AddFenceSide(float2 from, float2 to)
        {
            float length = math.distance(from, to);
            int panels = math.max(1, (int)math.ceil(length / FencePanel));
            float2 d = (to - from) / panels;
            Quaternion turn = Quaternion.Euler(0f, math.degrees(math.atan2(d.x, d.y)), 0f);
            float panel = math.length(d);
            for (int i = 0; i < panels; i++)
            {
                float2 m = from + d * (i + 0.5f);
                float y = MapSession.HasMap ? MapSession.GroundHeight(m.x, m.y) : 0f;
                m_Fence.Add(Matrix4x4.TRS(new Vector3(m.x, y + FenceHeight * 0.5f, m.y), turn, new Vector3(0.05f, FenceHeight, panel)));
            }
        }

        void Render(List<Matrix4x4> matrices, Color color) => Render(matrices, CityMaterials.Lit(color));

        void Render(List<Matrix4x4> matrices, Material material)
        {
            if (matrices.Count == 0 || m_Cube == null) return;
            var parameters = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < matrices.Count; start += m_Buffer.Length)
            {
                int count = Mathf.Min(m_Buffer.Length, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }
    }
}
