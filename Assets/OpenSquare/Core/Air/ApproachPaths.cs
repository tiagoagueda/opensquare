using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The way a plane flies its approach (issue #1449), from the approach
    /// category of the runway end it lands on. Saved with the plane, so one
    /// already on its way keeps its path when the airport's kit changes. Part
    /// of the save format, by value.
    /// </summary>
    public enum ApproachProcedure : byte
    {
        /// <summary>Lined up on the localiser from 6 km out, down the glide slope: CAT I to III, and every airport without its own air traffic control (the old layout).</summary>
        Instrument = 0,

        /// <summary>A satellite (RNAV) or VOR procedure: by an initial fix beside the approach onto a straight final from 9 km out.</summary>
        Rnav = 1,

        /// <summary>A visual circuit: a downwind leg beside the runway at 450 m, a base leg and a short final of 3 km; straight in when it comes from behind the runway end.</summary>
        Visual = 2,
    }

    /// <summary>
    /// The approach paths by category (issue #1449). Each starts at the
    /// holding fix of its air route, where a stack's planes leave from, at the
    /// route's height, and ends at the aiming point on the 3° slope, so the
    /// stacks, the spacing by touchdown and the go-arounds work on any of them.
    /// Plain C#, derived, never saved.
    /// </summary>
    public static class ApproachPaths
    {
        /// <summary>The straight final of a satellite procedure and of a visual circuit, metres before the runway end.</summary>
        public const double RnavFinalM = 9000, VisualFinalM = 3000;

        /// <summary>The visual circuit's downwind leg: beside the runway by this, and at most this high above it, metres (1 500 ft, the jets' circuit), where the way from the holding fix is long enough to be down by then.</summary>
        public const double CircuitOffsetM = 2500, CircuitHeightM = 450;

        /// <summary>The steepest a path may come down from the holding fix, rise per metre; a plane that cannot be down at the planned heights by it is higher on the way; where the map leaves no room even so, the whole descent is spread evenly.</summary>
        public const double SteepestDescent = 0.08;

        /// <summary>What a runway end's category is flown by.</summary>
        public static ApproachProcedure Of(ApproachCategory category)
        {
            switch (category)
            {
                case ApproachCategory.Visual: return ApproachProcedure.Visual;
                case ApproachCategory.NonPrecision: return ApproachProcedure.Rnav;
                default: return ApproachProcedure.Instrument;
            }
        }

        /// <summary>How far before the runway end the straight final starts, metres.</summary>
        public static double FinalM(ApproachProcedure procedure) =>
            procedure == ApproachProcedure.Rnav ? RnavFinalM : procedure == ApproachProcedure.Visual ? VisualFinalM : FlightPlans.FinalApproachM;

        /// <summary>The approach to one end of a runway along an air route, flown by <paramref name="procedure"/>.</summary>
        public static FlightPath Path(Airfield f, in Runway r, bool fromA, double bearing, FlightBounds bounds, ApproachProcedure procedure)
        {
            if (procedure != ApproachProcedure.Rnav && procedure != ApproachProcedure.Visual) return FlightPlans.Approach(f, r, fromA, bearing, bounds);
            bool visual = procedure == ApproachProcedure.Visual;
            r.Direction(fromA, out double ux, out double uz);
            double nx = -uz, nz = ux, final = FinalM(procedure);
            FlightPoint start = r.Start(fromA), aim = start.Moved(ux, uz, FlightPlans.AimPointM);
            FlightPoint fix = start.Moved(ux, uz, -final, (final + FlightPlans.AimPointM) * Math.Tan(FlightPlans.GlideSlopeDegrees * Math.PI / 180));
            FlightPoint entry = FlightPlans.EdgePoint(f != null && f.Runways.Count > 0 ? Holding.StackRunway(f).Middle : r.Middle, bearing, bounds);
            double along = (entry.X - start.X) * ux + (entry.Z - start.Z) * uz;
            double side = (entry.X - start.X) * nx + (entry.Z - start.Z) * nz >= 0 ? 1 : -1;

            // From the final fix back to the holding fix.
            var back = new List<FlightPoint> { fix };
            if (along > -final)
            {
                // Abeam the final fix, on the route's side: the initial fix, or the end of the downwind leg.
                double beside = visual ? CircuitOffsetM : FlightPlans.BaseOffsetM;
                back.Add(fix.Moved(nx * side, nz * side, beside));
                if (along > 0) back.Add(start.Moved(nx * side, nz * side, beside).Moved(ux, uz, visual ? Math.Min(along, r.Length) : 1000));
            }

            back.Add(entry);
            back.Add(Holding.Fix(entry, bearing));
            Descend(back, r.Elevation + FlightPlans.RouteHeightM, visual ? r.Elevation + CircuitHeightM : double.PositiveInfinity);
            back.Reverse();
            back.Add(aim);
            return FlightPath.Rounded(back, FlightPlans.AirTurnRadiusM, 150);
        }

        /// <summary>
        /// The heights from the final fix (the first point, kept) back to the
        /// holding fix (the last, at <paramref name="top"/>): up at the descent
        /// gradient, no higher than <paramref name="circuit"/> on the points
        /// between, but nowhere lower than a plane coming down from the holding fix
        /// at <see cref="SteepestDescent"/> is; evenly over the whole way where that
        /// is too high for the final fix.
        /// </summary>
        static void Descend(List<FlightPoint> back, double top, double circuit)
        {
            int last = back.Count - 1;
            for (int i = 1; i < last; i++)
            {
                double y = Math.Min(top, back[i - 1].Y + back[i - 1].GroundDistanceTo(back[i]) * FlightPlans.DescentGradient);
                if (i < last - 1) y = Math.Min(y, circuit);
                back[i] = back[i].WithY(Math.Max(y, back[i - 1].Y));
            }

            double whole = 0, from = back[0].Y, at = 0;
            for (int i = 1; i <= last; i++) whole += back[i - 1].GroundDistanceTo(back[i]);
            bool even = top - whole * SteepestDescent > from;
            for (int i = 1; i < last; i++)
            {
                at += back[i - 1].GroundDistanceTo(back[i]);
                back[i] = back[i].WithY(even ? from + (top - from) * at / whole : Math.Max(back[i].Y, top - (whole - at) * SteepestDescent));
            }

            back[last] = back[last].WithY(top);
        }
    }
}
