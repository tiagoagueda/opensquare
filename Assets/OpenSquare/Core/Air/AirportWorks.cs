using System;

namespace OpenSquare.Core.Air
{
    /// <summary>How far an airport being built has got, as it is drawn (issue #570).</summary>
    public enum AirportSiteStage : byte
    {
        /// <summary>Built: every piece as it is.</summary>
        Open,

        /// <summary>The first part of the works: the ground graded along the runway, earth movers and site cabins, no paving yet.</summary>
        Earthworks,

        /// <summary>The runway, taxiways and stands paved; cranes and cabins where the buildings will stand.</summary>
        Building,
    }

    /// <summary>
    /// An airport under construction as the view draws it (issue #570): until
    /// its opening day (<see cref="Airport.OpensDay"/>) it is a fenced site,
    /// first earthworks along the runway, then the paved airfield with cranes
    /// where its buildings rise. Pure, the same on every machine; nothing is
    /// saved (it follows the airport's opening day and the calendar).
    /// </summary>
    public static class AirportWorks
    {
        /// <summary>The share of the works spent on earthworks before the paving starts.</summary>
        public const double EarthworksShare = 0.4;

        /// <summary>The share of the works done on <paramref name="day"/>, 0 to 1; 1 when the airport is open or opened from the start.</summary>
        public static double Progress(long day, long opensDay, int constructionDays)
        {
            if (opensDay == long.MinValue || day == long.MinValue || day >= opensDay) return 1.0;
            int days = Math.Max(1, constructionDays);
            double done = (day - (opensDay - days)) / (double)days;
            return Math.Max(0.0, Math.Min(1.0, done));
        }

        /// <summary>The stage drawn on <paramref name="day"/>.</summary>
        public static AirportSiteStage StageOn(long day, long opensDay, int constructionDays)
        {
            if (opensDay == long.MinValue || day == long.MinValue || day >= opensDay) return AirportSiteStage.Open;
            return Progress(day, opensDay, constructionDays) < EarthworksShare ? AirportSiteStage.Earthworks : AirportSiteStage.Building;
        }

        /// <summary>Whether a piece of the layout is drawn at a stage: all when open; the paved airfield while building; nothing during earthworks.</summary>
        public static bool Shows(AirportSiteStage stage, AirportPieceKind kind)
        {
            switch (stage)
            {
                case AirportSiteStage.Open: return true;
                case AirportSiteStage.Building:
                    return kind == AirportPieceKind.RunwaySection || kind == AirportPieceKind.RunwayThreshold || kind == AirportPieceKind.Taxiway || kind == AirportPieceKind.Stand ||
                           kind == AirportPieceKind.Apron || kind == AirportPieceKind.HoldingPosition || kind == AirportPieceKind.DeIcingPad || kind == AirportPieceKind.HydrantPit ||
                           kind == AirportPieceKind.ServiceRoad;
                default: return false;
            }
        }

        /// <summary>
        /// The stage a part of an airport of parts is drawn at on <paramref name="day"/>
        /// (issue #1415): each part is built in its own time
        /// (<see cref="AirportPartCatalog.BuildDays"/> at the game's construction
        /// speed, <paramref name="speedPermille"/>), so a runway may be open while a
        /// new pier is still a site.
        /// </summary>
        public static AirportSiteStage StageOf(AirportPart part, long day, int speedPermille = 1000) =>
            part == null ? AirportSiteStage.Open : StageOn(day, part.OpensDay, Math.Max(1, (int)((long)AirportPartCatalog.BuildDays(part) * Math.Max(1, speedPermille) / 1000)));

        /// <summary>Whether a building of the layout stands as a building site at a stage (a crane and cabins where it will rise).</summary>
        public static bool IsSiteOf(AirportSiteStage stage, AirportPieceKind kind) =>
            stage == AirportSiteStage.Building && !Shows(stage, kind) && kind != AirportPieceKind.Windsock && kind != AirportPieceKind.JetBridge && kind != AirportPieceKind.FuelTank   // a farm's tanks are no sites of their own
            && kind != AirportPieceKind.Navaid;   // nor the navigation aids (issue #1418)
    }
}
