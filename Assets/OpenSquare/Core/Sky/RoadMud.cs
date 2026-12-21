using System;

namespace OpenSquare.Core.Sky
{
    /// <summary>How muddy a lane's surface gets after rain (#1138): dirt fully, gravel a quarter as much, the rest never.</summary>
    public enum MudClass : byte
    {
        None = 0,
        Gravel = 1,
        Dirt = 2,
    }

    /// <summary>
    /// Mud on dirt and gravel lanes (#1138), worked out from the weather alone: the
    /// ground's wetness (<see cref="WeatherState.GroundWetness"/>, which rises in
    /// rain and dries after it) makes mud on unpaved lanes, none while the ground is
    /// frozen. No state of its own, so nothing is saved and every machine agrees.
    /// In full mud a dirt lane keeps half its speed for cars, buses, cycles and
    /// people on foot (gravel a quarter of that loss); trams and trains are not
    /// slowed. Dry, a dirt path still slows people on foot a little
    /// (<see cref="DryWalkFactor"/>). Plain C#, no Unity.
    /// </summary>
    public static class RoadMud
    {
        /// <summary>Wetness below which the ground is merely damp: no mud.</summary>
        public const float DampLimit = 0.2f;

        /// <summary>Wetness at which mud is at its worst.</summary>
        public const float SoakedAt = 0.8f;

        /// <summary>The speed share left on a dirt lane in full mud.</summary>
        public const float FullMudSpeed = 0.5f;

        /// <summary>Steps the mud level is held in (so traffic works its speeds out again only when it changes in earnest).</summary>
        public const int Steps = 20;

        /// <summary>Mud on the ground now, 0 to 1, in steps of 1/<see cref="Steps"/>.</summary>
        public static float Level(in WeatherState w)
        {
            if (w.Temperature < 0f)
            {
                return 0f;
            }

            float t = Math.Max(0f, Math.Min(1f, (w.GroundWetness - DampLimit) / (SoakedAt - DampLimit)));
            return (float)Math.Round(t * Steps) / Steps;
        }

        /// <summary>The share of its mud a class of surface takes: 1 for dirt, a quarter for gravel, 0 otherwise.</summary>
        public static float Share(MudClass surface) => surface == MudClass.Dirt ? 1f : surface == MudClass.Gravel ? 0.25f : 0f;

        /// <summary>The speed share left on a lane in this much mud (1 when none; trams and trains pass <paramref name="slows"/> false).</summary>
        public static float SpeedFactor(float level, MudClass surface, bool slows = true) =>
            slows ? 1f - (1f - FullMudSpeed) * Math.Max(0f, Math.Min(1f, level)) * Share(surface) : 1f;

        /// <summary>People on foot keep this share of their speed on a dry unpaved path (dirt 0.8, gravel 0.9).</summary>
        public static float DryWalkFactor(MudClass surface) => surface == MudClass.Dirt ? 0.8f : surface == MudClass.Gravel ? 0.9f : 1f;

        /// <summary>How dark a wet unpaved surface is drawn at full mud: this share of its dry colour is lost on dirt (gravel a quarter of it).</summary>
        public const float FullMudDarkening = 0.4f;

        /// <summary>The share of its dry colour a surface keeps in this much mud: 1 when dry, 0.6 on dirt in full mud, 0.9 on gravel (#1138).</summary>
        public static float ColourFactor(float level, MudClass surface) =>
            1f - FullMudDarkening * Math.Max(0f, Math.Min(1f, level)) * Share(surface);

        /// <summary>The mud class of a surface (<see cref="Roads.Lanes.Surface"/>).</summary>
        public static MudClass ClassOf(Roads.Lanes.Surface surface) =>
            surface == Roads.Lanes.Surface.Dirt ? MudClass.Dirt : surface == Roads.Lanes.Surface.Gravel ? MudClass.Gravel : MudClass.None;

        /// <summary>
        /// Whether a wheelchair or pram can use a walking strip of this surface: only
        /// the firm, smooth ones (paved, setts and calçada count; gravel and dirt do not).
        /// </summary>
        public static bool StepFree(Roads.Lanes.Surface surface) =>
            surface != Roads.Lanes.Surface.Dirt && surface != Roads.Lanes.Surface.Gravel && surface != Roads.Lanes.Surface.Grass
            && surface != Roads.Lanes.Surface.Ballast;
    }
}
