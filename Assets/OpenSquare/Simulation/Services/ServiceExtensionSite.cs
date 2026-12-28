using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Unity.Entities;

namespace OpenSquare.Simulation.Services
{
    /// <summary>
    /// Whether a service building has room for its next extension (issue #740,
    /// docs/design/SERVICES.md "Extending a building"): the extension's footprint
    /// (<see cref="ServiceGrowth.WingFootprint"/>) must clear every other public
    /// service (and its extensions), zoned building, utility, transport facility,
    /// placed building or landmark, and every road, track or railway. The
    /// extend command and the card's button ask the same question, so console
    /// and multiplayer agree.
    /// </summary>
    public static class ServiceExtensionSite
    {
        /// <summary>The size of a service building's model (the stand-in box for none).</summary>
        public static float3 SizeOf(in ServiceBuilding b)
        {
            AssetDefinition d = AssetCatalog.Current?.Find(b.AssetKey)?.Definition;
            return d == null ? ServiceGrowth.SizeOf(0, 0, 0) : ServiceGrowth.SizeOf(d.WidthMetres, d.HeightMetres, d.DepthMetres);
        }

        /// <summary>Why the next extension of <paramref name="b"/> has no room (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public static string Refusal(EntityManager em, in ServiceBuilding b)
        {
            float3 size = SizeOf(b);
            Rect2 wing = ServiceGrowth.WingFootprint(size, b.Position, b.Yaw, b.Wings + 1);

            foreach (ServiceBuilding other in ServiceBuildings.All(em))
            {
                if (other.Id == b.Id) continue;   // its own body and earlier extensions are clear of it by construction
                float3 s = SizeOf(other);
                if (Rect2.Overlap(wing, MainFootprint(s, other.Position, other.Yaw)))
                {
                    return Translations.Mark("Another public service is in the way of the extension.");
                }

                for (int w = 1; w <= other.Wings; w++)
                {
                    if (Rect2.Overlap(wing, ServiceGrowth.WingFootprint(s, other.Position, other.Yaw, w)))
                    {
                        return Translations.Mark("Another public service is in the way of the extension.");
                    }
                }
            }

            // An extension has no basement: what runs in a tunnel under it is not in its way (#2006).
            if (TransportEditor.OverlapsRoad(em, wing, overTunnels: true)) return Translations.Mark("A road or track runs where the extension would go.");
            if (TransportEditor.OverlapsBuilding(em, wing) || TransportEditor.OverlapsUtility(em, wing) ||
                OverlapsTransport(em, wing) || OverlapsPlaced(em, wing))
            {
                return Translations.Mark("Something else stands where the extension would go.");
            }

            return Freight.FreightZones.BuildingRefusal(em, wing); // #1363
        }

        static Rect2 MainFootprint(float3 size, float2 position, float yawDegrees)
        {
            double a = yawDegrees * System.Math.PI / 180.0;
            return new Rect2(position, new float2((float)System.Math.Sin(a), (float)System.Math.Cos(a)), new float2(size.x, size.z) * 0.5f);
        }

        static bool OverlapsTransport(EntityManager em, in Rect2 footprint)
        {
            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType t = TransportCatalog.Type(f.Type.ToString());
                if (t != null && Rect2.Overlap(footprint, f.Footprint(t))) return true;
            }

            return false;
        }

        /// <summary>A placed building or landmark (not a prop, and not a structure whose parts are checked on their own).</summary>
        static bool OverlapsPlaced(EntityManager em, in Rect2 footprint)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return false;
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                AssetDefinition d = catalog.Find(placed.AssetKey)?.Definition;
                if (d == null || d.Type == BuildingType.Prop || d.WidthMetres <= 0 || d.DepthMetres <= 0 || d.Clearance != null) continue;
                double a = placed.Yaw * System.Math.PI / 180.0;
                var r = new Rect2(placed.Position, new float2((float)System.Math.Sin(a), (float)System.Math.Cos(a)), new float2((float)d.WidthMetres, (float)d.DepthMetres) * 0.5f);
                if (Rect2.Overlap(footprint, r)) return true;
            }

            return false;
        }
    }
}
