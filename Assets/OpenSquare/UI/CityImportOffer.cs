using OpenSquare.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The offer to finish an interrupted city import (issue #1089): when a
    /// save made during the import is loaded, a small panel at the top of the
    /// city asks, with two pictures, to carry on from the recorded stage or to
    /// leave the city as it is (what is missing is told by the notice the load
    /// posts, <see cref="CityImport.MissingText"/>). What each button does is
    /// its tooltip. It waits for the city to be there, goes when the player
    /// answers or leaves for the menu, and is not made for a save whose import
    /// cannot be finished (<see cref="CityImport.CanFinish"/>).
    /// </summary>
    public sealed class CityImportOffer : MonoBehaviour
    {
        static CityImportOffer s_Open;

        byte m_Stage;
        bool m_SawCity;
        VisualElement m_Root;

        /// <summary>Offers to finish an import interrupted at <paramref name="stage"/>; nothing for a stage that cannot be finished or when an import is already going.</summary>
        public static void Offer(byte stage)
        {
            Close();
            if (!CityImport.CanFinish(stage)) return;
            var host = new GameObject("City import offer");
            DontDestroyOnLoad(host);
            s_Open = host.AddComponent<CityImportOffer>();
            s_Open.m_Stage = stage;
        }

        /// <summary>Takes the offer back (leaving the city, starting another game).</summary>
        public static void Close()
        {
            if (s_Open != null) Destroy(s_Open.gameObject);
            s_Open = null;
        }

        void OnDestroy()
        {
            if (s_Open == this) s_Open = null;
        }

        void Update()
        {
            // The city scene loads the frame after the save is read; leaving it for the menu withdraws the offer.
            if (!GameFlow.InMenu) m_SawCity = true;
            else if (m_SawCity || !Core.Terrain.MapSession.HasMap)
            {
                Destroy(gameObject);
                return;
            }

            if (!m_SawCity || m_Root != null) return;
            if (CityImport.Active)
            {
                Destroy(gameObject);
                return;
            }

            Build();
        }

        void Build()
        {
            m_Root = Ui.CreateDocument(gameObject, sortingOrder: 5);
            Tooltips.Enable(m_Root);
            var panel = Ui.Box("os-import-bar", "os-panel", "os-row");
            panel.Add(new Icon(IconKind.Warning));
            panel.tooltip = CityImport.MissingText(m_Stage);
            Button finish = Choice(IconKind.Play, Translations.T("Finish importing the existing city from where it stopped. Streets and buildings already there are kept."), Finish, "os-primary");
            finish.name = "import.resume";
            panel.Add(finish);
            Button leave = Choice(IconKind.Ban, Translations.T("Leave the city as it is."), Leave, "os-quiet");
            leave.name = "import.resume-leave";
            panel.Add(leave);
            m_Root.Add(panel);
        }

        void Finish()
        {
            Destroy(gameObject);
            if (!CityImport.BeginResume(m_Stage))
            {
                Toasts.Show(Translations.T("The existing city's import could not be finished: the map's files are not there."));
            }
        }

        void Leave() => Destroy(gameObject);

        static Button Choice(IconKind icon, string tooltip, System.Action clicked, string extraClass)
        {
            var button = new Button(clicked);
            button.AddToClassList("os-menu-item");
            button.AddToClassList("os-choice");
            button.AddToClassList(extraClass);
            button.Add(new Icon(icon));
            button.tooltip = tooltip;
            return button;
        }
    }
}
