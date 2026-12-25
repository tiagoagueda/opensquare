using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The pieces of an airport's cargo parts (issue #1421; docs/AVIATION.md "Air
    /// cargo"): a building in as many models side by side as fit its front, each
    /// stretched to its share, so its doors keep their size; a high-bay store in
    /// racks of one bay; each truck dock on its own; a lorry yard as paved
    /// ground. The rooms are inside their shed and add no piece.
    /// </summary>
    public sealed partial class AirportLayout
    {
        void BuildCargoPieces(Func<AirportPart, bool> open)
        {
            foreach (AirportPart p in Plan.Parts)
            {
                if (!AirportCargo.HasFootprint(p.Kind) || !open(p)) continue;
                string asset = p.AssetId.Length > 0 ? p.AssetId : AirportPartCatalog.DefaultAsset(p.Kind, p);
                (float w, float d) = AirportPartCatalog.Size(p);
                switch (p.Kind)
                {
                    case AirportPartKind.TruckDocks: AddTiles(AirportPieceKind.TruckDock, asset, p, AirportCargo.DocksOf(p), 1); break;
                    case AirportPartKind.LorryYard: AddPiece(AirportPieceKind.LorryYard, asset, p.At.x, p.At.z, p.HeadingDeg, 1f, 1f, p.Id); break;
                    case AirportPartKind.HighBay: AddTiles(AirportPieceKind.HighBay, asset, p, Fit(w, AirportCargo.ModelSize(p).x), Fit(d, AirportCargo.ModelSize(p).z)); break;
                    default: AddTiles(AirportPieceKind.CargoBuilding, asset, p, Fit(w, AirportCargo.ModelSize(p).x), 1); break;
                }
            }
        }

        static int Fit(float metres, float model) => Math.Max(1, (int)Math.Round(metres / model));

        /// <summary>A part's footprint covered by <paramref name="across"/> by <paramref name="deep"/> models, each stretched to its share.</summary>
        void AddTiles(AirportPieceKind kind, string asset, AirportPart p, int across, int deep)
        {
            (float w, float d) = AirportPartCatalog.Size(p);
            (float mx, float mz) = AirportPartCatalog.ModelSize(p);
            for (int i = 0; i < across; i++)
            {
                for (int k = 0; k < deep; k++)
                {
                    (float x, float z) = AirportTerminals.World(p, ((i + 0.5f) / across - 0.5f) * w, ((k + 0.5f) / deep - 0.5f) * d);
                    AddPiece(kind, asset, x, z, p.HeadingDeg, w / across / mx, d / deep / mz, p.Id);
                }
            }
        }
    }
}
