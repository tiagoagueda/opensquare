using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Pictures;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The pictures the game ships in core.pictures (issues #468, #469; rendered by Tools/assets/render_pictures.py):
    /// every file keeps the picture rules; the dock (every category, tab and section), the managers and the advisors
    /// all have one; every glyph ships at 16, 24 and 32 pixels.
    /// </summary>
    public class CorePicturesTests
    {
        /// <summary>A few glyphs of verbs and status that show on every screen, by the names code uses.</summary>
        static readonly string[] s_Glyphs =
        {
            "close", "x", "plus", "minus", "check", "check-circle", "menu", "search", "settings", "info", "play", "pause",
            "previous", "next", "restore", "undo-2", "remove", "trash-2", "save", "eye", "eye-off", "bell", "warning",
            "critical", "ban", "chevron-down", "chevron-up", "speed1", "speed2", "speed3", GlyphNames.Fallback,
        };

        static ModPackage s_Shared;

        /// <summary>Whether core.pictures ships the glyph of a name (or of the glyph it is another name of) at the size: for the content tests.</summary>
        internal static bool HasGlyph(string name, int size = 32)
        {
            s_Shared ??= ModPackage.Open(Path.Combine(BasePackDatesTests.PackagesFolder(), "core.pictures"));
            return GlyphNames.Ships(new[] { s_Shared }, name, size);
        }

        ModPackage m_Package;

        [OneTimeSetUp]
        public void Open()
        {
            m_Package = ModPackage.Open(Path.Combine(BasePackDatesTests.PackagesFolder(), "core.pictures"));
        }

        [OneTimeTearDown]
        public void Close() => m_Package?.Dispose();

        [Test]
        public void AGaugeIsDrawnAsTrackOfTheNearestShippedWidth()
        {
            // #919: a freight yard's gauge tiles show track whose rails are as far apart as the gauge.
            Assert.That(GlyphNames.Gauge(1435), Is.EqualTo("os-gauge-1435"));
            Assert.That(GlyphNames.Gauge(1450), Is.EqualTo("os-gauge-1435"));
            Assert.That(GlyphNames.Gauge(900), Is.EqualTo("os-gauge-1000"));
            Assert.That(GlyphNames.Gauge(1600), Is.EqualTo("os-gauge-1600"));
            Assert.That(GlyphNames.Gauge(1676), Is.EqualTo("os-gauge-1676"));
            Assert.That(GlyphNames.Gauge(1668), Is.EqualTo("os-gauge-1668"));
            Assert.That(GlyphNames.Gauge(300), Is.EqualTo("os-gauge-600"));
            Assert.That(GlyphNames.Gauge(2000), Is.EqualTo("os-gauge-1676"));
            foreach (int mm in GlyphNames.GaugeGlyphsMm)
            {
                foreach (int size in GlyphNames.Sizes) Assert.That(HasGlyph(GlyphNames.Gauge(mm), size), Is.True, $"{mm} mm at {size}");
            }

            // And its handling positions (FreightYardInspector).
            foreach (string glyph in new[] { "os-yard-crane", "os-yard-hopper", "os-yard-pump", "os-yard-forklift", "os-yard-ramp" })
            {
                foreach (int size in GlyphNames.Sizes) Assert.That(HasGlyph(glyph, size), Is.True, $"{glyph} at {size}");
            }
        }

        [Test]
        public void EveryBridgeDesignAndPierHasAGlyph()
        {
            // The bridge menu (#1765): a design's glyph is named after its key, a pier's after its word.
            var names = new List<string>();
            foreach (OpenSquare.Core.Roads.Bridges.BridgeFormSpec form in OpenSquare.Core.Roads.Bridges.BridgeFormSpec.Defaults())
            {
                if (form.Drawn) names.Add(form.Glyph); // the menu shows no other
            }

            foreach (OpenSquare.Core.Roads.Bridges.BridgePierForm pier in Enum.GetValues(typeof(OpenSquare.Core.Roads.Bridges.BridgePierForm)))
            {
                if (pier != OpenSquare.Core.Roads.Bridges.BridgePierForm.Auto) names.Add("os-pier-" + OpenSquare.Core.Roads.Bridges.BridgePiers.Word(pier));
            }

            foreach (string name in names)
            {
                foreach (int size in GlyphNames.Sizes) Assert.That(HasGlyph(name, size), Is.True, $"{name} at {size}");
            }
        }

        [Test]
        public void EveryFileKeepsThePictureRules()
        {
            Assert.That(ShippedPictures.Problems(new[] { m_Package }), Is.Empty);
        }

        [Test]
        public void TheDockManagersAdvisorsAndGlyphsAllHaveOne()
        {
            var ids = new List<string>();
            DockCatalog dock = DockDefaults.Build();
            foreach (DockCategory category in dock.Categories)
            {
                ids.Add(PictureIds.Normalise(category.PictureKey));
                foreach (DockTab tab in dock.TabsOf(category.Id))
                {
                    ids.Add(PictureIds.Normalise(tab.PictureKey));
                    foreach (DockSection section in dock.SectionsOf(category.Id, tab.Id)) ids.Add(PictureIds.Normalise(section.PictureKey));
                }
            }

            foreach (string manager in DockDefaults.Managers) ids.Add(PictureIds.Manager(manager));
            foreach (NotificationArea area in Enum.GetValues(typeof(NotificationArea))) ids.Add(PictureIds.Advisor(area.ToString().ToLowerInvariant()));
            foreach (string glyph in s_Glyphs)
            {
                foreach (int size in GlyphNames.Sizes) ids.Add(GlyphNames.Id(GlyphNames.Canonical(glyph), size));
            }
            foreach (string lens in new[] { "traffic", "zoning", "landvalue" }) ids.Add(PictureIds.Lens(lens));

            var missing = new List<string>();
            foreach (string id in ids)
            {
                if (ShippedPictures.Find(new[] { m_Package }, PictureIds.ShippedPath(id)) == null) missing.Add(id);
            }

            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void EveryGlyphShipsAtEverySize()
        {
            var missing = new List<string>();
            foreach (string path in m_Package.ListFiles())
            {
                const string folder = "pictures/glyph/";
                if (!path.StartsWith(folder, StringComparison.Ordinal) || !path.EndsWith(".png", StringComparison.Ordinal)) continue;
                string key = path.Substring(folder.Length, path.Length - folder.Length - ".png".Length);
                if (key.Contains("/")) continue;
                foreach (int size in GlyphNames.Sizes)
                {
                    if (!GlyphNames.Ships(new[] { m_Package }, key, size)) missing.Add(size + "/" + key);
                }
            }

            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void EveryAliasNamesAShippedGlyph()
        {
            foreach (KeyValuePair<string, string> alias in GlyphNames.Aliases)
            {
                Assert.That(GlyphNames.Ships(new[] { m_Package }, alias.Value), Is.True, alias.Key + " -> " + alias.Value);
                Assert.That(GlyphNames.Ships(new[] { m_Package }, alias.Key), Is.True, alias.Key);
            }

            foreach (string coloured in GlyphNames.Coloured) Assert.That(GlyphNames.Ships(new[] { m_Package }, coloured), Is.True, coloured);
        }

        [Test]
        public void SmallGlyphsAreDrawnPixelForPixel()
        {
            Assert.That(GlyphNames.SizeFor(12f), Is.EqualTo(16));
            Assert.That(GlyphNames.SizeFor(16f), Is.EqualTo(16));
            Assert.That(GlyphNames.SizeFor(20f), Is.EqualTo(24));
            Assert.That(GlyphNames.SizeFor(26f), Is.EqualTo(24));
            Assert.That(GlyphNames.SizeFor(28f), Is.EqualTo(32));
            Assert.That(GlyphNames.Id("close", 16), Is.EqualTo("glyph:16/close"));
            Assert.That(GlyphNames.Id("close", 32), Is.EqualTo("glyph:close"));
            Assert.That(GlyphNames.Canonical("trash-2"), Is.EqualTo("remove"));
            Assert.That(GlyphNames.IsColoured("triangle-alert"), Is.True);
            Assert.That(GlyphNames.IsColoured("trees"), Is.False);
        }
    }
}
