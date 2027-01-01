namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// Which sounds are kept when more play than the sound engine mixes at once
    /// (the "Max Real Voices" of the project's audio settings), as
    /// <c>AudioSource.priority</c>: 0 is kept longest, 255 goes first. A sound
    /// that gives way is silent until there is room again (issue #1933).
    /// <c>GameAudio.Route</c> gives each source its channel's number; a player
    /// with a more urgent or less urgent sound passes its own.
    /// </summary>
    public static class SoundPriorities
    {
        public const int Music = 0;

        /// <summary>Clicks and alerts of the interface.</summary>
        public const int Interface = 16;

        /// <summary>The sirens of disaster and dam warnings.</summary>
        public const int WarningSirens = 32;

        /// <summary>Police, fire and ambulance sirens.</summary>
        public const int Sirens = 64;

        /// <summary>Level crossing bells.</summary>
        public const int Bells = 128;

        public const int Vehicles = 128;

        /// <summary>The background loops.</summary>
        public const int Ambience = 128;

        /// <summary>Cranes and drills.</summary>
        public const int BuildingSites = 192;

        /// <summary>Details of the background and other short sounds of the city: build actions, horns, thunder.</summary>
        public const int OneShots = 200;
    }
}
