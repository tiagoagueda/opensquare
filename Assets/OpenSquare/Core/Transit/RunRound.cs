using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A locomotive running round its coaches at a terminus (issue #427, #592;
    /// decision 8 of M13): a train hauled by a locomotive has its only cab at
    /// the head, so to set off back the way it came the locomotive uncouples,
    /// passes the coaches on a second track (a run-round loop, or the other
    /// track of a station with two) and couples up at the other end. Multiple
    /// units and trainsets have a cab at each end, a push-pull train a driving
    /// trailer at the far end (<see cref="TransitVehicleType.PushPull"/>), and
    /// a pushing rack locomotive is already at the downhill end: those just
    /// reverse. Which a train is comes from its model's data (<c>end_cars</c>,
    /// <c>push_pull</c>, <c>pushes_uphill</c>). Freight trains are left out:
    /// their yards are worked by the freight operator. A terminus with no second
    /// track beside the platform cannot be run round: a shunting locomotive
    /// draws the coaches off instead, and the train waits longer there
    /// (<see cref="NoLoopSeconds"/>); the line warns. Pure rules, see
    /// docs/TRANSIT.md, "Running round".
    /// </summary>
    public static class RunRound
    {
        /// <summary>Seconds a locomotive takes to run round its coaches on a loop: uncouple, draw clear, pass them, couple up at the other end.</summary>
        public const int Seconds = 240;

        /// <summary>Seconds a hauled train stands longer at a terminus with no run-round track: a shunting locomotive comes to draw the coaches off so the train engine can get round.</summary>
        public const int NoLoopSeconds = 2 * Seconds;

        /// <summary>
        /// Whether a train of this kind runs round its coaches at a terminus: a
        /// passenger train hauled by one locomotive (one end car) that neither
        /// works push-pull nor pushes uphill. False for road vehicles, trams,
        /// multiple units, trainsets and freight.
        /// </summary>
        public static bool Needs(TransitVehicleType type)
        {
            if (type == null || type.EndCars != 1 || type.PushPull || type.PushesUphill) return false;
            if (TrainRoutes.KindOf(type.Mode) == null) return false;
            return !TransitSystems.Of(type.Mode).Freight;
        }

        /// <summary>Seconds a train of this kind adds to its rest at a terminus: <see cref="Seconds"/> with a run-round track there, <see cref="NoLoopSeconds"/> without, 0 when it just reverses.</summary>
        public static int AtTerminus(TransitVehicleType type, bool hasLoop) =>
            !Needs(type) ? 0 : hasLoop ? Seconds : NoLoopSeconds;

        /// <summary>
        /// Seconds over one whole round a train of this kind spends running
        /// round: at each of <paramref name="termini"/>, the longer wait at the
        /// <paramref name="terminiWithoutLoop"/> of them with no run-round track.
        /// This is what the vehicle count a headway needs adds for it
        /// (<see cref="ServicePlan"/>). A line with one terminus is a loop: its
        /// trains go on round and never reverse, so 0.
        /// </summary>
        public static int OverRound(TransitVehicleType type, int termini, int terminiWithoutLoop)
        {
            if (!Needs(type) || termini < 2) return 0;
            int without = Math.Max(0, Math.Min(termini, terminiWithoutLoop));
            return (termini - without) * Seconds + without * NoLoopSeconds;
        }

        /// <summary>
        /// Whether a terminus has a run-round track: some track the train may
        /// stand on there is no single-track section (<see cref="Rail.SingleTrack"/>),
        /// so there is another way beside it, a loop or a second station track.
        /// <paramref name="blocks"/> are the blocks of the tracks the platform
        /// stands beside; none (a stop not found on the track) counts as having
        /// one, so a line that is cut anyway is not warned twice.
        /// </summary>
        public static bool HasLoop(IEnumerable<long> blocks, ICollection<long> singleTrack)
        {
            bool any = false;
            foreach (long b in blocks)
            {
                any = true;
                if (singleTrack == null || !singleTrack.Contains(b)) return true;
            }

            return !any;
        }

        /// <summary>
        /// Whether a push-pull train's locomotive is at the front of it now
        /// (#592): such a train reverses at a terminus without running round,
        /// so its locomotive, fixed at one end, leads on the way out from the
        /// first terminus and trails (pushing) on the way back.
        /// <paramref name="at"/> is the place of the round it is at or last
        /// left (-1 at the depot), <paramref name="farTerminus"/> the place of
        /// the far terminus. A standing train still faces the way it arrived,
        /// so at the far terminus its locomotive is still in front, and at the
        /// first terminus it is behind until the train sets off.
        /// </summary>
        public static bool PushPullLocoAtFront(int at, int farTerminus, bool standing)
        {
            if (at < 0 || farTerminus <= 0) return true;
            return standing ? at > 0 && at <= farTerminus : at < farTerminus;
        }

        /// <summary>Share of the run-round spent crossing from the platform track onto the loop, and back onto it behind the coaches, each.</summary>
        public const float CrossShare = 0.15f;

        /// <summary>
        /// Where a running-round locomotive is drawn, <paramref name="phase"/>
        /// (0 to 1) through its run-round, beside a standing train of
        /// <paramref name="cars"/> cars of <paramref name="carMetres"/>:
        /// <paramref name="along"/> is how far its front is behind the train's
        /// front, metres; <paramref name="aside"/> how far across to the loop
        /// (0 on the platform track, 1 on the loop); <paramref name="turned"/>
        /// whether it leads the other way (it does once it sets off back along
        /// the coaches, and departs so). It crosses to the loop at the head,
        /// runs back past the coaches, and crosses back to couple up behind the
        /// last one, where it stays until the train leaves.
        /// </summary>
        public static void LocoPlace(float phase, int cars, float carMetres, out float along, out float aside, out bool turned)
        {
            float p = Math.Max(0f, Math.Min(1f, phase));
            float back = Math.Max(1, cars) * Math.Max(0f, carMetres);
            if (p < CrossShare)
            {
                along = 0f;
                aside = p / CrossShare;
                turned = false;
            }
            else if (p < 1f - CrossShare)
            {
                along = back * (p - CrossShare) / (1f - 2f * CrossShare);
                aside = 1f;
                turned = true;
            }
            else
            {
                along = back;
                aside = (1f - p) / CrossShare;
                turned = true;
            }
        }
    }
}
