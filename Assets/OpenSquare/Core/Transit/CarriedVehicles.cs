using System;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// How road vehicles from the city's demand share the places of the trains that carry them (issue #1581,
    /// docs/TRANSIT.md "Car shuttles"). Trains run on the movement clock, so each stands for as many real trains as
    /// the calendar runs faster than it (<c>BusService.TimeScale</c>: 24 at a day an hour, 720 at a month an hour),
    /// and its costs are booked that many times. A place aboard therefore stands for as many real vehicles.
    /// <para>There are two ways to keep fares in step with that, and a caller uses one of them, never both:</para>
    /// <para>- Vehicles that come from demand (a car trip with its weight, a shipment's lorry) are counted on the
    /// calendar. Each pays one fare, and <see cref="Places"/> says how many places they take: one for every
    /// <c>timeScale</c> of them.</para>
    /// <para>- A vehicle that itself runs on the movement clock (a coach of a line) takes a place each time and stands
    /// for as many as the train does: it pays <see cref="FareCents"/>.</para>
    /// Any service that carries vehicles may use it, with any fare. Whole numbers only, so every machine gets the same.
    /// </summary>
    public static class CarriedVehicles
    {
        /// <summary>
        /// The places that <paramref name="vehicles"/> real vehicles take on trains that each stand for
        /// <paramref name="timeScale"/>: 0 until enough of them have come. <paramref name="part"/> keeps those that did not
        /// make up a place yet, for the next call; the caller keeps and saves it, one for each queue.
        /// </summary>
        public static int Places(ref long part, int vehicles, int timeScale)
        {
            long scale = Math.Max(1, timeScale);
            // The pace may have changed since: what was left never makes up a place on its own.
            part = Math.Max(0, Math.Min(part, scale - 1)) + Math.Max(0, vehicles);
            long places = part / scale;
            part -= places * scale;
            return (int)places;
        }

        /// <summary>The most places <paramref name="vehicles"/> real vehicles may take at once, at least 1: what a quote asks room for.</summary>
        public static int PlacesAtMost(int vehicles, int timeScale)
        {
            long scale = Math.Max(1, timeScale);
            return (int)((Math.Max(1, vehicles) + scale - 1) / scale);
        }

        /// <summary>
        /// What <paramref name="aboard"/> vehicles that each take a place pay at <paramref name="fareCents"/> a vehicle:
        /// each stands for <paramref name="timeScale"/> real ones, as the train does in its costs.
        /// </summary>
        public static long FareCents(long fareCents, int aboard, int timeScale) =>
            Math.Max(0, fareCents) * Math.Max(0, aboard) * Math.Max(1, timeScale);
    }
}
