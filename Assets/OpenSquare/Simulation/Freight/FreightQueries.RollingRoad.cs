using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>What a rolling road (#1363, 2.18) asks of the drawn terminals.</summary>
    public static partial class FreightQueries
    {
        /// <summary>
        /// Where each terminal's rolling-road train stops: at its first ramp whose track the line reaches, else at its first.
        /// Goods trains may stop on another track (<see cref="TerminalModel.StopX"/>). The places are in id order.
        /// </summary>
        static void RampStops(EntityManager em, List<(TerminalModel model, Entity segment, long id, bool ramp, float middle)> stops, HashSet<long> reached)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                foreach ((TerminalModel model, Entity segment, long id, bool ramp, float middle) in stops)
                {
                    if (!ramp || model.HasRampStop || reached.Contains(id) != (pass == 0)) continue;
                    PlatformTrack track = StationQueries.Track(em, segment);
                    if (track == null) continue;
                    float2 at = track.Curve.Position(track.Arc.TAt(middle)).xz;
                    model.HasRampStop = true;
                    model.RampX = FreightSpans.Round(at.x);
                    model.RampZ = FreightSpans.Round(at.y);
                }
            }
        }
    }
}
