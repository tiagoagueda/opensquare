using System;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// An entrance trains must slow down for (#1679): too short a hood for the line's speed
    /// (<see cref="PressureWave"/>). The wave starts as a train drives in, so only trains going in are held,
    /// from the front of the hood until their last car is inside; those coming out are not.
    /// </summary>
    public readonly struct SlowMouth
    {
        /// <summary>Where it is along its segment, a share of its length from its start.</summary>
        public readonly float At;

        /// <summary>Whether trains running from the segment's start to its end go in here; else those the other way.</summary>
        public readonly bool Forward;

        /// <summary>The speed trains go in at, m/s, and the metres of hood before the mouth, where they must be down to it.</summary>
        public readonly float Speed, Hood;

        public SlowMouth(float at, bool forward, float speed, float hood)
        {
            At = at;
            Forward = forward;
            Speed = speed;
            Hood = hood;
        }
    }

    public static class TunnelMouths
    {
        /// <summary>A line within this of the safe speed runs on: safe speeds are rounded down to 5 km/h.</summary>
        const float Rounding = 5f;

        /// <summary>The speed trains must be down to at an entrance, km/h; 0 when the line's own <paramref name="lineKmh"/> is safe there.</summary>
        public static float SlowTo(TunnelUse use, float lineKmh, float hood, float freeArea, float tunnelLength)
        {
            float safe = PressureWave.SafeSpeedKmh(use, hood, freeArea, tunnelLength);
            return safe < lineKmh - Rounding ? safe : 0f;
        }

        /// <summary>The slow stretch a mouth lays on a track, metres along it as a train going in runs it: it starts before the track when the hood does.</summary>
        public static Rail.SpeedStretch Stretch(in SlowMouth mouth, float trackLength)
        {
            float at = (mouth.Forward ? mouth.At : 1f - mouth.At) * trackLength;
            return new Rail.SpeedStretch(at - Math.Max(0f, mouth.Hood), at + 1f, mouth.Speed);
        }
    }

    /// <summary>What a new entrance, a longer hood or more equipment on a finished tunnel costs, and how long the works take (#1679).</summary>
    public static class TunnelEntranceWorks
    {
        /// <summary>The kind a hood of this length is built as, for an entrance asked for as a hood.</summary>
        public static TunnelPortalKind HoodKind(float hood) => hood > TunnelPortals.PlainHoodMax ? TunnelPortalKind.VentedHood : TunnelPortalKind.Hood;

        public static bool IsHood(TunnelPortalKind kind) => kind == TunnelPortalKind.Hood || kind == TunnelPortalKind.VentedHood;

        /// <summary>
        /// Why an entrance of this kind and hood cannot be built on a tunnel of this use, in English for the
        /// UI to translate, or null.
        /// </summary>
        public static string Problem(TunnelUse use, TunnelPortalKind kind, float hood)
        {
            if (kind == TunnelPortalKind.Auto || !TunnelPortals.Allows(use, kind)) return Localization.Translations.Mark("This tunnel cannot have that kind of entrance.");
            if (IsHood(kind) && !(hood > 0f && hood <= PressureWave.MaxHood)) return Localization.Translations.Mark("That hood is too short or too long.");
            return null;
        }

        /// <summary>The price of an entrance by itself, cents; one an older save does not name counts as a headwall.</summary>
        public static long PriceCents(TunnelRules rules, TunnelUse use, TunnelPortalKind kind, float hood, float totalWidth) =>
            (long)Math.Round(TunnelPortals.CostCents(kind == TunnelPortalKind.Auto ? TunnelPortalKind.Headwall : kind, totalWidth, hood, rules.PortalCents, rules.HoodPerMetreCents) * rules.For(use).PortalShare);

        /// <summary>
        /// Its price, cents: what the new entrance costs above the one there, and a share of the new one's for
        /// clearing the old and working beside traffic. Nothing is paid back for a cheaper one.
        /// </summary>
        public static long CostCents(TunnelRules rules, TunnelUse use, TunnelPortalKind from, float fromHood, TunnelPortalKind to, float toHood, float totalWidth)
        {
            if (from == to && Math.Abs(fromHood - toHood) < 0.5f) return 0;
            long before = PriceCents(rules, use, from, fromHood, totalWidth);
            long after = PriceCents(rules, use, to, toHood, totalWidth);
            return Math.Max(0, after - before) + (long)Math.Round(after * rules.Running.EntranceAlterShare);
        }

        /// <summary>Days of works; trains run on meanwhile, the works being done beside the line and at night.</summary>
        public static int Days(TunnelRules rules, float fromHood, float toHood) =>
            Math.Max(1, (int)Math.Ceiling(rules.Running.EntranceDays + rules.Running.HoodDaysPerMetre * Math.Max(0f, toHood - fromHood)));

        /// <summary>The price of fitting ducts or cooling to a tunnel that has <paramref name="has"/>, cents.</summary>
        public static long FittingsCents(TunnelRules rules, TunnelFittings has, TunnelFittings wanted, double metres)
        {
            TunnelFittings more = wanted & ~has;
            double cents = 0.0;
            if ((more & TunnelFittings.ReliefDucts) != 0) cents += metres * rules.ReliefDuctPerMetreCents;
            if ((more & TunnelFittings.Cooling) != 0) cents += metres * rules.CoolingPerMetreCents;
            return (long)Math.Round(cents);
        }
    }
}
