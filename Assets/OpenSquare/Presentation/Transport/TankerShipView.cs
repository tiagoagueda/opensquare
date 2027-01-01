using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the tankers of the tanker trade (issue #428, <see cref="TankerTrade.Calls"/>):
    /// each port call's ship comes in from the open sea straight off the jetty's
    /// front (<see cref="TankerTrade.ShipAt"/>), turns on the water
    /// (<see cref="ShipCourses"/>), lies alongside at the head of the trestle while
    /// it pumps (<see cref="TankerTerminals.BerthHours"/>), and goes out again, as
    /// its class's model (an oil tanker, an LNG carrier). Only reads
    /// the saved calls: nothing here moves the simulation.
    /// </summary>
    public sealed class TankerShipView : MonoBehaviour
    {
        /// <summary>A tanker's length to its beam where its model does not say: about that of the big ones (an estimate).</summary>
        const float LengthToBeam = 6f;

        EntityQuery m_Clock;
        World m_World;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap)
            {
                return;
            }

            if (world != m_World)
            {
                m_World = world;
                m_Clock = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            }

            PortFacilities ports = PortSession.Refresh(world.EntityManager);   // before the first tick too: a loaded game stands still
            var calls = TankerSession.Trade.Calls;
            if (ports == null || calls.Count == 0 || !m_Clock.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            TerrainMap map = MapSession.Current;
            float sea = TideClock.SeaLevelNow(map.Definition);
            for (int i = 0; i < calls.Count; i++)
            {
                TankerPortCall call = calls[i];
                PortFacility jetty = ports.Get(call.JettyId);
                TankerType type = TankerTerminals.Type(call.TypeId);
                PortLine line = jetty == null ? null : ports.LineOf(call.JettyId);
                if (jetty == null || type == null || line == null || string.IsNullOrEmpty(type.AssetId))
                {
                    continue;
                }

                double berthHours = TankerTerminals.BerthHours(type, type.CargoTonnes, line.PerHour[(int)PortUnit.Tonnes]);
                if (!TankerTrade.ShipAt(call, berthHours, clock.CalendarMs, out double along, out bool leaving))
                {
                    continue;
                }

                CatalogAsset model = AssetCatalog.Current?.Find(type.AssetId);
                float beam = model != null && model.Definition.WidthMetres > 0 ? (float)model.Definition.WidthMetres : (float)type.LengthM / LengthToBeam;
                if (!ShipCourses.TryTanker(((long)call.JettyId << 44) ^ call.AtMs, line, (float)type.LengthM, beam, (float)along, leaving, out System.Numerics.Vector2 at, out System.Numerics.Vector2 bow))
                {
                    // No berth it can use: straight in and out, lying along the front.
                    (double fx, double fz) = jetty.Front;
                    var front = new System.Numerics.Vector2((float)fx, (float)fz);
                    at = new System.Numerics.Vector2(jetty.X, jetty.Z) + front * (jetty.DepthMetres * 0.5f + beam * 0.5f + ShipPlace.GapMetres + (float)along);
                    bow = along <= 0.0 ? new System.Numerics.Vector2(front.Y, -front.X) : leaving ? front : -front;
                }

                var p = new float2(at.X, at.Y);
                var heading = new float2(bow.X, bow.Y);
                float surface = map.WaterSurfaceAt(p);
                float y = float.IsNaN(surface) || map.Definition.IsTidal(surface) ? sea : surface;
                AssetModels.Draw(type.AssetId, new Vector3(p.x, y, p.y), AssetModels.YawOf(heading));
            }
        }
    }
}
