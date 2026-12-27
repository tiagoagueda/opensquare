using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The overhead line of a finished tunnel (#1757, docs/TUNNELS.md "The overhead line"): how it is fixed to the
    /// roof now, what fitting another design costs, and the change itself.
    /// </summary>
    public partial class TunnelOperationsSystem
    {
        /// <summary>Whether a tunnel has the choice: a line with overhead wires runs through one of its segments.</summary>
        public static bool HasOverhead(EntityManager em, Tunnel t)
        {
            foreach (Entity e in t.Segments)
            {
                if (TunnelOverheads.Line(SegmentCrossSection.Read(em, e)).Wired) return true;
            }

            return false;
        }

        /// <summary>
        /// How a tunnel's overhead line is fixed, on its first segment with wires: the design kept
        /// (<see cref="TunnelOverhead.Unchosen"/> in a tunnel from an older save), the one drawn, the one its bores
        /// were dug for, and the line. False for a tunnel without wires.
        /// </summary>
        public static bool OverheadOf(EntityManager em, Tunnel t, out TunnelOverhead fitted, out TunnelOverhead drawn, out TunnelOverhead bore, out OverheadLine line)
        {
            fitted = drawn = bore = TunnelOverhead.Unchosen;
            line = default;
            foreach (Entity e in t.Segments)
            {
                OverheadLine wires = TunnelOverheads.Line(SegmentCrossSection.Read(em, e));
                if (!wires.Wired) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                line = wires;
                fitted = how.Overhead;
                bore = how.OverheadBore;
                drawn = TunnelOverheads.Drawn(fitted, wires);
                return true;
            }

            return false;
        }

        /// <summary>The design a segment of a tunnel is to get: the one asked for, or what the game picks for its line.</summary>
        static TunnelOverhead OverheadAsked(TunnelOverhead design, in OverheadLine line) =>
            design == TunnelOverhead.Unchosen ? TunnelOverheads.Pick(line) : design;

        /// <summary>
        /// What fitting a whole tunnel's overhead line with a design costs (<see cref="TunnelOverhead.Unchosen"/>: what
        /// the game picks for the line), and the days it is closed for it, half at a time where it can be: the rules'
        /// price for each metre of track, and their pace along the tunnel at the game's construction speed. Keeping
        /// what an older save's tunnel is drawn with costs nothing and closes nothing: it only records the choice,
        /// with its speed limit. A design that needs a taller bore than the tunnel was dug with is refused. Returns
        /// why it cannot be, in English for the UI to translate, or null.
        /// </summary>
        public static string PriceOverhead(EntityManager em, Tunnel t, TunnelOverhead design, TunnelRules rules, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            bool any = false, changes = false;
            double fitted = 0.0;
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                OverheadLine line = TunnelOverheads.Line(section);
                if (!line.Wired) continue;
                any = true;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                TunnelOverhead to = OverheadAsked(design, line);
                if (TunnelOverheads.Problem(to, line, rules) is string problem) return problem;
                if (how.Overhead == to) continue;
                // TRANSLATORS: Why a tunnel's overhead line cannot be changed: it comes from an old saved city, where a tunnel and the roads leading to it were one piece
                if (!how.Stretch) return Translations.Mark("This old tunnel is one piece with its approaches: build it again for that.");
                // TRANSLATORS: Why a tunnel's overhead line cannot be changed now
                if (em.HasComponent<RoadWorks>(e)) return Translations.Mark("Works are under way in the tunnel.");
                if (!TunnelOverheads.Fits(to, how.OverheadBore, line, rules)) return TunnelOverheads.TooLow;
                changes = true;
                // What an older save's tunnel is drawn with is there already.
                if (how.Overhead == TunnelOverhead.Unchosen && TunnelOverheads.Drawn(how.Overhead, line, rules) == to) continue;
                float length = em.GetComponentData<RoadSegment>(e).Length;
                cents += TunnelOverheads.RefitCents(to, (double)length * System.Math.Max(1, WiredTracks(section)), rules);
                fitted += length;
            }

            // TRANSLATORS: Why a tunnel's overhead line cannot be chosen: the railway or street has no wires above it
            if (!any) return Translations.Mark("This line has no overhead wires.");
            // TRANSLATORS: Why a tunnel's overhead line cannot be changed: it is fixed that way already
            if (!changes) return Translations.Mark("The tunnel is like that already.");
            // Works on a standing tunnel go at the game's construction speed, like building one.
            days = GameSetup.Current.Has(Cheats.InstantConstruction) ? 0 : ConstructionSpeeds.Days(TunnelOverheads.RefitDays(fitted, rules), GameSetup.Current.ConstructionSpeed);
            return null;
        }

        /// <summary>
        /// Fits a tunnel's overhead line with a design, priced by <see cref="PriceOverhead"/>; the caller paid, and
        /// commits the road network (<see cref="RoadNetworkEditor.Touch"/>). The tunnel is closed for the works, half
        /// at a time where it can be; the wires and the trains' speed follow at once. The bores stay as they were dug.
        /// </summary>
        public static void SetOverhead(EntityManager em, Tunnel t, TunnelOverhead design, int days)
        {
            foreach (Entity e in t.Segments)
            {
                OverheadLine line = TunnelOverheads.Line(SegmentCrossSection.Read(em, e));
                if (!line.Wired) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                TunnelOverhead to = OverheadAsked(design, line);
                if (how.Overhead == to) continue;
                how.Overhead = to;
                em.SetComponentData(e, how);
            }

            if (days > 0) CloseForWorks(em, t, days, HalfOpen(em, t));
        }

        /// <summary>The tracks under wires in a section: a railway's, or a street's tram tracks and trolleybus lanes.</summary>
        static int WiredTracks(CrossSection section)
        {
            int tracks = 0;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Rail || lane.Type == LaneType.LightRail) tracks++;
            }

            return tracks;
        }
    }
}
