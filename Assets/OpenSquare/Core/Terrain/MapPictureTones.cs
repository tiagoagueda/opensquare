using Tone = OpenSquare.Core.Terrain.GroundLook.Tone;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The colours laid over the relief on the New game page's picture of an invented map (issue #1822): its land
    /// cover, nature reserves, waters and the road out. <see cref="Tone.A"/> is how much of the relief each hides.
    /// A picture only. Unity-free.
    /// </summary>
    public static class MapPictureTones
    {
        public static readonly Tone
            Woods = new Tone(48, 84, 44, 205),
            Heath = new Tone(140, 126, 84, 150),
            Wetland = new Tone(84, 136, 120, 170),
            Rock = new Tone(150, 146, 138, 180),
            Reserve = new Tone(24, 116, 70, 200),
            River = new Tone(56, 116, 156, 255),
            DryRiver = new Tone(196, 172, 128, 200),
            Snow = new Tone(240, 243, 246, 235),
            Road = new Tone(250, 214, 92, 255),
            RoadEdge = new Tone(60, 48, 30, 210);

        /// <summary>A cover's colour; open land and water show the relief as it is.</summary>
        public static Tone Of(LandCoverKind kind) => kind switch
        {
            LandCoverKind.Woods => Woods,
            LandCoverKind.Heath => Heath,
            LandCoverKind.Wetland => Wetland,
            LandCoverKind.Rock => Rock,
            LandCoverKind.Sand => GroundLook.Sand,
            LandCoverKind.Salt => GroundLook.Salt,
            _ => default,
        };

        /// <summary>Whether a pixel of a reserve falls on its hatching.</summary>
        public static bool Hatched(int i, int j) => (i + j) % 7 < 2;
    }
}
