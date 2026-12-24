using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The room a drawn street stop takes on its street (#1401): its boarding along the street, the ramps beyond each end of
    /// it (#1402, #1403), the strip its vehicles stand in and its platform across the street. From a plan
    /// (<see cref="Of"/>) or from a built stop (<c>Simulation.Transport.TransportEditor.StreetStopPlaceOf</c>).
    /// </summary>
    public readonly struct StreetStopPlace
    {
        public readonly StreetStopLayout Layout;
        public readonly StreetStopServes Serves;

        /// <summary>The strip vehicles stand in, and which side of it they board on (+1 right, −1 left, looking from the street's start).</summary>
        public readonly int Strip, Side;

        /// <summary>The platform's middle, metres right of the centre line, and its width (at the kerb: the kerb, and the pavement).</summary>
        public readonly float Across, Width;

        /// <summary>The boarding, metres from the street's start, From &lt; To.</summary>
        public readonly float From, To;

        /// <summary>The ramp beyond each end of the boarding, m; 0 for none.</summary>
        public readonly float Ramp;

        public float RaisedFrom => From - Ramp;
        public float RaisedTo => To + Ramp;

        public StreetStopPlace(StreetStopLayout layout, StreetStopServes serves, int strip, int side, float across, float width, float from, float to, float ramp)
        {
            Layout = layout;
            Serves = serves;
            Strip = strip;
            Side = side >= 0 ? 1 : -1;
            Across = across;
            Width = Math.Max(0f, width);
            From = Math.Min(from, to);
            To = Math.Max(from, to);
            Ramp = Math.Max(0f, ramp);
        }

        /// <summary>The room <paramref name="plan"/> takes, with the ramps it is built with: a kerbside stop's or a cape's, or an island's where they fit.</summary>
        public static StreetStopPlace Of(StreetStopPlan plan)
        {
            float ramp = plan.Island == null ? plan.RampMetres : plan.Island.Ramps ? plan.Island.RampMetres : 0f;
            return new StreetStopPlace(plan.Layout, plan.Serves, plan.Strip, plan.Side, plan.Across, plan.PlatformWidth, plan.From, plan.To, ramp);
        }

        /// <summary>The same stop where its street's new cross-section puts it (<see cref="StreetStopPlan.Refit"/>): its stretch and ramps stay.</summary>
        public StreetStopPlace Refitted(in StreetStopFit fit) =>
            new StreetStopPlace(Layout, Serves, fit.Strip, Side, fit.Across, fit.PlatformWidth, From, To, Ramp);
    }

    /// <summary>How two drawn stops on one street stand to each other. In order: the later is the worse.</summary>
    public enum StreetStopMeeting
    {
        /// <summary>Neither is in the other's way.</summary>
        Clear,
        /// <summary>Two bus stops on one median, a side each: allowed, the median at least <see cref="StreetStopRules.MedianMinWidth"/> wide (C10).</summary>
        OtherSide,
        /// <summary>One is in the other's way.</summary>
        Clash,
    }

    /// <summary>Whether two drawn stops on one street are in each other's way (#1401, C10). Unity-free.</summary>
    public static class StreetStopOverlaps
    {
        /// <summary>Less than this shared is only two edges meeting, m.</summary>
        const float Slack = 0.01f;

        /// <summary>
        /// How the stops <paramref name="a"/> and <paramref name="b"/> of a street of <paramref name="section"/> stand to
        /// each other. They clash when they would share a platform (the same pavement, or a cape, island or median of one
        /// over the other's) where either is raised, ramps included; or when their boardings meet and their vehicles stand
        /// in the same strip. Two bus stops on one median that board it from a side each share it
        /// (<see cref="StreetStopMeeting.OtherSide"/>); a tram platform between the tracks serves both already, so it
        /// shares its median with nothing.
        /// </summary>
        public static StreetStopMeeting Of(CrossSection section, in StreetStopPlace a, in StreetStopPlace b)
        {
            if (!Meet(a.RaisedFrom, a.RaisedTo, b.RaisedFrom, b.RaisedTo)) return StreetStopMeeting.Clear;
            if (SamePlatform(a, b)) return BusMedian(a) && BusMedian(b) && a.Side != b.Side ? StreetStopMeeting.OtherSide : StreetStopMeeting.Clash;
            return Meet(a.From, a.To, b.From, b.To) && SameStrip(section, a, b) ? StreetStopMeeting.Clash : StreetStopMeeting.Clear;
        }

        /// <summary>The worst of how <paramref name="stop"/> stands to each of <paramref name="others"/>.</summary>
        public static StreetStopMeeting Worst(CrossSection section, in StreetStopPlace stop, IEnumerable<StreetStopPlace> others)
        {
            var worst = StreetStopMeeting.Clear;
            foreach (StreetStopPlace other in others)
            {
                StreetStopMeeting meeting = Of(section, stop, other);
                if (meeting > worst) worst = meeting;
            }

            return worst;
        }

        static bool Meet(float from, float to, float otherFrom, float otherTo) => from < otherTo - Slack && otherFrom < to - Slack;

        static bool BusMedian(in StreetStopPlace p) => p.Layout == StreetStopLayout.Median && (p.Serves & StreetStopServes.Trams) == 0;

        /// <summary>One stands (partly) on the other's platform, across the street.</summary>
        static bool SamePlatform(in StreetStopPlace a, in StreetStopPlace b)
        {
            bool kerbA = a.Layout == StreetStopLayout.Kerbside, kerbB = b.Layout == StreetStopLayout.Kerbside;
            if (kerbA || kerbB)
            {
                // The pavement: another stop at that kerb, or a cape brought out from it. Islands and medians have traffic between.
                bool other = kerbA ? kerbB || b.Layout == StreetStopLayout.Cape : a.Layout == StreetStopLayout.Cape;
                return other && a.Side == b.Side;
            }

            return Meet(a.Across - a.Width * 0.5f, a.Across + a.Width * 0.5f, b.Across - b.Width * 0.5f, b.Across + b.Width * 0.5f);
        }

        /// <summary>The vehicles of both stand in one strip. Track used both ways may have a stop on each side, one for each way.</summary>
        static bool SameStrip(CrossSection section, in StreetStopPlace a, in StreetStopPlace b)
        {
            if (a.Strip < 0 || b.Strip < 0) return false;
            if (a.Strip == b.Strip)
            {
                bool bothWays = section != null && a.Strip < section.Lanes.Count && section.Lanes[a.Strip].Direction == LaneDirection.Both;
                return !bothWays || a.Side == b.Side;
            }

            return OtherTrack(section, a) == b.Strip || OtherTrack(section, b) == a.Strip;
        }

        /// <summary>The second track a tram platform between two tracks serves; −1 for any other stop.</summary>
        static int OtherTrack(CrossSection section, in StreetStopPlace p)
        {
            if (section == null || p.Layout != StreetStopLayout.Median || (p.Serves & StreetStopServes.Trams) == 0) return -1;
            for (int i = p.Strip + p.Side; i >= 0 && i < section.Lanes.Count; i += p.Side)
            {
                if (section.Lanes[i].Type == LaneType.LightRail) return i;
            }

            return -1;
        }
    }

    public sealed partial class StreetStopPlan
    {
        /// <summary>
        /// How the lines that call already (at an old stop drawn again) board there step-free, the worst of their vehicles
        /// (<see cref="JudgeCaller"/>); level while none is known.
        /// </summary>
        public BoardingAccess Callers = BoardingAccess.Level;

        /// <summary>It is built with step-free boarding: at the kerb or a cape (<see cref="StepFree"/>), or on an island or median (<see cref="IslandAccess.StepFree"/>).</summary>
        public bool HasStepFreeBoarding => Island != null ? Island.StepFree : StepFree;

        /// <summary>
        /// The height a stop's platform is built at, mm, whatever its layout: the one asked for where the region has it,
        /// else the region's nearest to the floors of the vehicles that call, else its first (0: none known). Its ramps
        /// and what the stop remembers are worked out from it.
        /// </summary>
        public static int HeightFor(in StreetStopRequest request, PlatformKindRules kind) =>
            request.HeightMm > 0 && kind.AllowsHeight(request.HeightMm) ? request.HeightMm : kind.DefaultHeight(request.VehicleFloorsMm);

        /// <summary>
        /// Judges a vehicle of a line that calls there as the journeys will (<see cref="StreetStopAccess.At"/>) and keeps the
        /// worst in <see cref="Callers"/>: no height of the region may suit its floor. Nothing for a stop without step-free boarding.
        /// </summary>
        public void JudgeCaller(in BoardingVehicle vehicle, bool bus, PlatformRules rules = null)
        {
            if (!HasStepFreeBoarding) return;
            var boarding = new StreetBoarding(true, true, Kind, Island != null ? Island.HeightMm : HeightMm, BusesCall);
            Callers = StepFreeBoarding.Worst(Callers, StreetStopAccess.At(boarding, vehicle, rules, bus));
        }
    }
}
