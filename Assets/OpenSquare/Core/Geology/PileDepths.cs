using System;

namespace OpenSquare.Core.Geology
{
    /// <summary>
    /// How deep the foundations of bridges and monorails go in the ground of a <see cref="GroundColumn"/> (issue #1716).
    /// A footing lies on ground that carries it, where that is near the surface; otherwise piles go down until the soil
    /// and rock along them hold as much as they would in even ground, for which the rules of
    /// <c>BridgeFoundations</c> give the depth. So they are short in rock, long in sand and longer in clay, and mud and
    /// peat hold nothing. Where the figures come from is in docs/design/UNDERGROUND.md. Basic arithmetic only: the same
    /// on every machine.
    /// </summary>
    public static class PileDepths
    {
        /// <summary>What a metre of even ground holds along a pile, kPa: between firm clay and medium dense sand.</summary>
        public const float EvenFriction = 50f;

        /// <summary>The first metres under the surface that hold nothing (the cap and loose ground), where they are not rock.</summary>
        public const float LooseTop = 3f;

        /// <summary>How far down a footing is dug to good ground before piles are cheaper, metres.</summary>
        public const float MaxDig = 5f;

        /// <summary>How far a footing goes into good ground, and a pile into sound rock, at least, metres.</summary>
        public const float FootingIn = 1f, PileIn = 2f;

        /// <summary>Deepest piles, metres.</summary>
        public const float MaxDepth = 80f;

        /// <summary>What ground carries at least under a small footing (firm clay, sand), and under a heavy one (sound rock: sandstone, limestone, granite), kPa.</summary>
        public const int Firm = 150, SoundRock = 1_000;

        /// <summary>
        /// What a metre of a material holds along a bored pile, kPa. Soils by the German tables (EA-Pfaehle); rock is an
        /// estimate, from the densest sand's up. Fill and peat settle and hold nothing; salt dissolves.
        /// </summary>
        public static float Friction(GroundMaterial material)
        {
            switch (material)
            {
                case GroundMaterial.None:
                case GroundMaterial.MadeGround:
                case GroundMaterial.Topsoil:
                case GroundMaterial.Peat:
                case GroundMaterial.RockSalt:
                    return 0f;
                case GroundMaterial.Silt:
                    return 25f;
                case GroundMaterial.Clay:
                    return 45f;
                case GroundMaterial.Sand:
                    return 65f;
                case GroundMaterial.Till:
                    return 75f;
                case GroundMaterial.Gravel:
                    return 105f;
                default:
                    return GroundMaterials.Props(material).BearingKPa >= SoundRock ? 500f : 130f;
            }
        }

        /// <summary>
        /// Whether a footing <paramref name="length"/> metres long can lie on ground that carries
        /// <paramref name="bearingKPa"/>, dug no more than <see cref="MaxDig"/> down, with nothing weaker below it as far
        /// down as it presses; and how deep it then goes.
        /// </summary>
        public static bool Footing(GroundColumn ground, int bearingKPa, float length, out float depth)
        {
            float good = 0f;
            foreach (Stratum s in ground.Strata)
            {
                if (ground.SurfaceY - s.TopY >= MaxDig + length) break;
                if (s.Props.BearingKPa < bearingKPa) good = ground.SurfaceY - s.BottomY;
            }

            depth = Math.Max(Thickness(length), good + FootingIn);
            return good <= MaxDig;
        }

        /// <summary>How deep a footing or a pile cap this long goes for its own thickness, metres.</summary>
        public static float Thickness(float length) => Math.Max(2.5f, 1f + 0.15f * length);

        /// <summary>How deep the piles go that are <paramref name="even"/> metres deep in even ground.</summary>
        /// <param name="ground">The ground there; null where it is not known, and taken to be even.</param>
        /// <param name="even">Their depth in even ground, metres.</param>
        /// <param name="scour">Metres of soil a river may wash away, which hold nothing.</param>
        public static float Piles(GroundColumn ground, float even, float scour)
        {
            if (ground == null) return even + scour;

            // Nothing holds in the loose first metres, but for rock, nor above ground that settles: it hangs on the pile
            // instead of holding it.
            float from = LooseTop + scour;
            foreach (Stratum s in ground.Strata)
            {
                float top = ground.SurfaceY - s.TopY;
                if (top >= from) break;
                if (s.Props.Hardness != Underground.DigClass.Soil && Friction(s.Material) > 0f) from = top;
            }

            foreach (Stratum s in ground.Strata)
            {
                if (ground.SurfaceY - s.TopY >= MaxDepth) break;
                if (s.Material == GroundMaterial.Peat || s.Material == GroundMaterial.MadeGround) from = Math.Max(from, ground.SurfaceY - s.BottomY);
            }

            float left = Math.Max(0f, even - LooseTop) * EvenFriction;
            foreach (Stratum s in ground.Strata)
            {
                float top = Math.Max(from, ground.SurfaceY - s.TopY), bottom = ground.SurfaceY - s.BottomY;
                if (top >= MaxDepth) break;
                float holds = Friction(s.Material);
                if (bottom <= top || holds <= 0f) continue;
                float into = left / holds;
                if (s.Props.BearingKPa >= SoundRock) into = Math.Max(PileIn, into);
                if (top + into <= bottom) return Math.Min(MaxDepth, top + into);
                left = Math.Max(0f, left - (bottom - top) * holds);
            }

            return MaxDepth;
        }
    }
}
