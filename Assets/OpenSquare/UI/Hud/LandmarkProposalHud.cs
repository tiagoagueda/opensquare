using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Thumbnails;
using OpenSquare.Presentation.Tools;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The card of a real landmark about to be built (#1665, decided 25 Dec 2026), by the tool's hint: its picture
    /// (its name on mouse-over), its build price and a build button. A click on the map with a landmark picked only
    /// opens this card (<see cref="PropTool.LandmarkCard"/>); the button is what proposes the landmark and spends the
    /// money, so a stray click never does. For a landmark of the state's that the player may only lobby for, there
    /// is no build button: the price is the state's to pay, and "Ask the state to build this" beside the card
    /// (<see cref="StateAskHud"/>) asks for it. When something below ground is in the landmark's way (#1688) an eye
    /// beside the price goes to the place, in the underground view. The funding options of #1666 belong on this card.
    /// </summary>
    public static class LandmarkProposalHud
    {
        public static VisualElement Build()
        {
            var row = Ui.Box("os-row", "os-panel", "os-hidden");
            row.name = "landmark.card"; // for scripted runs (-osuiscript)
            row.style.justifyContent = Justify.Center;
            row.style.alignItems = Align.Center;
            row.style.alignSelf = Align.Center;

            var pictureSlot = new VisualElement();
            row.Add(pictureSlot);
            var money = new Icon(IconKind.Money).Classes("os-lead-sm");
            row.Add(money);
            Label price = Ui.Raw(string.Empty);
            price.name = "landmark.card.price";
            row.Add(price);
            // TRANSLATORS: Mouse-over of an eye button on a real landmark's card (#1688): it moves the camera to what is below ground where the landmark would stand
            Button where = Ui.IconButton(IconKind.Eye, "Show what is in the way", () => PropTool.LandmarkCard?.ShowWhatIsInTheWay());
            where.name = "landmark.where";
            row.Add(where);
            // TRANSLATORS: The button of a real landmark's card that builds it at its real place for the price shown (#1665). Short text: keep the translation short too
            Button build = Ui.Button("Build it", () => PropTool.LandmarkCard?.BuildLandmark(), "os-panel");
            build.name = "landmark.build";
            row.Add(build);
            row.Add(Ui.IconButton(IconKind.Close, "Close", PropTool.CloseLandmarkCard));

            string shown = null;

            void Refresh()
            {
                PropTool tool = PropTool.LandmarkCard;
                row.SetShown(tool != null);
                if (tool == null)
                {
                    shown = null;
                    return;
                }

                string key = tool.Landmark.Key;
                if (shown != key)
                {
                    // Its own picture, or its lead unit's, as its tile in the dock.
                    shown = key;
                    pictureSlot.Clear();
                    var picture = new VisualElement();
                    picture.AddToClassList("os-dock-tile");
                    DockPictures.OfTool(picture, BlueprintThumbnails.LandmarkIdOf(tool.Landmark), tool.Landmark.Picture == null ? tool.LandmarkLeadAsset : null);
                    pictureSlot.Add(picture);
                }

                pictureSlot.tooltip = NameUnits.Shown(tool.Landmark.Blueprint.Name);
                price.text = MunicipalBudget.Money(tool.LandmarkCents);
                bool asks = tool.LandmarkAsksTheState;
                string who = tool.LandmarkIsAnUpgrade
                    ? tool.LandmarkIsTheStates
                        // TRANSLATORS: Mouse-over of the price on a real landmark's card when it is built over the one that stands and the state builds it (#1677)
                        ? Translations.T("The price of turning the one that stands into it. The state pays it, less the share the city offers.")
                        // TRANSLATORS: Mouse-over of the price on a real landmark's card when it is built over the one that stands and the city builds it (#1677)
                        : Translations.T("The price of turning the one that stands into it. The city pays it when it is built.")
                    : tool.LandmarkIsTheStates
                        // TRANSLATORS: Mouse-over of the price on a real landmark's card when the state builds it (#1665)
                        ? Translations.T("Its build price. The state pays it, less the share the city offers.")
                        // TRANSLATORS: Mouse-over of the price on a real landmark's card when the city builds it (#1665)
                        : Translations.T("Its build price. The city pays it when it is built.");
                if (PropTool.LineNote(tool.LandmarkLineCents) is string lines) who += "\n" + lines;
                price.tooltip = who;
                where.SetShown(tool.LandmarkIsBlockedBelow);
                money.tooltip = who;
                build.SetShown(!asks);
                build.SetEnabled(tool.LandmarkRefusal == null);
                build.tooltip = tool.LandmarkRefusal;
            }

            row.schedule.Execute(Refresh).Every(200);
            return row;
        }
    }
}
