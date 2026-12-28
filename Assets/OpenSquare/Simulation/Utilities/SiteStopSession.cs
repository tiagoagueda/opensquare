using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Facilities stopped because of where they stand (issue #1813): power
    /// stations with no dam to feed them and river waterworks on sea water,
    /// from games saved before such sites were refused, or that lost their
    /// dam since. Keeps which of them the player has been told of, so each
    /// notice comes once. Saved by <see cref="SiteStopSaveSection"/>. Main thread.
    /// </summary>
    public static class SiteStopSession
    {
        static readonly SortedSet<string> s_Told = new SortedSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Takes the facilities stopped now (their places as keys) and gives
        /// those the player has not been told of yet; from now on they have.
        /// One that works again is forgotten, so stopping again is told again;
        /// one out of use for another reason (<paramref name="away"/>: damaged,
        /// under flood water) is not, as nothing is known of it meanwhile.
        /// </summary>
        public static HashSet<string> Update(ICollection<string> stopped, ICollection<string> away = null)
        {
            var fresh = new HashSet<string>(stopped);
            fresh.ExceptWith(s_Told);
            if (away == null) s_Told.Clear();
            else s_Told.IntersectWith(away);
            s_Told.UnionWith(stopped);
            return fresh;
        }

        public static void Write(BinaryWriter w)
        {
            w.Write(s_Told.Count);
            foreach (string key in s_Told) w.Write(key);
        }

        public static void Read(BinaryReader r)
        {
            Reset();
            int count = BoundedRead.Count(r, 1, what: "the stopped facilities");
            for (int k = 0; k < count; k++) s_Told.Add(r.ReadString());
        }

        public static void Reset() => s_Told.Clear();

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();
    }

    /// <summary>
    /// The facilities stopped because of where they stand that the player was
    /// told of (issue #1813, <see cref="SiteStopSession"/>): a count, then the
    /// place of each. A save without it told of none, so each such facility
    /// is told of after loading.
    /// </summary>
    [SaveSection]
    public sealed class SiteStopSaveSection : SaveSection
    {
        public override string Id => "utilities.site-stops";
        public override int Version => 1;

        /// <summary>With the dams' power (159).</summary>
        public override int Order => 159;

        public override void Write(SaveWriter w) => SiteStopSession.Write(w.Out);

        public override void Read(SaveReader r) => SiteStopSession.Read(r.In);

        public override void ReadMissing(SaveReader r) => SiteStopSession.Reset();
    }
}
