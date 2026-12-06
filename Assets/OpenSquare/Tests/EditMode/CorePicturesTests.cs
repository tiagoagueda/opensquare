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
    /// every file keeps the picture rules, and the dock, the managers, the advisors and the first glyphs all have one.
    /// </summary>
    public class CorePicturesTests
    {
        /// <summary>The glyphs of verbs and status that show on every screen (docs/ASSETS.md, "Pictures to make").</summary>
        static readonly string[] s_Glyphs =
        {
            "close", "plus", "minus", "check", "check-circle", "menu", "search", "settings", "info", "play", "pause",
            "previous", "next", "restore", "undo-2", "remove", "save", "eye", "eye-off", "bell", "notable", "warning",
            "critical", "ban", "link", "clock", "wait", "move-up", "move-down", "earlier", "later", "copy-day", "split",
            "join", "reset-view", "follow", "speed1", "speed2", "speed3",
        };

        ModPackage m_Package;

        [OneTimeSetUp]
        public void Open()
        {
            m_Package = ModPackage.Open(Path.Combine(BasePackDatesTests.PackagesFolder(), "core.pictures"));
        }

        [OneTimeTearDown]
        public void Close() => m_Package?.Dispose();

        [Test]
        public void EveryFileKeepsThePictureRules()
        {
            Assert.That(ShippedPictures.Problems(new[] { m_Package }), Is.Empty);
        }

        [Test]
        public void TheDockManagersAdvisorsAndFirstGlyphsAllHaveOne()
        {
            var ids = new List<string>();
            DockCatalog dock = DockDefaults.Build();
            foreach (DockCategory category in dock.Categories) ids.Add(PictureIds.Normalise(category.PictureKey));
            foreach (string category in new[] { DockDefaults.Transport, DockDefaults.Utilities })
            {
                foreach (DockTab tab in dock.TabsOf(category)) ids.Add(PictureIds.Normalise(tab.PictureKey));
            }

            foreach (string manager in DockDefaults.Managers) ids.Add(PictureIds.Manager(manager));
            foreach (NotificationArea area in Enum.GetValues(typeof(NotificationArea))) ids.Add(PictureIds.Advisor(area.ToString().ToLowerInvariant()));
            foreach (string glyph in s_Glyphs) ids.Add(PictureIds.Glyph(glyph));
            foreach (string lens in new[] { "traffic", "zoning", "landvalue" }) ids.Add(PictureIds.Lens(lens));

            var missing = new List<string>();
            foreach (string id in ids)
            {
                if (ShippedPictures.Find(new[] { m_Package }, PictureIds.ShippedPath(id)) == null) missing.Add(id);
            }

            Assert.That(missing, Is.Empty);
        }
    }
}
