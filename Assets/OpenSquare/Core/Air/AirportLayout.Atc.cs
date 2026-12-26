using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    public sealed partial class AirportLayout
    {
        /// <summary>
        /// The pieces of an air traffic control or navigation-aid part (issue #1418):
        /// an ILS's localiser and glide path, each facing the approach; approach
        /// lights in 60 m sections out from the threshold along the centre line;
        /// PAPI and RVR sensors across the runway; the masts, huts and radars where
        /// they stand. An RNAV procedure has nothing to draw.
        /// </summary>
        void BuildAtcPieces(AirportPart p)
        {
            if (p.Kind == AirportPartKind.RnavProcedure || p.Points.Count == 0) return;
            string asset = p.AssetId.Length > 0 ? p.AssetId : AtcParts.DefaultAsset(p);
            float facing = AirportRunway.NormaliseDegrees(p.HeadingDeg + 180f);   // towards the approach
            (float x, float z) = p.At;
            switch (p.Kind)
            {
                case AirportPartKind.Ils:
                    AddPiece(AirportPieceKind.Navaid, asset, x, z, facing, 1f, 1f, p.Id);
                    if (p.Points.Count >= 2) AddPiece(AirportPieceKind.Navaid, AtcParts.GlidePathAsset, p.Points[1].x, p.Points[1].z, facing, 1f, 1f, p.Id);
                    break;
                case AirportPartKind.ApproachLights:
                {
                    double h = p.HeadingDeg * Math.PI / 180;
                    float ox = -(float)Math.Sin(h), oz = -(float)Math.Cos(h);   // out from the threshold, against the landing
                    float length = AtcParts.LightsLengthM(p.Value);
                    int sections = Math.Max(1, (int)Math.Round(length / 60f));
                    for (int k = 0; k < sections; k++)
                    {
                        float d = 30f + 60f * k;
                        // The section's model X runs along the centre line.
                        AddPiece(AirportPieceKind.Navaid, asset, x + ox * d, z + oz * d, p.HeadingDeg - 90f, 1f, 1f, p.Id);
                    }

                    break;
                }
                default:
                    AddPiece(AirportPieceKind.Navaid, asset, x, z, p.HeadingDeg, 1f, 1f, p.Id);
                    break;
            }
        }

        /// <summary>The far end of a part's ground for the airport's area: approach lights' outer end (their threshold is <see cref="AirportPart.At"/>); null for others.</summary>
        internal static (float x, float z)? AtcFarPoint(AirportPart p)
        {
            if (p.Kind != AirportPartKind.ApproachLights || p.Points.Count == 0) return null;
            double h = p.HeadingDeg * Math.PI / 180;
            float length = AtcParts.LightsLengthM(p.Value);
            return (p.At.x - (float)Math.Sin(h) * length, p.At.z - (float)Math.Cos(h) * length);
        }
    }
}
