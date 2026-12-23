using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands.Multiplayer;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Net;
using OpenSquare.Core.Politics;
using OpenSquare.Presentation.Cameras;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The players panel in the city (issue #451): who plays, what each one
    /// holds, who the game covers while they are away and who it waits for.
    /// A toolbar button and a frame in the manage slot, there only while this
    /// machine is in a multiplayer game. The rows are <see cref="PlayersRoster"/>'s.
    /// </summary>
    public sealed class MultiplayerPlayersHud : MonoBehaviour
    {
        const string ToolId = "multiplayer.players";
        const string FrameId = "multiplayer.players";

        PanelFrame m_Frame;
        string m_Shown;
        float m_NextUpdate;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<MultiplayerPlayersHud>() != null)
            {
                return;
            }

            new GameObject("Players").AddComponent<MultiplayerPlayersHud>();
        }

        void Update()
        {
            bool inGame = MultiplayerRuntime.InSession;
            if (inGame != (m_Frame != null))
            {
                if (inGame) Build();
                else Remove();
            }

            if (m_Frame == null) return;

            // The HUD clears its registry when a city ends or is rebuilt: put the button back.
            if (HudRegistry.Tools.All(t => t.Id != ToolId)) Register();

            if (m_Frame.IsOpen && Time.unscaledTime >= m_NextUpdate)
            {
                m_NextUpdate = Time.unscaledTime + 0.5f;
                Refresh();
            }
        }

        void OnDestroy() => m_Frame?.Dispose();

        void Build()
        {
            // TRANSLATORS: A text in the multiplayer players hud, beside the person icon. Short text: keep the translation short too
            m_Frame = new PanelFrame(FrameId, HudSlot.Manage, IconKind.Person, "Players");
            m_Frame.Root.AddToClassList("os-players-frame");
            m_Shown = null;
        }

        void Register()
        {
            PanelFrame frame = m_Frame;
            HudRegistry.Register(new HudPanel { Id = FrameId, Root = frame.Root });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the multiplayer players hud, beside the person icon. Short text: keep the translation short too
                Id = ToolId, Group = "City", Order = 89, Name = "Players", Icon = IconKind.Person,
                IsActive = () => frame.IsOpen,
                Toggle = () =>
                {
                    if (frame.IsOpen)
                    {
                        frame.Close();
                    }
                    else
                    {
                        frame.Open();
                        m_Shown = null;
                        m_NextUpdate = 0f;
                    }
                },
            });
        }

        void Remove()
        {
            if (m_Frame == null) return;
            m_Frame.Close();
            m_Frame.Root.RemoveFromHierarchy();
            m_Frame.Dispose();
            m_Frame = null;
            HudRegistry.Unregister(ToolId);
        }

        // ---- the rows ------------------------------------------------------------------

        static List<RosterRow> Rows()
        {
            LockstepSession s = MultiplayerRuntime.Session;
            if (s == null) return new List<RosterRow>();
            var governments = new List<(byte, GovernanceState)> { (LobbyState.GovernedMunicipality, GovernanceSession.Current) };
            foreach (KeyValuePair<byte, GovernanceState> n in GovernanceSession.NeighbourGovernments)
            {
                governments.Add((n.Key, n.Value));
            }

            // The region's own government (issue #1409): its president's row says so.
            if (GovernanceSession.Region != null)
            {
                governments.Add((GovernanceSession.AboveTown, GovernanceSession.Region.State));
            }

            return PlayersRoster.Build(s.Players, s.WaitingFor, s.LocalPlayer, s.Coordinator, governments, MultiplayerRuntime.Lobby);
        }

        void Refresh()
        {
            List<RosterRow> rows = Rows();
            string signature = PlayersRoster.Signature(rows);
            if (signature == m_Shown) return;
            m_Shown = signature;

            VisualElement body = m_Frame.Body;
            body.Clear();
            foreach (RosterRow r in rows)
            {
                body.Add(Row(r));
            }

            if (rows.Count == 0)
            {
                body.Add(Ui.Text("Nobody else is here yet.", "os-note"));
            }
        }

        static VisualElement Row(RosterRow r)
        {
            var row = Ui.Box("os-row", "os-list-item", "os-player-row");
            row.Add(new Icon(r.CoveredByAi ? IconKind.RunByGame : IconKind.Person).Classes("os-lead-sm"));

            var col = Ui.Box("os-col", "os-grow");
            string name = r.Name ?? PlayerNames.Of(r.Number);
            // TRANSLATORS: A text in the multiplayer players hud (element os-team-who). {0} is a name
            Label who = Ui.Raw(r.You ? Translations.T("{0} (you)", name) : name, "os-team-who");
            who.enableRichText = false;   // names are what players typed
            col.Add(who);
            Label role = Ui.Raw(Roles(r), "os-tiny", "os-dim");
            role.enableRichText = false;
            col.Add(role);
            row.Add(col);

            // TRANSLATORS: A text in the multiplayer players hud (element os-badge--core). Short text: keep the translation short too
            if (r.Coordinator) row.Add(Badge("coordinator", "os-badge--core", "Orders the turns and lets new players in."));
            switch (r.Presence)
            {
                case PlayerPresence.WaitedFor:
                    // TRANSLATORS: A text in the multiplayer players hud (element os-badge--untested). Short text: keep the translation short too
                    row.Add(Badge("waited for", "os-badge--untested", "The game waits for their turn to arrive."));
                    break;
                case PlayerPresence.Joining:
                    // TRANSLATORS: A text in the multiplayer players hud (element os-badge--untested). Short text: keep the translation short too
                    row.Add(Badge("joining", "os-badge--untested", "Receiving the city, or catching up with the others."));
                    break;
                case PlayerPresence.Away:
                    // TRANSLATORS: A text in the multiplayer players hud (element os-badge--missing). Short text: keep the translation short too
                    row.Add(Badge("away", "os-badge--missing", r.CoveredByAi
                        ? "Not connected. The game runs their offices until they come back."
                        // TRANSLATORS: A text in the multiplayer players hud (element os-badge--missing). Short text: keep the translation short too
                        : "Not connected."));
                    break;
            }

            if (r.CoveredByAi && r.Presence != PlayerPresence.Away)
            {
                // TRANSLATORS: A text in the multiplayer players hud (element os-badge--untested). Short text: keep the translation short too
                row.Add(Badge("covered", "os-badge--untested", "The game runs their offices until they come back."));
            }

            if (!r.You && r.RoundTripMs > 0)
            {
                // TRANSLATORS: A tooltip in the multiplayer players hud. {0} is the round trip ms
                row.tooltip = Translations.T("{0} ms there and back", r.RoundTripMs);
            }

            return row;
        }

        static Label Badge([Localised] string english, string kind, [Localised] string tip)
        {
            Label b = Ui.Text(english, "os-badge", kind);
            b.tooltip = Translations.T(tip);
            return b;
        }

        /// <summary>What a player holds, as one line: "Mayor", "District manager, Old Town", "Treasurer, Riverside"; "watching" with nothing.</summary>
        static string Roles(RosterRow r)
        {
            // TRANSLATORS: A text in the multiplayer players hud. Short text: keep the translation short too
            if (r.Watching) return Translations.T("watching");
            var parts = new List<string>();
            foreach (PlayerOffice o in r.Offices)
            {
                string text = o.Office.Name;
                // TRANSLATORS: A text in the multiplayer players hud. {0} is the text; {1} is the district name
                if (o.Territory != 0) text = Translations.T("{0}, {1}", text, DistrictName(o.Territory));
                // TRANSLATORS: A text in the multiplayer players hud. {0} is the text; {1} is the municipality name
                if (o.Municipality != LobbyState.GovernedMunicipality && o.Municipality != GovernanceSession.AboveTown) text = Translations.T("{0}, {1}", text, MunicipalityName(o.Municipality));
                // TRANSLATORS: A text in the multiplayer players hud. {0} is the text
                if (o.Acting) text = Translations.T("acting {0}", text);
                parts.Add(text);
            }

            return string.Join(" · ", parts);
        }

        static string DistrictName(byte id)
        {
            Core.Districts.District d = Core.Terrain.MapSession.HasMap ? Core.Terrain.MapSession.Current.Districts.Find(id) : null;
            // TRANSLATORS: A text in the multiplayer players hud. {0} is a value
            return d != null && !string.IsNullOrEmpty(d.Name) ? d.Name : Translations.T("district {0}", id);
        }

        static string MunicipalityName(byte number)
        {
            string name = MultiplayerRuntime.Lobby?.Municipality(number)?.Name;
            if (string.IsNullOrEmpty(name)) name = Core.Terrain.MapSession.Current?.Territory?.Find(number)?.Name;
            // TRANSLATORS: A text in the multiplayer players hud. {0} is the number
            return string.IsNullOrEmpty(name) ? Translations.T("Neighbour {0}", number - 1) : name;
        }
    }
}
