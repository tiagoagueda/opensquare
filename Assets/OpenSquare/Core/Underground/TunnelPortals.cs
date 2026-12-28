using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Underground
{
    /// <summary>The kinds of tunnel entrance (#1679). Part of the save format: append only.</summary>
    public enum TunnelPortalKind : byte
    {
        /// <summary>The game picks (<see cref="TunnelPortals.Suggested"/>).</summary>
        Auto,
        /// <summary>A concrete wall across the cutting, with wing walls.</summary>
        Headwall,
        /// <summary>The bore's lining runs out and is cut along the slope.</summary>
        Sloped,
        /// <summary>A short collar in a rock face.</summary>
        CliffFace,
        /// <summary>A flat-roofed box at the end of a walled ramp: underpasses, metros, busways.</summary>
        OpenBox,
        /// <summary>A headwall behind screens that dim the daylight for drivers.</summary>
        DaylightScreens,
        /// <summary>A wider hood before the mouth, so fast trains push the air in gradually.</summary>
        Hood,
        /// <summary>A long hood with vents along its side.</summary>
        VentedHood,
        /// <summary>A walled ramp down the middle of a street: trams.</summary>
        StreetRamp,
        /// <summary>A stone or concrete arch over the water: canals, old lines, foot tunnels.</summary>
        Arch,
        /// <summary>A vacuum tube passes through a sealed collar in the wall.</summary>
        TubeCollar,
    }

    /// <summary>What a portal is chosen by.</summary>
    public struct PortalSite
    {
        public TunnelUse Use;

        /// <summary>The tunnel's length, and the line's or road's speed at the portal, km/h.</summary>
        public float Length;
        public float SpeedKmh;

        /// <summary>Free area of the bore over the rails, m².</summary>
        public float FreeArea;

        /// <summary>Slope of the ground over the portal (rise over run), and what it is.</summary>
        public float GroundSlope;
        public DigClass Ground;

        /// <summary>The first stretch is dug from the surface as a box.</summary>
        public bool Box;

        /// <summary>The track runs in a street at the portal.</summary>
        public bool InStreet;

        /// <summary>The line goes straight into the hillside, without a cutting (#1763).</summary>
        public bool Straight;
    }

    /// <summary>Which entrance a tunnel gets, which it may have, and what it costs (#1679).</summary>
    public static class TunnelPortals
    {
        /// <summary>Longest hood without vents; a longer one is vented.</summary>
        public const float PlainHoodMax = 60f;

        /// <summary>Ground steeper than this in rock gets a cliff face; flatter than the second a box or a headwall.</summary>
        public const float CliffSlope = 1.0f;
        public const float SlopedFrom = 0.25f;

        /// <summary>Roads at least this fast, in tunnels at least this long, get daylight screens.</summary>
        public const float ScreensFromKmh = 80f;
        public const float ScreensFromLength = 1_000f;

        /// <summary>The entrance the game picks.</summary>
        public static TunnelPortalKind Suggested(in PortalSite s)
        {
            switch (s.Use)
            {
                case TunnelUse.VacuumTube when s.Straight && s.Ground != DigClass.Soil && s.GroundSlope >= CliffSlope: return TunnelPortalKind.CliffFace;
                case TunnelUse.VacuumTube: return TunnelPortalKind.TubeCollar;
                case TunnelUse.Canal: return TunnelPortalKind.Arch;
                case TunnelUse.Tram when s.InStreet:
                case TunnelUse.LightRail when s.InStreet:
                case TunnelUse.BusRoad when s.InStreet: return TunnelPortalKind.StreetRamp;
            }

            float hood = PressureWave.HoodLength(s.Use, s.SpeedKmh, s.FreeArea, s.Length);
            if (hood > 0f) return hood > PlainHoodMax ? TunnelPortalKind.VentedHood : TunnelPortalKind.Hood;
            if (s.Ground != DigClass.Soil && s.GroundSlope >= CliffSlope) return TunnelPortalKind.CliffFace;
            if (s.Use == TunnelUse.Road && s.SpeedKmh >= ScreensFromKmh && s.Length >= ScreensFromLength) return TunnelPortalKind.DaylightScreens;
            // No ramp to stand a box at the end of, and no slope over the mouth to cut the lining along: a wall at the hill's foot.
            if (s.Straight) return TunnelPortalKind.Headwall;
            if (s.Box) return TunnelPortalKind.OpenBox;
            return s.GroundSlope >= SlopedFrom ? TunnelPortalKind.Sloped : TunnelPortalKind.Headwall;
        }

        /// <summary>The name of a kind of entrance, in English (translated when shown).</summary>
        public static string Name(TunnelPortalKind kind) => kind switch
        {
            // TRANSLATORS: A kind of tunnel entrance: a plain concrete wall. Short text: keep the translation short too
            TunnelPortalKind.Headwall => Translations.Mark("Straight wall"),
            // TRANSLATORS: A kind of tunnel entrance: the tube is cut along the slope of the hill. Short text: keep the translation short too
            TunnelPortalKind.Sloped => Translations.Mark("Cut along the slope"),
            // TRANSLATORS: A kind of tunnel entrance: a short collar in a rock face. Short text: keep the translation short too
            TunnelPortalKind.CliffFace => Translations.Mark("In the rock face"),
            // TRANSLATORS: A kind of tunnel entrance: a flat-roofed box at the end of a ramp. Short text: keep the translation short too
            TunnelPortalKind.OpenBox => Translations.Mark("Box and ramp"),
            // TRANSLATORS: A kind of tunnel entrance: screens over the road that dim the daylight for drivers. Short text: keep the translation short too
            TunnelPortalKind.DaylightScreens => Translations.Mark("Daylight screens"),
            // TRANSLATORS: A kind of tunnel entrance: a long roof before it, so fast trains push the air in gradually. Short text: keep the translation short too
            TunnelPortalKind.Hood => Translations.Mark("Hood for fast trains"),
            // TRANSLATORS: A kind of tunnel entrance: a long roof with openings along it, for fast trains. Short text: keep the translation short too
            TunnelPortalKind.VentedHood => Translations.Mark("Vented hood for fast trains"),
            // TRANSLATORS: A kind of tunnel entrance: trams go down a ramp in the middle of a street. Short text: keep the translation short too
            TunnelPortalKind.StreetRamp => Translations.Mark("Ramp in the street"),
            // TRANSLATORS: A kind of tunnel entrance: a stone or concrete arch. Short text: keep the translation short too
            TunnelPortalKind.Arch => Translations.Mark("Arch"),
            // TRANSLATORS: A kind of tunnel entrance: a vacuum tube passes through a sealed ring in the wall. Short text: keep the translation short too
            TunnelPortalKind.TubeCollar => Translations.Mark("Sealed collar"),
            // TRANSLATORS: The kind of tunnel entrance is left to the game. Short text: keep the translation short too
            _ => Translations.Mark("Entrance as the site suggests"),
        };

        /// <summary>Whether a player may give a tunnel of this use this kind.</summary>
        public static bool Allows(TunnelUse use, TunnelPortalKind kind)
        {
            switch (kind)
            {
                case TunnelPortalKind.Auto: return true;
                case TunnelPortalKind.TubeCollar: return use == TunnelUse.VacuumTube;
                case TunnelPortalKind.DaylightScreens: return TunnelUses.IsRoad(use);
                case TunnelPortalKind.Hood:
                case TunnelPortalKind.VentedHood: return use == TunnelUse.MainLine || use == TunnelUse.HighSpeed || use == TunnelUse.Maglev;
                // A street too, with or without trams, trolleybuses or bus lanes among its cars (#1763).
                case TunnelPortalKind.StreetRamp: return use == TunnelUse.Tram || use == TunnelUse.LightRail || TunnelUses.IsRoad(use);
                // A vacuum tube passes a sealed ring in any of these (#1763); its collar is its plain wall, and it has no use for an arch.
                case TunnelPortalKind.Sloped:
                case TunnelPortalKind.CliffFace:
                case TunnelPortalKind.OpenBox: return true;
                default: return use != TunnelUse.VacuumTube;
            }
        }

        /// <summary>
        /// The entrance and hood built at one end (#1679): the player's own choice where it is allowed, else the
        /// one the game picks. False when the choice is not allowed for what runs inside; the game's is given then.
        /// </summary>
        public static bool Choose(in PortalSite s, TunnelPortalKind asked, float askedHood, out TunnelPortalKind kind, out float hood)
        {
            bool allowed = Allows(s.Use, asked);
            float needed = PressureWave.HoodLength(s.Use, s.SpeedKmh, s.FreeArea, s.Length);
            kind = Suggested(s);
            hood = needed;
            if (allowed && askedHood > 0f && Allows(s.Use, TunnelPortalKind.Hood) && (asked == TunnelPortalKind.Auto || IsHood(asked)))
            {
                hood = Math.Min(PressureWave.MaxHood, askedHood);
                kind = hood > PlainHoodMax ? TunnelPortalKind.VentedHood : TunnelPortalKind.Hood;
            }

            if (allowed && asked != TunnelPortalKind.Auto)
            {
                if (!IsHood(asked))
                {
                    kind = asked;
                    hood = 0f;
                }
                else
                {
                    hood = Math.Max(hood, MinHood);
                    kind = hood > PlainHoodMax ? TunnelPortalKind.VentedHood : asked;   // a long hood is always vented
                }
            }

            return allowed;
        }

        /// <summary>Whether a kind stands at the end of a walled ramp, so that the line comes down to it in one unless the player says otherwise (#1763).</summary>
        public static bool OnRamp(TunnelPortalKind kind) => kind == TunnelPortalKind.OpenBox || kind == TunnelPortalKind.StreetRamp;

        /// <summary>The approach a mouth is asked to have, given the entrance asked for: a box or a ramp in the street comes with its cutting.</summary>
        public static MouthApproach ApproachFor(MouthApproach asked, TunnelPortalKind kind, bool inStreet) =>
            asked == MouthApproach.Auto && (OnRamp(kind) || (inStreet && kind == TunnelPortalKind.Auto)) ? MouthApproach.Cutting : asked;

        /// <summary>Shortest hood built where a player asks for one that is not needed.</summary>
        public const float MinHood = 15f;

        static bool IsHood(TunnelPortalKind kind) => kind == TunnelPortalKind.Hood || kind == TunnelPortalKind.VentedHood;

        /// <summary>
        /// Price of one entrance: the kind's share of the rules' portal (which is a road's or main line's
        /// headwall with its control building), by the bore's width, and a hood by the metre.
        /// </summary>
        public static long CostCents(TunnelPortalKind kind, float totalWidth, float hoodLength, long portalCents, long hoodPerMetreCents)
        {
            double share = kind switch
            {
                TunnelPortalKind.Sloped => 0.8,
                TunnelPortalKind.CliffFace => 0.6,
                TunnelPortalKind.OpenBox => 0.7,
                TunnelPortalKind.DaylightScreens => 1.5,
                TunnelPortalKind.StreetRamp => 0.5,
                TunnelPortalKind.Arch => 0.5,
                _ => 1.0,
            };
            double width = Math.Max(0.2, Math.Min(2.5, totalWidth / 12.0));   // a two-lane road's bore is about 12 m outside
            double cost = portalCents * share * width;
            if (kind == TunnelPortalKind.Hood || kind == TunnelPortalKind.VentedHood) cost += Math.Max(0f, hoodLength) * (double)hoodPerMetreCents * width;
            return (long)Math.Round(cost);
        }
    }

    /// <summary>
    /// The pressure wave a fast train sends through a tunnel, heard as a boom at the far mouth (#1679).
    /// Its steepness grows with the cube of the train's speed and falls with the bore's free area, and an
    /// entrance hood spreads it over the hood's length. The game does not play the boom: trains slow down
    /// to a speed the entrance can take. A simple model, set so that a Shinkansen bore (63.4 m²) needs none
    /// to 180 km/h, about 33 m at 300 and 42 m at 320 km/h (RTRI: 30 to 50 m), and well over 100 m at a maglev's 500 km/h.
    /// </summary>
    public static class PressureWave
    {
        public const float FreeSpeedKmh = 180f;
        public const float ReferenceArea = 63.4f;

        /// <summary>Metres over which a bare mouth of the reference bore lets the pressure rise.</summary>
        public const float BareRise = 9f;

        /// <summary>From this length the wave has its full strength; shorter tunnels make less of it.</summary>
        public const float FullLength = 1_000f;

        public const float MaxHood = 250f;

        static bool Matters(TunnelUse use) => use == TunnelUse.MainLine || use == TunnelUse.HighSpeed || use == TunnelUse.Maglev;

        static double Strength(float freeArea, float length) =>
            ReferenceArea / Math.Max(10f, freeArea) * Math.Min(1.0, Math.Max(0f, length) / FullLength);

        /// <summary>The hood trains at this speed need, metres; 0 for none.</summary>
        public static float HoodLength(TunnelUse use, float speedKmh, float freeArea, float length)
        {
            if (!Matters(use)) return 0f;
            double u = speedKmh / FreeSpeedKmh;
            double hood = BareRise * (u * u * u * Strength(freeArea, length) - 1.0);
            return hood < 5.0 ? 0f : (float)Math.Min(MaxHood, Math.Ceiling(hood));
        }

        /// <summary>The fastest a train may enter with this hood, km/h, rounded down to 5; infinite where the wave does not matter.</summary>
        public static float SafeSpeedKmh(TunnelUse use, float hoodLength, float freeArea, float length)
        {
            double strength = Strength(freeArea, length);
            if (!Matters(use) || strength <= 0.0) return float.PositiveInfinity;
            // A mouth is never held to less than the hood it was found not to need (5 m).
            double rise = (BareRise + Math.Max(5f, hoodLength)) / BareRise;
            double v = FreeSpeedKmh * Math.Pow(rise / strength, 1.0 / 3.0);
            return (float)(Math.Floor((v + 0.01) / 5.0) * 5.0);
        }
    }
}
