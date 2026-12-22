using System;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The pieces of a terminal built from parts (issue #1416; docs/AVIATION.md
    /// "Terminals"): a processor hall or satellite as a terminal model stretched to
    /// its footprint; a pier in #1425's pier pieces along its centre line, each
    /// stretched to its share and to the pier's width; connectors and the kerb in
    /// plain pieces along their lines; car parks and support buildings as plain
    /// blocks (the maintenance base as a hangar). The processors, gate lounges and
    /// bus gates are inside their buildings and add no piece.
    /// </summary>
    public sealed partial class AirportLayout
    {
        void BuildTerminalPieces(Func<AirportPart, bool> open)
        {
            foreach (AirportPart p in Plan.Parts)
            {
                if (!AirportTerminals.IsTerminalKind(p.Kind) || !open(p)) continue;
                string asset = p.AssetId.Length > 0 ? p.AssetId : AirportPartCatalog.DefaultAsset(p.Kind, p);
                switch (p.Kind)
                {
                    case AirportPartKind.ProcessorHall:
                    case AirportPartKind.Satellite:
                    case AirportPartKind.CarPark:
                    case AirportPartKind.Catering:
                    case AirportPartKind.MaintenanceBase:
                    case AirportPartKind.Hotel:
                    case AirportPartKind.Utilities:
                    case AirportPartKind.GaTerminal:
                    {
                        AirportPieceKind kind = AirportTerminals.IsTerminalBuilding(p.Kind) ? AirportPieceKind.Terminal
                            : p.Kind == AirportPartKind.CarPark ? AirportPieceKind.CarPark : AirportPieceKind.SupportBuilding;
                        (float sx, float sz) = AirportPartCatalog.Size(p);
                        (float dx, float dz) = AirportPartCatalog.ModelSize(p);
                        AddPiece(kind, asset, p.At.x, p.At.z, p.HeadingDeg, dx > 0f ? sx / dx : 1f, dz > 0f ? sz / dz : 1f, p.Id);
                        break;
                    }

                    case AirportPartKind.Pier:
                    {
                        if (p.Points.Count < 2) break;
                        (float length, float width) = AirportTerminals.PierModel(p.Letter);
                        AddAlong(AirportPieceKind.Pier, asset, p.Points, length, AirportTerminals.PierWidth(p) / width, p.Id);
                        break;
                    }

                    case AirportPartKind.Connector:
                        if (p.Points.Count >= 2 && !p.Has(AirportPart.Tunnel)) AddAlong(AirportPieceKind.Connector, asset, p.Points, AirportTerminals.ConnectorPieceM, 1f, p.Id);
                        break;

                    case AirportPartKind.Kerb:
                        if (p.Points.Count >= 2) AddAlong(AirportPieceKind.Kerb, asset, p.Points, AirportTerminals.KerbPieceM, 1f, p.Id);
                        break;
                }
            }
        }
    }
}
