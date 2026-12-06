using System;

namespace OpenSquare.UI
{
    /// <summary>
    /// The lenses on F1 to F4 (issue #478): the ids of the map modes the player put there, one per key, kept in
    /// the player's settings. A key with no lens holds an empty id. Unity-free, tested in .NET
    /// (<c>LensFollowTests</c>).
    /// </summary>
    public static class LensFavourites
    {
        /// <summary>F1 to F4.</summary>
        public const int Count = 4;

        /// <summary>A list as read from the settings file: exactly <see cref="Count"/> places, no lens twice.</summary>
        public static string[] Clean(string[] slots)
        {
            var kept = new string[Count];
            for (int i = 0; i < Count; i++)
            {
                string id = slots != null && i < slots.Length ? slots[i] : null;
                kept[i] = string.IsNullOrEmpty(id) || Array.IndexOf(kept, id) >= 0 ? string.Empty : id;
            }

            return kept;
        }

        /// <summary>The key (0 for F1) a lens is on, or -1.</summary>
        public static int SlotOf(string[] slots, string lens) => lens == null || slots == null ? -1 : Array.IndexOf(slots, lens);

        /// <summary>
        /// Takes the lens off its key if it is on one, else puts it on the first free key. False when all four are
        /// taken.
        /// </summary>
        public static bool Toggle(ref string[] slots, string lens)
        {
            slots = Clean(slots);
            int at = SlotOf(slots, lens);
            if (at >= 0)
            {
                slots[at] = string.Empty;
                return true;
            }

            int free = Array.IndexOf(slots, string.Empty);
            if (free < 0) return false;
            slots[free] = lens;
            return true;
        }
    }
}
