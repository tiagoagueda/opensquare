using System;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// The names of public services that changed (issue #1583). Rulesets,
    /// scenarios and career tables name a service by its category id
    /// (<c>education.primary</c>); schools and universities used to have names
    /// of their own there, which no category had, so what they said was never
    /// applied. Mods, scenarios and saves may still use those: every reader of
    /// service and feature ids passes them through <see cref="Canonical"/>.
    /// This table is the only place the old names are kept.
    /// </summary>
    public static class ServiceIds
    {
        static readonly (string old, string id)[] s_Renamed =
        {
            ("education_primary", "education.primary"),
            ("education_secondary", "education.secondary"),
            ("higher_education", "education.higher"),
        };

        // What a service id stands behind: a feature ("service.police") and a national asset ("services.health").
        static readonly string[] s_Prefixes = { "service.", "services." };

        /// <summary>
        /// The id in use today for a service id, a feature id (<c>service.education_primary</c>)
        /// or a national asset's key (<c>services.education_primary</c>); any other id comes back as it is.
        /// </summary>
        public static string Canonical(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            int start = 0;
            foreach (string prefix in s_Prefixes)
            {
                if (id.StartsWith(prefix, StringComparison.Ordinal)) start = prefix.Length;
            }

            foreach ((string old, string now) in s_Renamed)
            {
                if (id.Length - start == old.Length && string.CompareOrdinal(id, start, old, 0, old.Length) == 0) return id.Substring(0, start) + now;
            }

            return id;
        }

        /// <summary>True for a service category that had an old name (<c>education.higher</c>): what a ruleset said of it before #1583 was never applied.</summary>
        public static bool HadOldName(string categoryId)
        {
            foreach ((string _, string now) in s_Renamed)
            {
                if (string.Equals(categoryId, now, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        /// <summary>True for an id written with an old name.</summary>
        public static bool IsOldName(string id) => !string.Equals(Canonical(id), id, StringComparison.Ordinal);
    }
}
