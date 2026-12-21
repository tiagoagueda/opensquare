using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>The families of railway catenary masts (#967), told by the wire's power system.</summary>
    public enum CatenaryFamily : byte
    {
        /// <summary>25 kV 50/60 Hz heavy rail: the pack's own H-beam masts and portals.</summary>
        Ac50Hz,

        /// <summary>15 kV 16.7 Hz (Germany, Austria, Switzerland, the Nordic lines).</summary>
        Ac16Hz7,

        /// <summary>3 kV DC.</summary>
        Dc3kV,

        /// <summary>1.5 kV DC, with beam portals as in Japan; also other DC voltages below 3 kV.</summary>
        Dc1500V,

        /// <summary>The US north-east corridor's bridges (25 kV 60 Hz, 12.5 kV): chosen by a ruleset, never from the power system alone.</summary>
        UsBridge,
    }

    /// <summary>The kinds of mast a family has, as the overhead wire presenter places them.</summary>
    public enum CatenaryPart : byte
    {
        Cantilever,
        TwinCantilever,
        Portal2,
        Portal4,
        Tension,
    }

    /// <summary>
    /// Which mast family a railway wire gets, and which model each part is (#967). A family's models are
    /// <c>core.europe-catenary/&lt;family&gt;-&lt;part&gt;</c>; the first family is the pack's original,
    /// unprefixed set, and any family whose model is missing falls back to it, so a pack with only
    /// some families still draws masts.
    /// </summary>
    public static class CatenaryFamilies
    {
        public const string Pack = "core.europe-catenary";

        /// <summary>The family for a wire's power system: AC at 16.7 Hz, DC at 3 kV, DC below it, else the heavy-rail default.</summary>
        public static CatenaryFamily Of(PowerSystem power)
        {
            if (power.IsNone) return CatenaryFamily.Ac50Hz;
            if (power.Ac) return power.FrequencyCentiHz < 3000 ? CatenaryFamily.Ac16Hz7 : CatenaryFamily.Ac50Hz;
            return power.Volts >= 3000 ? CatenaryFamily.Dc3kV : CatenaryFamily.Dc1500V;
        }

        /// <summary>
        /// The family a wire hangs from (#967): <paramref name="rule"/>, the kind's own choice in the region's
        /// rules (<c>catenary</c>), where it has one, else the power system's (<see cref="Of"/>).
        /// </summary>
        public static CatenaryFamily For(PowerSystem power, CatenaryFamily? rule) => rule ?? Of(power);

        /// <summary>
        /// Whether a family hangs two tracks from a portal rather than a twin mast between them (#967): the
        /// Japanese-style beam portals of the 1.5 kV DC family, and the US corridor's bridges.
        /// </summary>
        public static bool PrefersPortal(CatenaryFamily family) => family == CatenaryFamily.Dc1500V || family == CatenaryFamily.UsBridge;

        /// <summary>The family's word in a ruleset's <c>catenary</c> field.</summary>
        public static string Word(CatenaryFamily family) => family switch
        {
            CatenaryFamily.Ac16Hz7 => "ac-16hz7",
            CatenaryFamily.Dc3kV => "dc-3kv",
            CatenaryFamily.Dc1500V => "dc-1500v",
            CatenaryFamily.UsBridge => "us-bridge",
            _ => "ac-50hz",
        };

        /// <summary>A family from its word (<see cref="Word"/>), any case.</summary>
        public static bool TryParse(string word, out CatenaryFamily family)
        {
            foreach (CatenaryFamily f in (CatenaryFamily[])Enum.GetValues(typeof(CatenaryFamily)))
            {
                if (string.Equals(Word(f), word?.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    family = f;
                    return true;
                }
            }

            family = CatenaryFamily.Ac50Hz;
            return false;
        }

        static string Stem(CatenaryPart part) => part switch
        {
            CatenaryPart.Cantilever => "rail-cantilever-mast",
            CatenaryPart.TwinCantilever => "rail-twin-cantilever-mast",
            CatenaryPart.Portal2 => "rail-portal-2-track",
            CatenaryPart.Portal4 => "rail-portal-4-track",
            CatenaryPart.Tension => "rail-tension-mast",
            _ => throw new ArgumentOutOfRangeException(nameof(part)),
        };

        static string Prefix(CatenaryFamily family) => family switch
        {
            CatenaryFamily.Ac16Hz7 => "ac-16hz7-",
            CatenaryFamily.Dc3kV => "dc-3kv-",
            CatenaryFamily.Dc1500V => "dc-1500v-",
            CatenaryFamily.UsBridge => "us-bridge-",
            _ => string.Empty,
        };

        /// <summary>The model id of a part of a family; the original set for <see cref="CatenaryFamily.Ac50Hz"/>.</summary>
        public static string ModelId(CatenaryFamily family, CatenaryPart part) => $"{Pack}/{Prefix(family)}{Stem(part)}";

        /// <summary>The family's model if <paramref name="exists"/> says the pack has it, else the original set's.</summary>
        public static string Resolve(CatenaryFamily family, CatenaryPart part, Func<string, bool> exists)
        {
            string id = ModelId(family, part);
            return exists != null && exists(id) ? id : ModelId(CatenaryFamily.Ac50Hz, part);
        }
    }
}
