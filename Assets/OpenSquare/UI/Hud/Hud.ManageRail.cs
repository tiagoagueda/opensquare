using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Thumbnails;
using OpenSquare.Presentation.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Manage rail (issue #457; docs/UI.md, "The Manage rail"): a column of
    /// picture tiles on the right edge, one for each manager of
    /// <see cref="ManagerRail"/>. A tile opens its manager in the Manage slot
    /// and closes it again; opening another replaces it, unless the first is
    /// pinned. While a tool is in hand the rail folds into a thin strip of
    /// pictures, and an unpinned manager is put away; both come back when the
    /// tool is put down. Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        readonly List<(ManagerEntry entry, Button button)> m_RailTiles = new List<(ManagerEntry, Button)>();
        VisualElement m_ManageRail;
        bool m_RailFolded;
        string m_RailSignature;

        static IconKind ManagerIcon(string id) => id switch
        {
            ManagerRail.Finances => IconKind.Finance,
            ManagerRail.Economy => IconKind.Economy,
            ManagerRail.Politics => IconKind.Politics,
            ManagerRail.Team => IconKind.Team,
            ManagerRail.Lines => IconKind.BusLine,
            ManagerRail.Statistics => IconKind.Statistics,
            ManagerRail.Places => IconKind.District,
            ManagerRail.Emergency => IconKind.Warning,
            ManagerRail.News => IconKind.Bell,
            _ => IconKind.Info,
        };

        VisualElement BuildManageRail()
        {
            m_RailTiles.Clear();
            EmergencyPanel.Register(); // the Emergency manager's frame and tool, for this city (#489)
            m_RailSignature = null;
            m_ManageRail = Ui.Box("os-panel", "os-manage-rail", "os-col");
            foreach (ManagerEntry entry in ManagerRail.All)
            {
                ManagerEntry e = entry;
                var button = new Button(() => ToggleManager(e.Id));
                button.AddToClassList("os-icon-button");
                button.AddToClassList("os-rail-tile");
                button.name = "rail." + e.Id; // for scripted runs (-osuiscript)
                var icon = new Icon(ManagerIcon(e.Id));
                button.Add(icon);

                // Its rendered picture (issue #466), once the thumbnail service has one for "manager:<id>"; the pictogram until then.
                var image = new Image { scaleMode = ScaleMode.ScaleAndCrop };
                image.AddToClassList("os-rail-image");
                image.pickingMode = PickingMode.Ignore;
                image.SetShown(false);
                button.Add(image);
                void Apply(Texture2D picture)
                {
                    if (picture == null) return;
                    image.image = picture;
                    image.SetShown(true);
                    icon.SetShown(false);
                }

                AskManagerPicture(e.PictureId, Apply);

                button.tooltip = Ui.WithKey(Translations.T(e.Name), e.Key);
                m_RailTiles.Add((e, button));
                m_ManageRail.Add(button);
            }

            m_ManageRail.schedule.Execute(RefreshManageRail).Every(200);
            return m_ManageRail;
        }

        /// <summary>
        /// Asks for a manager's picture, calling <paramref name="apply"/> when there is one (now or later);
        /// never when there is none, so the tile keeps its pictogram. The one place the rail asks, so lane C2's
        /// <c>PictureSources.Ask(id, ready, out tex)</c> (Ready, Pending, UseIcon) replaces it at the merge.
        /// </summary>
        static void AskManagerPicture(string pictureId, System.Action<Texture2D> apply)
        {
            if (ThumbnailService.TryGet(pictureId, out Texture2D made)) apply(made);
            else ThumbnailService.Request(pictureId, apply);
        }

        /// <summary>A tile's click: open that manager, or close it when it is the one open.</summary>
        void ToggleManager(string id)
        {
            if (id == ManagerRail.News)
            {
                m_Timeline?.SetOpen(!m_Timeline.IsOpen);
                return;
            }

            HudTool tool = HudRegistry.Tools.FirstOrDefault(t => t.Id == id);
            tool?.Toggle();
        }

        /// <summary>Whether a tool that works on the map is in hand, not counting the managers' own (districts draw on the map).</summary>
        bool MapToolInHand()
        {
            IReadOnlyList<HudTool> tools = HudRegistry.Tools;
            for (int i = 0; i < tools.Count; i++)
            {
                if (WorksOnTheMap(tools[i]) && !ManagerRail.IsManager(tools[i].Id) && tools[i].IsActive()) return true;
            }

            return false;
        }

        void RefreshManageRail()
        {
            if (m_ManageRail == null) return;
            bool folded = ManagerRail.Folded(MapToolInHand());
            if (folded && !m_RailFolded)
            {
                // A tool taken up puts the open manager away, unless it is pinned (#457).
                string open = HudLayout.Occupant(HudSlot.Manage);
                if (ManagerRail.ClosesWhenToolTaken(open, HudLayout.IsPinned(open))) HudLayout.CloseUnpinned(HudSlot.Manage);
            }

            m_RailFolded = folded;
            m_ManageRail.EnableInClassList("os-rail-folded", folded);

            string openNow = HudLayout.Occupant(HudSlot.Manage);
            foreach ((ManagerEntry entry, Button button) in m_RailTiles)
            {
                button.EnableInClassList("os-on", entry.Id == openNow);
                button.EnableInClassList("os-pinned", HudLayout.IsPinned(entry.Id));
                // A lesson's step lights the tile until its manager is open (#1998); the folded rail shows it too.
                bool open = entry.Id == ManagerRail.News ? m_Timeline != null && m_Timeline.IsOpen : entry.Id == openNow;
                button.EnableInClassList("os-highlight", !open && HudRegistry.IsHighlighted(entry.Id));
                HudTool tool = entry.Id == ManagerRail.News ? null : HudRegistry.Tools.FirstOrDefault(t => t.Id == entry.Id);
                bool exists = entry.Id == ManagerRail.News || tool != null;
                button.SetEnabled(exists);

                // Co-op: another role's panel still opens, to look, but is marked as theirs (#375).
                bool others = Core.Politics.CoopRoles.StandingOfTool(Core.Politics.GovernanceSession.Local, Core.Politics.GovernanceSession.LocalPlayer, entry.Id, Core.Politics.ToolPermissions.For(entry.Id))
                    == Core.Politics.RoleStanding.Others;
                button.EnableInClassList("os-other-role", others);
                string signature = entry.Id + others;
                if (signature != (button.userData as string))
                {
                    button.userData = signature;
                    string name = Translations.T(entry.Name);
                    button.tooltip = Ui.WithKey(others ? NotYours(name, new[] { entry.Id }) : name, entry.Key);
                }
            }
        }
    }
}
