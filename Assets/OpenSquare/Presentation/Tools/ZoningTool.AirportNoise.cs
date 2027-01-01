using OpenSquare.Core.Air;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Aircraft noise while zones are painted (issue #1435, <see cref="AirportNoiseZoning"/>): with a zone with homes in hand, the card by
    /// the cursor says where the noise annoys (from 55 dB) or keeps homes from being built (from 65 dB); the HUD draws the rings meanwhile.
    /// The zone is painted all the same: its other uses still grow, and its homes when the noise is less one day.
    /// Inside an airport's grounds the card says that nothing is built (issue #1728).
    /// </summary>
    public sealed partial class ZoningTool
    {
        /// <summary>Whether a zone in which homes grow is being painted.</summary>
        public bool ZonesHomes => CurrentMode == Mode.Paint && GrowsHomes(ZoneCatalog.Find(ZoneId));

        static bool GrowsHomes(ZoneRules zone) => zone != null && zone.AllowsBuildings && zone.Share(BuildingUse.Housing) != null;

        /// <summary>Whether nothing would grow at the pointer for the airport's grounds there (issue #1728): the free plot under it, or with no plot the land a building zone is painted on.</summary>
        bool OnAirport(PlotLayout layout, float2 at)
        {
            if (CurrentMode != Mode.Paint && CurrentMode != Mode.Place) return false;
            int index = layout?.PlotAt(at) ?? -1;
            if (index >= 0) return index >= PlotService.OccupiedCount && HeldByAirport(layout.Plots[index].Area);
            return CurrentMode == Mode.Paint && (ZoneCatalog.Find(ZoneId)?.AllowsBuildings ?? false) && HeldByAirport(new Rect2(at, new float2(0f, 1f), new float2(0.5f)));
        }

        static bool HeldByAirport(in Rect2 area)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated && AirportEditor.GroundsHold(world.EntityManager, area);
        }

        /// <summary>Shows what the aircraft noise at a point does to the homes of a zone, on the card by the cursor; nothing where it is quiet.</summary>
        static void ShowAircraftNoise(ZoneRules zone, float2 at)
        {
            if (!GrowsHomes(zone) || !MapSession.HasMap) return;
            NoiseRules rules = AerodromeRules.NoiseNow;
            NoiseVerdict verdict = AirportNoiseZoning.VerdictAt(MapSession.Current.NumberLayers, at.x, at.y, rules);
            if (verdict == NoiseVerdict.Allowed) return;
            string message = Translations.T(AirportNoiseZoning.Message(verdict, rules));
            CostPreview.Show(verdict == NoiseVerdict.Refused ? new CostQuote { Refusal = message } : new CostQuote { Note = message }, Time.frameCount);
        }
    }
}
