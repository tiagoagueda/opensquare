using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Electrifying a railway, or taking its power off, where it lies (issue
    /// #435): the stretch becomes the railway preset like its own with the
    /// other electrification (<see cref="RailPicker.With"/>), keeping what the
    /// player gave it: the pipes and cables under it, its noise walls, and a
    /// speed limit they set lower. Only what the ruleset offers the line's
    /// kind is ever offered. The change is made by
    /// <c>SetTrackElectrificationCommand</c> through the road's own rebuild.
    /// </summary>
    public static class TrackElectrification
    {
        /// <summary>The electrifications the stretch may take instead of its own, overhead wires first; empty for a road, a tram track or an unknown railway.</summary>
        public static List<Electrification> Options(CrossSection section, RailRules rules)
        {
            var result = new List<Electrification>();
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail == null || rules == null) return result;
            foreach (Electrification e in new[] { Electrification.Overhead, Electrification.ThirdRail, Electrification.None })
            {
                if (e != rail.Electrification && RailPicker.With(rail, rules, electrification: e) != null) result.Add(e);
            }

            return result;
        }

        /// <summary>
        /// What the stretch becomes with <paramref name="to"/>, laid out for
        /// <paramref name="sides"/> as railways are; null when it is not a
        /// railway, already has it, or the ruleset does not offer its kind that.
        /// </summary>
        public static CrossSection Section(CrossSection section, Electrification to, RailRules rules, TrafficSides sides)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail == null || rules == null || rail.Electrification == to) return null;
            string id = RailPicker.With(rail, rules, electrification: to);
            CrossSection becomes = id == null ? null : RoadPresets.Get(id, sides);
            if (becomes == null) return null;

            becomes.Modules.AddRange(section.Modules);
            becomes.NoiseWalls = section.NoiseWalls;
            becomes.NoiseWallHeight = section.NoiseWallHeight;
            // The line's own speed goes with the new preset (a third rail caps it); one the player set lower stays.
            bool own = Math.Abs(section.SpeedLimit - rail.SpeedLimit) < 0.01f;
            if (!own) becomes.SpeedLimit = Math.Min(section.SpeedLimit, becomes.SpeedLimit);
            return becomes;
        }
    }
}
