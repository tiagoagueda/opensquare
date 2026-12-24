using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics.Policies;

namespace OpenSquare.Core.Districts
{
    /// <summary>What a district specialises in (issue #751). The value of its <see cref="PolicyDefaults.DistrictFocus"/> policy: append only.</summary>
    public enum DistrictFocusKind : byte
    {
        None = 0,
        Tourism = 1,
        Technology = 2,
        Port = 3,
        Farming = 4,
    }

    /// <summary>A policy that goes with a focus: put in force at a value, or repealed because it works against it.</summary>
    public readonly struct FocusCompanion
    {
        public readonly string PolicyId;

        /// <summary>The value proposed; null for the policy's default.</summary>
        public readonly int? Value;

        /// <summary>The focus wants it gone rather than in force.</summary>
        public readonly bool Off;

        public FocusCompanion(string policyId, int? value, bool off = false)
        {
            PolicyId = policyId;
            Value = value;
            Off = off;
        }

        /// <summary>Whether the district (or the town as a whole) already has it as the focus wants it.</summary>
        public bool IsSo(PolicyBook book, byte district)
        {
            bool inForce = book.At(PolicyId, district, out PolicyInForce now);
            if (Off) return !inForce;
            return inForce && (!Value.HasValue || now.Value == Value.Value);
        }
    }

    /// <summary>
    /// District specialisations (issue #751; docs/POLITICS.md, "District
    /// focus"). A focus is a district policy, voted like any other. Developers
    /// there build more of what it is about and less of what gets in its way;
    /// each has something else that comes with it, good and bad. It never
    /// changes how much the city wants in all, only where it is built. All
    /// shares are thousandths, 1000 for no change. Pure arithmetic.
    /// </summary>
    public static class DistrictFocus
    {
        /// <summary>Every focus, in the order the panel shows them.</summary>
        public static readonly DistrictFocusKind[] All =
        {
            DistrictFocusKind.Tourism, DistrictFocusKind.Technology, DistrictFocusKind.Port, DistrictFocusKind.Farming,
        };

        /// <summary>How likely developers are to build for each use (housing, shops, offices, industry, farming) in a district with the focus.</summary>
        static readonly int[][] s_Development =
        {
            new[] { 1000, 1000, 1000, 1000, 1000 },
            new[] { 900, 1500, 1100, 600, 1000 },  // hotels take shops' and offices' premises
            new[] { 1000, 1000, 1500, 800, 800 },
            new[] { 800, 1000, 1000, 1500, 800 },
            new[] { 700, 900, 800, 800, 1500 },
        };

        /// <summary>What an attraction in a tourism district counts for in drawing leisure guests.</summary>
        public const int TourismAttractionPermille = 1250;

        /// <summary>What homes let for in a technology district.</summary>
        public const int TechnologyRentPermille = 1050;

        static int Index(DistrictFocusKind focus) => (int)focus < s_Development.Length ? (int)focus : 0;

        /// <summary>
        /// How much likelier a developer is to build on a plot there: each use's
        /// share weighed by what the zone grows (<paramref name="useWeights"/>,
        /// indexed by <c>Core.Zoning.BuildingUse</c>).
        /// </summary>
        public static int DevelopmentPermille(DistrictFocusKind focus, IReadOnlyList<long> useWeights)
        {
            int[] shares = s_Development[Index(focus)];
            if (focus == DistrictFocusKind.None || useWeights == null) return 1000;
            long sum = 0, total = 0;
            for (int u = 0; u < useWeights.Count && u < shares.Length; u++)
            {
                long w = Math.Max(0, useWeights[u]);
                total += w;
                sum += w * shares[u];
            }

            return total <= 0 ? 1000 : (int)(sum / total);
        }

        /// <summary>How much a zone cares about broadband there (thousandths): half as much again in a technology district.</summary>
        public static int BroadbandSensitivity(DistrictFocusKind focus, int sensitivityPermille) =>
            focus == DistrictFocusKind.Technology ? Math.Min(1000, sensitivityPermille * 3 / 2) : sensitivityPermille;

        /// <summary>What an attraction there counts for.</summary>
        public static int AttractionPermille(DistrictFocusKind focus) => focus == DistrictFocusKind.Tourism ? TourismAttractionPermille : 1000;

        /// <summary>What homes there let for.</summary>
        public static int HomeRentPermille(DistrictFocusKind focus) => focus == DistrictFocusKind.Technology ? TechnologyRentPermille : 1000;

        /// <summary>Whether developers leave farm buildings standing there.</summary>
        public static bool KeepsFarms(DistrictFocusKind focus) => focus == DistrictFocusKind.Farming;

        static readonly FocusCompanion[] s_None = Array.Empty<FocusCompanion>();

        static readonly FocusCompanion[] s_Tourism =
        {
            new FocusCompanion(PolicyDefaults.ParkingCharges, null), new FocusCompanion(PolicyDefaults.SpeedLimit, 30),
        };

        static readonly FocusCompanion[] s_Technology =
        {
            new FocusCompanion(PolicyDefaults.CarShareZone, null), new FocusCompanion(PolicyDefaults.AutonomousVehicles, 2),
        };

        static readonly FocusCompanion[] s_Port = { new FocusCompanion(PolicyDefaults.LorryBan, null, off: true) };

        /// <summary>The policies that go with a focus; each is proposed and voted on its own.</summary>
        public static IReadOnlyList<FocusCompanion> Companions(DistrictFocusKind focus)
        {
            switch (focus)
            {
                case DistrictFocusKind.Tourism: return s_Tourism;
                case DistrictFocusKind.Technology: return s_Technology;
                case DistrictFocusKind.Port: return s_Port;
                default: return s_None;
            }
        }

        /// <summary>The focus of every district, by its number; null when none has one (the usual case, so askers can skip the lookup).</summary>
        public static DistrictFocusKind[] Table(PolicyBook book, PolicyCatalog catalog)
        {
            if (book == null || catalog == null) return null;
            DistrictFocusKind[] table = null;
            foreach (PolicyInForce p in book.All)
            {
                if (p.District == 0 || catalog.Find(p.Id)?.Mechanism != PolicyMechanism.DistrictFocus) continue;
                table ??= new DistrictFocusKind[256];
                // Two packages' policies both giving one: the first by id holds.
                if (table[p.District] == DistrictFocusKind.None && p.Value >= 1 && p.Value <= All.Length) table[p.District] = (DistrictFocusKind)p.Value;
            }

            return table;
        }

        /// <summary>The focus of one district.</summary>
        public static DistrictFocusKind Of(PolicyBook book, PolicyCatalog catalog, byte district) => Table(book, catalog)?[district] ?? DistrictFocusKind.None;

        /// <summary>The policy that gives districts their focus (a package may have replaced the built-in one); null when none does.</summary>
        public static PolicyDefinition Policy(PolicyCatalog catalog)
        {
            PolicyDefinition own = catalog?.Find(PolicyDefaults.DistrictFocus);
            return own != null && own.Mechanism == PolicyMechanism.DistrictFocus ? own : null;
        }

        /// <summary>A focus's name in English, for <see cref="Translations.T(string)"/>.</summary>
        public static string NameOf(DistrictFocusKind focus)
        {
            switch (focus)
            {
                // TRANSLATORS: What a district specialises in. Short text: keep the translation short too
                case DistrictFocusKind.Tourism: return Translations.Mark("Tourism");
                // TRANSLATORS: What a district specialises in. Short text: keep the translation short too
                case DistrictFocusKind.Technology: return Translations.Mark("Technology");
                // TRANSLATORS: What a district specialises in: a harbour and its industry. Short text: keep the translation short too
                case DistrictFocusKind.Port: return Translations.Mark("Port");
                // TRANSLATORS: What a district specialises in. Short text: keep the translation short too
                case DistrictFocusKind.Farming: return Translations.Mark("Farming");
                // TRANSLATORS: A district that specialises in nothing. Short text: keep the translation short too
                default: return Translations.Mark("No focus");
            }
        }

        /// <summary>The glyph a focus is shown with (core.pictures, <c>pictures/glyph</c>); null for none.</summary>
        public static string GlyphOf(DistrictFocusKind focus)
        {
            switch (focus)
            {
                case DistrictFocusKind.Tourism: return "camera";
                case DistrictFocusKind.Technology: return "cpu";
                case DistrictFocusKind.Port: return "ship";
                case DistrictFocusKind.Farming: return "tractor";
                default: return null;
            }
        }

        /// <summary>What a focus does, good and bad, in English, for <see cref="Translations.T(string)"/>.</summary>
        public static string Describe(DistrictFocusKind focus)
        {
            switch (focus)
            {
                case DistrictFocusKind.Tourism:
                    return Translations.Mark("Developers build more shops and hotels, and its attractions draw more visitors. Residents mind the noise and dearer homes.");
                case DistrictFocusKind.Technology:
                    return Translations.Mark("Developers build more offices, most of all where broadband is fast. Homes let for more.");
                case DistrictFocusKind.Port:
                    return Translations.Mark("Developers build more industry and warehouses and fewer homes. Residents mind the noise and the air.");
                case DistrictFocusKind.Farming:
                    return Translations.Mark("Developers build more farms, leave farm buildings standing and build fewer homes.");
                default: return string.Empty;
            }
        }
    }
}
