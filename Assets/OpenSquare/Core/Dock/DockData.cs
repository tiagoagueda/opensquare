using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Dock
{
    /// <summary>
    /// One of the build dock's categories (issue #459): Roads, Transport,
    /// Zones and plan, Utilities, Services, Landscape, More. The game's own
    /// are in <see cref="DockDefaults"/>; a package may add one
    /// (<see cref="DockContent"/>), rarely.
    /// </summary>
    public sealed class DockCategory
    {
        public string Id;

        /// <summary>Its name, in English; shown translated, on mouse-over.</summary>
        [Localised] public string Name;

        /// <summary>A Lucide icon's name: its picture until a rendered one exists (#466, #468).</summary>
        public string Icon;

        /// <summary>The key of its rendered picture, or null for the usual one (<see cref="DockCatalog.PictureKey"/>).</summary>
        public string Picture;

        /// <summary>Its place in the dock, lower first.</summary>
        public int Order;

        /// <summary>Its keyboard shortcut, or null for none.</summary>
        public string Key;

        /// <summary>The package that added it or changed it last; null for the game's own.</summary>
        public string Package;

        public string PictureKey => Picture ?? DockCatalog.PictureKey(Id, null, null);

        public override string ToString() => Id;
    }

    /// <summary>
    /// A tab of a category: "electricity" in Utilities, one of the nine
    /// transport groups of issue #419 in Transport. It says which tools it
    /// holds: the toolbar groups it takes whole (<see cref="Groups"/>), and
    /// tool ids (<see cref="Tools"/>, a trailing <c>*</c> for every id that
    /// starts so), and which it shows as well as their own tab (<see cref="Also"/>).
    /// </summary>
    public sealed class DockTab
    {
        /// <summary>The <see cref="DockCategory.Id"/> it is a tab of.</summary>
        public string Category;

        /// <summary>Its id, unique in its category ("rail", "water").</summary>
        public string Id;

        [Localised] public string Name;

        public string Icon;

        public string Picture;

        public int Order;

        public string Key;

        public string Package;

        /// <summary>Today's toolbar groups whose tools come here unless placed otherwise ("Electricity").</summary>
        public readonly List<string> Groups = new List<string>();

        /// <summary>Tool ids placed here: an exact id, or a prefix ending in <c>*</c>.</summary>
        public readonly List<string> Tools = new List<string>();

        /// <summary>Tool ids also shown here, though their own tab is another (a shared station, the line tool).</summary>
        public readonly List<string> Also = new List<string>();

        /// <summary>The transit modes it is for, kebab case ("light-rail"), besides its sections'.</summary>
        public readonly List<string> Modes = new List<string>();

        public string PictureKey => Picture ?? DockCatalog.PictureKey(Category, Id, null);

        public override string ToString() => Category + "/" + Id;
    }

    /// <summary>
    /// A sub-group of a tab (issue #419): high-speed rail in Rail, coaches in
    /// Buses. A section with nothing in it yet is not shown.
    /// </summary>
    public sealed class DockSection
    {
        public string Category;

        /// <summary>The <see cref="DockTab.Id"/> it is a section of.</summary>
        public string Tab;

        public string Id;

        [Localised] public string Name;

        public string Icon;

        public string Picture;

        public int Order;

        public string Package;

        /// <summary>Tool ids placed here, as <see cref="DockTab.Tools"/>.</summary>
        public readonly List<string> Tools = new List<string>();

        /// <summary>Tool ids also shown here, as <see cref="DockTab.Also"/>.</summary>
        public readonly List<string> Also = new List<string>();

        /// <summary>The transit modes it is for, kebab case ("high-speed-rail").</summary>
        public readonly List<string> Modes = new List<string>();

        public string PictureKey => Picture ?? DockCatalog.PictureKey(Category, Tab, Id);

        public override string ToString() => Category + "/" + Tab + "/" + Id;
    }

    /// <summary>Where a tile goes: a category, a tab in it and, when it has one, a section of the tab.</summary>
    public readonly struct DockPlace : System.IEquatable<DockPlace>
    {
        public readonly string Category;
        public readonly string Tab;

        /// <summary>The section, or null for none.</summary>
        public readonly string Section;

        public DockPlace(string category, string tab, string section = null)
        {
            Category = category;
            Tab = tab;
            Section = section;
        }

        public bool Equals(DockPlace other) => Category == other.Category && Tab == other.Tab && Section == other.Section;
        public override bool Equals(object obj) => obj is DockPlace p && Equals(p);
        public override int GetHashCode() => ((Category?.GetHashCode() ?? 0) * 31 + (Tab?.GetHashCode() ?? 0)) * 31 + (Section?.GetHashCode() ?? 0);
        public override string ToString() => Section == null ? Category + "/" + Tab : Category + "/" + Tab + "/" + Section;
    }
}
