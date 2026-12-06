namespace OpenSquare.Core.Keys
{
    /// <summary>
    /// Where a key is read. Two actions may share a key only when no moment has both of them listening:
    /// the same tool never, but two different tools may (R turns, [ and ] step the value; each tool has its own
    /// letters). The rules are in <see cref="Overlap"/>; docs/UI.md "Keys" says them in words.
    /// </summary>
    public static class KeyContexts
    {
        /// <summary>Always listening: the clock, the panels, the camera, the lenses.</summary>
        public const string Global = "global";

        /// <summary>The keys of every tool in hand: turn, step the value, confirm.</summary>
        public const string Tool = "tool";

        /// <summary>The dock's own keys: its categories and tabs.</summary>
        public const string Dock = "dock";

        /// <summary>Photo mode, while it is open.</summary>
        public const string Photo = "photo";

        public const string Road = "road", Terrain = "terrain", Utility = "utility", Dam = "dam", Transport = "transport",
            Service = "service", Props = "props", Parallel = "parallel";

        /// <summary>The contexts in the order the Keys tab lists them.</summary>
        public static readonly string[] Order =
        {
            Global, Dock, Tool, Road, Terrain, Utility, Transport, Service, Props, Dam, Parallel, Photo,
        };

        /// <summary>The English heading of a context, for the Keys tab.</summary>
        public static string Heading(string context)
        {
            switch (context)
            {
                case Global: return Localization.Translations.Mark("Everywhere");
                case Dock: return Localization.Translations.Mark("The dock");
                case Tool: return Localization.Translations.Mark("Any tool in hand");
                case Road: return Localization.Translations.Mark("Road tools");
                case Terrain: return Localization.Translations.Mark("Terrain tools");
                case Utility: return Localization.Translations.Mark("Pipes and cables");
                case Transport: return Localization.Translations.Mark("Transport tools");
                case Service: return Localization.Translations.Mark("Service buildings");
                case Props: return Localization.Translations.Mark("Props");
                case Dam: return Localization.Translations.Mark("Dams");
                case Parallel: return Localization.Translations.Mark("Parallel strands");
                case Photo: return Localization.Translations.Mark("Photo mode");
                default: return context ?? string.Empty;
            }
        }

        static bool IsTool(string context) =>
            context == Tool || context == Road || context == Terrain || context == Utility || context == Dam ||
            context == Transport || context == Service || context == Props || context == Parallel;

        /// <summary>Whether something can be listening for an action in <paramref name="a"/> and one in <paramref name="b"/> in the same moment.</summary>
        public static bool Overlap(string a, string b)
        {
            if (a == b) return true;
            if (a == Global || b == Global) return true;
            if (a == Photo || b == Photo) return false;
            if (a == Tool || b == Tool) return true;           // the shared tool keys reach every tool, and the dock beside it
            if (a == Dock) return IsTool(b) && b != Parallel;  // the parallel tool takes Tab for its strands
            if (b == Dock) return IsTool(a) && a != Parallel;
            return false;                                      // two different tools are never in hand together
        }
    }
}
