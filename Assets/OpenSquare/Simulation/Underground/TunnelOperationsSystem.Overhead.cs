using System.Collections.Generic;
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
        /// were dug for, and the line as they were dug for it (<see cref="UndergroundTunnels.DugLine"/>). False for a
        /// tunnel without wires.
        /// </summary>
        public static bool OverheadOf(EntityManager em, Tunnel t, out TunnelOverhead fitted, out TunnelOverhead drawn, out TunnelOverhead bore, out OverheadLine line)
        {
            fitted = drawn = bore = TunnelOverhead.Unchosen;
            line = default;
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (!TunnelOverheads.Line(section).Wired) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                OverheadLine wires = UndergroundTunnels.DugLine(section, how);
                line = wires;
                fitted = how.Overhead;
                bore = how.OverheadBore;
                drawn = TunnelOverheads.Drawn(fitted, wires);
                return true;
            }

            return false;
        }

        /// <summary>
        /// The contact wire of a railway tunnel, on its first segment with wires (<see cref="UndergroundTunnels.WireHeight"/>):
        /// how high it hangs above the rails, the tallest train its line is for (0 where none counts), and whether the
        /// bore keeps the wire lower than that train needs. False for a tunnel without a railway's wires.
        /// </summary>
        public static bool WireOf(EntityManager em, Tunnel t, out float height, out float tallest, out bool tooLow)
        {
            height = tallest = 0f;
            tooLow = false;
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                OverheadLine wires = TunnelOverheads.Line(section);
                if (!wires.Wired) continue;
                if (wires.Street) return false;
                height = UndergroundTunnels.WireHeight(section, em.GetComponentData<RoadTunnel>(e), out tallest, out tooLow);
                return true;
            }

            return false;
        }

        /// <summary>
        /// A tunnel's segments with overhead wires, each as a refit sees it (<see cref="TunnelOverheads.Refit"/>):
        /// its own line, the design it has, the one its bores were dug for, its length and its tracks.
        /// </summary>
        static List<Entity> OverheadParts(EntityManager em, Tunnel t, List<OverheadPart> parts)
        {
            var wired = new List<Entity>();
            foreach (Entity e in t.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (!TunnelOverheads.Line(section).Wired) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                OverheadLine line = UndergroundTunnels.DugLine(section, how);   // what its bore was dug for decides what fits it
                wired.Add(e);
                parts.Add(new OverheadPart
                {
                    Line = line, Fitted = how.Overhead, Bore = how.OverheadBore, OnePiece = !how.Stretch,
                    Metres = em.GetComponentData<RoadSegment>(e).Length, Tracks = WiredTracks(section),
                });
            }

            return wired;
        }

        /// <summary>
        /// What fitting a whole tunnel's overhead line with a design costs (<see cref="TunnelOverhead.Unchosen"/>: what
        /// the game picks for each line), and the days it is closed for it, half at a time where it can be: the rules'
        /// price for each metre of track, and their pace along the tunnel at the game's construction speed. A tunnel
        /// can hold several lines joined below ground, each in its own bore, so each segment is judged by itself
        /// (<see cref="TunnelOverheads.Refit"/>): one whose line cannot have the design, or whose bore is too low for
        /// it, stays as it is and is not paid for, and the rest change. Keeping what an older save's tunnel is drawn
        /// with costs nothing and closes nothing: it only records the choice, with its speed limit. Returns why
        /// nothing can change, in English for the UI to translate, or null.
        /// </summary>
        public static string PriceOverhead(EntityManager em, Tunnel t, TunnelOverhead design, TunnelRules rules, out long cents, out int days)
        {
            days = 0;
            var parts = new List<OverheadPart>();
            var to = new List<TunnelOverhead>();
            List<Entity> wired = OverheadParts(em, t, parts);
            string why = TunnelOverheads.Refit(parts, design, to, out cents, out double metres, rules);
            if (why != null) return why;
            for (int i = 0; i < wired.Count; i++)
            {
                if (to[i] == parts[i].Fitted || !em.HasComponent<RoadWorks>(wired[i])) continue;
                cents = 0;
                // TRANSLATORS: Why a tunnel's overhead line cannot be changed now
                return Translations.Mark("Works are under way in the tunnel.");
            }

            // Works on a standing tunnel go at the game's construction speed, like building one.
            days = GameSetup.Current.Has(Cheats.InstantConstruction) ? 0 : ConstructionSpeeds.Days(TunnelOverheads.RefitDays(metres, rules), GameSetup.Current.ConstructionSpeed);
            return null;
        }

        /// <summary>
        /// Fits a tunnel's overhead line with a design, priced by <see cref="PriceOverhead"/>; the caller paid, and
        /// commits the road network (<see cref="RoadNetworkEditor.Touch"/>). The segments change that the price was
        /// for: one whose line cannot have the design or whose bore is too low for it keeps what it has. The tunnel is
        /// closed for the works, half at a time where it can be; the wires and the trains' speed follow at once. The
        /// bores stay as they were dug.
        /// </summary>
        public static void SetOverhead(EntityManager em, Tunnel t, TunnelOverhead design, int days)
        {
            var parts = new List<OverheadPart>();
            var to = new List<TunnelOverhead>();
            List<Entity> wired = OverheadParts(em, t, parts);
            if (TunnelOverheads.Refit(parts, design, to, out _, out _, TunnelRules.Current) != null) return;
            for (int i = 0; i < wired.Count; i++)
            {
                if (to[i] == parts[i].Fitted) continue;
                RoadTunnel how = em.GetComponentData<RoadTunnel>(wired[i]);
                how.Overhead = to[i];
                em.SetComponentData(wired[i], how);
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
