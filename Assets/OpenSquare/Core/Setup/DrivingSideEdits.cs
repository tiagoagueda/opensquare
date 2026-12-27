namespace OpenSquare.Core.Setup
{
    /// <summary>The kinds of network whose traffic keeps to a side of its own (<see cref="TrafficSides"/>, issue #1729).</summary>
    public enum SideNetwork : byte
    {
        Road,
        HeavyRail,
        LightRail,
        Tram,
        Metro,
    }

    /// <summary>
    /// Changing the sides of the road and track on a map (issue #1729): who may, the sides per kind of network by name, and
    /// the console's words for them. Plain data, so it is tested without the game.
    /// </summary>
    public static class DrivingSideEdits
    {
        public static readonly SideNetwork[] Networks =
        {
            SideNetwork.Road, SideNetwork.HeavyRail, SideNetwork.LightRail, SideNetwork.Tram, SideNetwork.Metro,
        };

        /// <summary>The choices in the order the brush shows them.</summary>
        public static readonly DrivingSide[] Choices = { DrivingSide.Left, DrivingSide.Right, DrivingSide.Reverse, DrivingSide.Default };

        /// <summary>Whether sides may be painted and areas flagged: in the scenario editor, or in a game with god mode, never in a normal one.</summary>
        public static bool Allowed(bool inScenarioEditor) => Allowed(inScenarioEditor, GameSetup.Current);

        /// <summary>See <see cref="Allowed(bool)"/>, for a game set up as <paramref name="setup"/>.</summary>
        public static bool Allowed(bool inScenarioEditor, GameSetup setup) => inScenarioEditor || (setup != null && setup.Has(Cheats.GodModeGovernment));

        /// <summary>Whether a value is one of the four choices (a peer's bytes may hold any).</summary>
        public static bool IsValid(DrivingSide side) => side <= DrivingSide.Reverse;

        /// <summary>See <see cref="IsValid(DrivingSide)"/>, for every kind of network.</summary>
        public static bool IsValid(DrivingSides sides)
        {
            foreach (SideNetwork network in Networks)
            {
                if (!IsValid(Of(sides, network))) return false;
            }

            return true;
        }

        /// <summary>The side asked for on one kind of network.</summary>
        public static DrivingSide Of(DrivingSides sides, SideNetwork network) => network switch
        {
            SideNetwork.HeavyRail => sides.HeavyRail,
            SideNetwork.LightRail => sides.LightRail,
            SideNetwork.Tram => sides.Tram,
            SideNetwork.Metro => sides.Metro,
            _ => sides.Road,
        };

        /// <summary>The same sides with one kind of network's changed.</summary>
        public static DrivingSides With(DrivingSides sides, SideNetwork network, DrivingSide side)
        {
            switch (network)
            {
                case SideNetwork.HeavyRail: sides.HeavyRail = side; break;
                case SideNetwork.LightRail: sides.LightRail = side; break;
                case SideNetwork.Tram: sides.Tram = side; break;
                case SideNetwork.Metro: sides.Metro = side; break;
                default: sides.Road = side; break;
            }

            return sides;
        }

        /// <summary>The choice after this one, round and round: an area's button goes through them.</summary>
        public static DrivingSide Next(DrivingSide side) => side >= DrivingSide.Reverse ? DrivingSide.Default : side + 1;

        /// <summary>The console's word for a side: "left".</summary>
        public static string Word(DrivingSide side) => side switch
        {
            DrivingSide.Right => "right",
            DrivingSide.Left => "left",
            DrivingSide.Reverse => "reverse",
            _ => "default",
        };

        /// <summary>The console's word for a kind of network: "heavyrail".</summary>
        public static string Word(SideNetwork network) => network switch
        {
            SideNetwork.HeavyRail => "heavyrail",
            SideNetwork.LightRail => "lightrail",
            SideNetwork.Tram => "tram",
            SideNetwork.Metro => "metro",
            _ => "road",
        };

        /// <summary>Reads <see cref="Word(DrivingSide)"/>, in any case.</summary>
        public static bool TryParse(string word, out DrivingSide side)
        {
            foreach (DrivingSide s in Choices)
            {
                if (!string.Equals(Word(s), word, System.StringComparison.OrdinalIgnoreCase)) continue;
                side = s;
                return true;
            }

            side = DrivingSide.Default;
            return false;
        }

        /// <summary>Reads <see cref="Word(SideNetwork)"/>, in any case.</summary>
        public static bool TryParse(string word, out SideNetwork network)
        {
            foreach (SideNetwork n in Networks)
            {
                if (!string.Equals(Word(n), word, System.StringComparison.OrdinalIgnoreCase)) continue;
                network = n;
                return true;
            }

            network = SideNetwork.Road;
            return false;
        }
    }

    /// <summary>
    /// Where the arrows of the driving-side brush lie on a road or track (issue #1729): how big for how far away they are
    /// seen from, how far apart, and which half of the road each direction's arrow lies in.
    /// </summary>
    public static class DrivingSideArrows
    {
        public const float MinLength = 5f, MaxLength = 160f;

        /// <summary>An arrow's length for the camera's distance to what it looks at, metres: about the same size on the screen from anywhere.</summary>
        public static float Length(float viewDistance)
        {
            float length = viewDistance * 0.03f;
            return length > MinLength ? (length < MaxLength ? length : MaxLength) : MinLength; // NaN: the shortest
        }

        /// <summary>An arrow's whole width, metres.</summary>
        public static float Width(float length) => length * 0.5f;

        /// <summary>From one pair of arrows to the next, metres.</summary>
        public static float Spacing(float length) => length * 5f;

        /// <summary>How many arrows a stretch gets along it: one in its middle, more on a long one; none on one too short to show it.</summary>
        public static int Along(float stretch, float length)
        {
            if (!(stretch >= length)) return 0;
            int n = (int)(stretch / Spacing(length));
            return n < 1 ? 1 : n;
        }

        /// <summary>
        /// How far from the middle of the road the arrow of one direction lies, metres, positive to the right looking from the
        /// segment's start to its end: traffic that keeps right has its forward arrow right of the middle and the one coming
        /// back left of it, traffic that keeps left the other way round. Far enough that the two never touch.
        /// </summary>
        public static float Across(TrafficSide side, bool forward, float halfWidth, float length)
        {
            float half = halfWidth * 0.5f, apart = Width(length) * 0.6f;
            float across = half > apart ? half : apart;
            return (side == TrafficSide.Right) == forward ? across : -across;
        }
    }
}
