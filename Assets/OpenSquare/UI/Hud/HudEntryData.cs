using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.UI
{
    /// <summary>What a HUD entry's price is for.</summary>
    public enum HudPriceUnit
    {
        /// <summary>One building or piece placed.</summary>
        Each,
        /// <summary>A kilometre of line, road or track (shown per mile in imperial units).</summary>
        PerKm,
    }

    /// <summary>
    /// What a HUD entry costs to build, as data (issue #600): an amount in
    /// cents and what it is for. <see cref="None"/> (the default) means
    /// there is no price to show: it is free, or it depends on what is drawn.
    /// </summary>
    public readonly struct HudPrice : IEquatable<HudPrice>
    {
        const double KmPerMile = 1.609344;

        public readonly long Cents;
        public readonly HudPriceUnit Unit;

        public HudPrice(long cents, HudPriceUnit unit)
        {
            Cents = cents;
            Unit = unit;
        }

        public static HudPrice None => default;
        public static HudPrice Each(long cents) => new HudPrice(cents, HudPriceUnit.Each);
        public static HudPrice PerKm(long cents) => new HudPrice(cents, HudPriceUnit.PerKm);

        public bool IsNone => Cents <= 0;

        /// <summary>The price in the player's currency and units, translated, or null for <see cref="None"/>.</summary>
        public string Text()
        {
            if (IsNone) return null;
            if (Unit == HudPriceUnit.Each) return DisplayUnits.Money(Cents / 100.0);
            // "€200,000 per 1.0 km", or per mile: the distance is written by DisplayUnits, so it follows the player's units.
            bool miles = DisplayUnits.System == UnitSystem.Imperial;
            // TRANSLATORS: A text in the hud price. {0} is an amount of money; {1} is a length
            return Translations.T("{0} per {1}", DisplayUnits.Money(Cents * (miles ? KmPerMile : 1.0) / 100.0),
                DisplayUnits.Length(miles ? KmPerMile * 1000.0 : 1000.0));
        }

        public bool Equals(HudPrice other) => Cents == other.Cents && Unit == other.Unit;
        public override bool Equals(object obj) => obj is HudPrice p && Equals(p);
        public override int GetHashCode() => Cents.GetHashCode() * 31 + (int)Unit;
        public override string ToString() => $"{Cents} {Unit}";
    }

    /// <summary>
    /// Where each toolbar group belongs in the build dock's seven categories
    /// (issues #600, #461): a thin face on <see cref="DockCatalog"/>, the dock
    /// as data (#459), which <see cref="HudRegistry"/> fills an entry's
    /// category, tab and section from, unless the entry names its own.
    /// Today's toolbar still shows the groups; the ids are for the dock.
    /// </summary>
    public static class HudTaxonomy
    {
        public const string Roads = DockDefaults.Roads;
        public const string Transport = DockDefaults.Transport;
        public const string Zones = DockDefaults.Zones;
        public const string Utilities = DockDefaults.Utilities;
        public const string Services = DockDefaults.Services;
        public const string Landscape = DockDefaults.Landscape;
        public const string More = DockDefaults.More;

        /// <summary>The categories, in the dock's order: the seven, and any a package adds.</summary>
        public static IReadOnlyList<string> Categories => DockCatalog.Current.Categories.Select(c => c.Id).ToList();

        /// <summary>The groups some tab takes.</summary>
        public static IEnumerable<string> Groups => DockCatalog.Current.Groups;

        /// <summary>The category and tab of a toolbar group; a group no tab takes (a plugin's own) goes under More, plugins.</summary>
        public static (string category, string tab) Of(string group) => DockCatalog.Current.OfGroup(group);

        /// <summary>The family of a submenu row of choices that names none of its own: "roads.presets" for the Roads group's presets row.</summary>
        public static string RowFamily(string group, string row) =>
            string.IsNullOrEmpty(row) ? null : ((group ?? string.Empty) + "." + row).ToLowerInvariant().Replace(' ', '-');
    }
}
