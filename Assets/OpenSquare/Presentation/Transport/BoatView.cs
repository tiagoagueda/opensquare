using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Shipping;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the boats on the water (issue #214, <see cref="ShippingSession.Traffic"/>):
    /// each with its type's vehicle model where there is one, otherwise as a
    /// plain hull and superstructure of its size, coloured by what it is for,
    /// afloat on the water (the sea at the tide's height now). Near its berth a
    /// ship is drawn by <see cref="ShipCourses"/>. Reads the simulation only.
    /// </summary>
    public sealed class BoatView : MonoBehaviour
    {
        static readonly Color[] HullColours =
        {
            new(0.92f, 0.92f, 0.9f),   // pleasure
            new(0.85f, 0.22f, 0.18f),  // ferry
            new(0.2f, 0.32f, 0.55f),   // cargo
            new(0.96f, 0.96f, 0.96f),  // cruise
            new(0.18f, 0.45f, 0.35f),  // fishing
            new(0.95f, 0.55f, 0.1f),   // service
        };

        static readonly Color DeckColour = new(0.8f, 0.78f, 0.72f);

        Mesh m_Cube;

        void Awake()
        {
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        void LateUpdate()
        {
            if (!MapSession.HasMap || !ShippingSession.HasNetwork)
            {
                return;
            }

            TerrainMap map = MapSession.Current;
            float sea = TideClock.SeaLevelNow(map.Definition);
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            System.Collections.Generic.List<CanalBridgeShape> bridges = world != null && world.IsCreated ? CanalBridgeLines.Shapes(world.EntityManager) : null;
            Core.Transit.SeaFreightFleet ships = world != null && world.IsCreated ? world.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>()?.Freight?.Sea : null;
            foreach (Boat boat in ShippingSession.Traffic.Boats)
            {
                BoatType type = boat.Type;
                if (type == null)
                {
                    continue;
                }

                // Near its berth a ship turns and lies alongside (#2127); elsewhere it is on its course.
                if (!ShipCourses.TryBoat(boat, ships, out System.Numerics.Vector2 p, out System.Numerics.Vector2 h))
                {
                    p = boat.Position;
                    h = boat.Heading;
                }

                var xz = new float2(p.X, p.Y);
                float surface = map.WaterSurfaceAt(xz);
                float y = float.IsNaN(surface) || map.Definition.IsTidal(surface) ? sea : surface;
                if (float.IsNaN(surface) && world != null && world.IsCreated)
                {
                    // In a canal tunnel (#1679) the water is the tunnel's own.
                    float inside = CanalTunnelLines.WaterAt(world.EntityManager, xz);
                    if (!float.IsNaN(inside)) y = inside;
                }

                if (bridges != null)
                {
                    // On a canal bridge (#1765) it is the trough's, whatever water lies below.
                    float over = CanalBridgeLines.WaterUnder(bridges, boat);
                    if (!float.IsNaN(over)) y = over;
                }

                float yaw = AssetModels.YawOf(new float2(h.X, h.Y));
                var at = new Vector3(p.X, y, p.Y);
                if (type.Model != null && AssetModels.Draw(type.Model, at, yaw))
                {
                    continue;
                }

                DrawHull(type, at, yaw);
            }
        }

        void DrawHull(BoatType type, Vector3 at, float yaw)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            Color hull = HullColours[math.clamp((int)type.Kind, 0, HullColours.Length - 1)];
            float freeboard = math.clamp(type.LengthM * 0.03f, 0.6f, 6f);
            float house = math.max(1f, math.min(type.AirDraughtM - freeboard, type.LengthM * 0.12f));

            // The hull from just under the water to the deck, the superstructure aft of the middle.
            Box(at, turn, new Vector3(0f, freeboard * 0.5f - 0.3f, 0f), new Vector3(type.BeamM, freeboard + 0.6f, type.LengthM), hull);
            Box(at, turn, new Vector3(0f, freeboard + house * 0.5f, -type.LengthM * 0.2f), new Vector3(type.BeamM * 0.8f, house, type.LengthM * 0.3f), DeckColour);
        }

        void Box(Vector3 at, Quaternion turn, Vector3 offset, Vector3 size, Color colour)
        {
            Matrix4x4 m = Matrix4x4.TRS(at + turn * offset, turn, size);
            Graphics.RenderMesh(new RenderParams(CityMaterials.Lit(colour)), m_Cube, 0, m);
        }
    }
}
