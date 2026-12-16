using System;

namespace OpenSquare.Core.Naming
{
    /// <summary>
    /// The names of residents and firms (issue #758), made from a culture's files: the
    /// Unity-free part of <c>ResidentNames</c>, which adds the running game's seed and
    /// region. Everything is a hash of the world seed and a persistent id, so every
    /// machine gives the same name and a reload does too; nothing is stored. Display
    /// only: the simulation never reads a name.
    /// </summary>
    public static class ResidentNameBook
    {
        /// <summary>Household roles as the code numbers them (<c>HouseholdRole</c>): a partner may keep their own family name, a lodger always has their own.</summary>
        public const int RolePartner = 1, RoleOther = 3;

        // Salts keep the draws of one id apart: a given name, a family name and a firm of the same number are not alike.
        const ulong GivenSalt = 0x6A09E667F3BCC908UL, FamilySalt = 0xBB67AE8584CAA73BUL, Family2Salt = 0x3C6EF372FE94F82BUL,
            OrderSalt = 0xA54FF53A5F1D36F1UL, FirmSalt = 0x510E527FADE682D1UL;

        /// <summary>
        /// A household's family name ("Costa"); with a culture that has no <c>person_order</c>,
        /// the whole name its <c>person</c> patterns give. Empty when no names are loaded.
        /// </summary>
        public static string Household(CultureNameCatalog catalog, string culture, uint seed, uint householdId)
        {
            CultureNameStyle style = catalog?.StyleFor(culture);
            if (style != null && HasOrder(style)) return Clean(Family(style, seed, FamilySalt, householdId));
            return catalog?.Generate(culture, CultureNameCatalog.Person, seed, householdId) ?? string.Empty;
        }

        /// <summary>
        /// A person's full name. The given name follows from the person and their sex; children, heads
        /// and (unless the culture says <c>spouses_keep_names</c>) partners take the household's family
        /// name, other members draw their own. Someone who moves out keeps the given name and a
        /// family name drawn from their own id; a head of the new household takes that household's.
        /// </summary>
        public static string Person(CultureNameCatalog catalog, string culture, uint seed, uint householdId, ulong personId, bool female, int role)
        {
            CultureNameStyle style = catalog?.StyleFor(culture);
            if (style == null || !HasOrder(style))
            {
                return catalog?.Generate(culture, CultureNameCatalog.Person, seed, personId) ?? string.Empty;
            }

            bool own = role == RoleOther || role == RolePartner && style.SpousesKeepNames;
            ulong familyKey = own ? personId : householdId;
            ulong familySalt = own ? FamilySalt ^ 0x1UL : FamilySalt;
            string given = Given(style, seed, personId, female);
            string family = Family(style, seed, familySalt, familyKey);
            string family2 = style.Part(CultureNameStyle.Family2Part) is string[] second ? Draw(second, seed, Family2Salt ^ familySalt, familyKey) : string.Empty;
            string order = Draw(style.PersonOrder, seed, OrderSalt, personId);
            return Clean(order.Replace("{given}", given).Replace("{family2}", family2).Replace("{family}", family));
        }

        /// <summary>A firm's name, in the culture's firm patterns; the industry only sets the order apart, so two firms of one id in different industries differ.</summary>
        public static string Firm(CultureNameCatalog catalog, string culture, uint seed, int firmId, string industryId)
        {
            ulong key = unchecked((ulong)(uint)firmId) ^ StableHash(industryId ?? string.Empty);
            return catalog?.Generate(culture, CultureNameCatalog.Firm, seed ^ 0x510E527Fu, key) ?? string.Empty;
        }

        static bool HasOrder(CultureNameStyle style) => style.PersonOrder.Length > 0;

        static string Given(CultureNameStyle style, uint seed, ulong personId, bool female)
        {
            string[] list = style.Part(female ? CultureNameStyle.GivenFemalePart : CultureNameStyle.GivenMalePart) ?? style.Part(CultureNameStyle.GivenPart);
            if (list == null)
            {
                // The file has only the other sex's list (or one of the two): that is better than no name.
                list = style.Part(CultureNameStyle.GivenMalePart) ?? style.Part(CultureNameStyle.GivenFemalePart);
            }

            return Draw(list, seed, GivenSalt, personId);
        }

        static string Family(CultureNameStyle style, uint seed, ulong salt, ulong key) => Draw(style.Part(CultureNameStyle.FamilyPart), seed, salt, key);

        static string Draw(string[] list, uint seed, ulong salt, ulong key)
        {
            if (list == null || list.Length == 0) return string.Empty;
            ulong h = CityNameCatalog.Mix(CityNameCatalog.Mix(seed ^ salt) ^ CityNameCatalog.Mix(key));
            return list[(int)(h % (ulong)list.Length)];
        }

        /// <summary>The same cleaning as every name: control characters out, runs of spaces folded, at most 40 characters.</summary>
        static string Clean(string name) => CityNameCatalog.Clean(name);

        static uint StableHash(string text)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in text) h = (h ^ c) * 16777619;
                return h;
            }
        }
    }
}
