using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using OpenSquare.Commands.Multiplayer;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Net;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The start menu's Multiplayer page: host a game (serverless or with a
    /// server) or join one by address, under a name. Once connected the lobby
    /// opens (<see cref="MultiplayerRuntime.OpenLobby"/>); the host then starts
    /// a game from New game or Load, and every player who joined receives it.
    /// See docs/MULTIPLAYER.md.
    /// </summary>
    public static class MultiplayerPage
    {
        static string s_Name;
        static string s_Address = "127.0.0.1:" + NetAddress.DefaultPort.ToString(CultureInfo.InvariantCulture);
        static string s_Port = NetAddress.DefaultPort.ToString(CultureInfo.InvariantCulture);
        static SessionKind s_Kind = SessionKind.Mesh;
        static bool s_Announce = true;
        static string s_HostPassword = "";
        static string s_JoinPassword = "";

        /// <summary>How a hosted game keeps strangers out (#1058, #1165): a picture code by default.</summary>
        enum HostLock
        {
            Pictures,
            Password,
            Network,
        }

        static HostLock s_HostLock = HostLock.Pictures;

        /// <summary>The picture code a joiner clicked so far (#1165).</summary>
        static readonly List<int> s_JoinCode = new List<int>();

        public static VisualElement Build(Action refresh)
        {
            var root = Ui.Box("os-col", "os-grow");
            // TRANSLATORS: A label in the multiplayer page (element os-h2). Short text: keep the translation short too
            root.Add(Ui.Text("Multiplayer", "os-h2"));
            var page = new ScrollView(ScrollViewMode.Vertical);
            root.Add(page);
            page.Add(Ui.Text("Play one city together, live. Players connect to each other directly by address: on the same network, through a forwarded port, or over a VPN such as NetBird, Tailscale or ZeroTier.", "os-note"));

            var status = Ui.Raw(string.Empty, "os-note");
            if (MultiplayerRuntime.InSession)
            {
                LockstepSession s = MultiplayerRuntime.Session;
                bool hosting = s.IsServer || s.IsCoordinator;
                page.Add(Ui.Raw(hosting
                    // TRANSLATORS: A text in the multiplayer page (element os-mt-m). {0} is the listen port
                    ? Translations.T("Hosting on port {0}. Start a game from New game or Load: everyone who joined receives it.", MultiplayerRuntime.ListenPort)
                    // TRANSLATORS: A text in the multiplayer page (element os-mt-m). {0} is the local player
                    : Translations.T("In a game as player {0}.", s.LocalPlayer + 1), "os-mt-m"));
                if (hosting)
                {
                    page.Add(Ui.Raw(MultiplayerFlow.Announcing
                        // TRANSLATORS: A text in the multiplayer page. {0} is the listen port
                        ? Translations.T("Players on this network see the game in their list. From other networks they need this machine's port {0} (TCP) forwarded on its router, or a VPN.", MultiplayerRuntime.ListenPort)
                        // TRANSLATORS: A text in the multiplayer page. {0} is the listen port
                        : Translations.T("Players join at this machine's address and port {0} (TCP); from other networks the port must be forwarded on its router, or use a VPN.", MultiplayerRuntime.ListenPort), "os-note"));
                }

                // The password to pass on to friends (#1058): a picture code as its pictures (#1165).
                if (SessionCode.TryFromPassword(s.Password, out int[] code))
                {
                    page.Add(Ui.Text("Picture code: pass it on to the players who join.", "os-note"));
                    page.Add(SessionCodeView.Row(code));
                }
                else
                {
                    page.Add(Ui.Raw(s.HasPassword
                        // TRANSLATORS: A text in the multiplayer page (element os-note). {0} is the password
                        ? Translations.T("Password: {0}", s.Password)
                        : Translations.T("No password: only players on this network can join."), "os-note"));
                }

                // The game key (#1069): the same on every machine when nobody is in between.
                if (s.GameKeyFingerprint.Length > 0)
                {
                    // TRANSLATORS: A text in the multiplayer page (element os-note). {0} is the game key fingerprint
                    var key = Ui.Raw(Translations.T("Game key: {0}", s.GameKeyFingerprint), "os-note");
                    Ui.LocaliseTooltip(key, "Every player sees the same game key here. If yours differs from the host's, someone is between you: leave the game.");
                    page.Add(key);
                }

                page.Add(Ui.Button("Leave the game", () =>
                {
                    MultiplayerRuntime.Leave();
                    refresh();
                }, "os-mt-m"));
                return root;
            }

            s_Name ??= string.Empty;   // never the computer's account name (#1069 F92): empty, the others see "Player N"
            s_Installed = null; // what is installed may have changed since the page was last shown
            var name = new TextField { value = s_Name, maxLength = 32 };
            name.RegisterValueChangedCallback(e => s_Name = e.newValue);
            // TRANSLATORS: A text in the multiplayer page (element os-mt-m). Short text: keep the translation short too
            page.Add(Ui.Field("Your name", name).Classes("os-mt-m"));
            var joinPassword = new TextField { value = s_JoinPassword, maxLength = LockstepSession.MaxPasswordChars, isPasswordField = true };
            joinPassword.RegisterValueChangedCallback(e => s_JoinPassword = e.newValue);
            Ui.LocaliseTooltip(joinPassword, "A typed password, or a picture code pasted as words or emoji.");
            page.Add(Ui.Field("Game password, to join", joinPassword));

            // Or the game's picture code, clicked (#1165).
            var codeField = Ui.Box("os-col", "os-mt-s");
            codeField.Add(Ui.Text("Picture code, to join", "os-note"));
            codeField.Add(SessionCodeView.Picker(s_JoinCode, null));
            page.Add(codeField);

            // Hosting.
            var host = Ui.Box("os-card", "os-col", "os-mt-m");
            host.Add(Ui.Text("Host a game", "os-h2"));
            var kindNote = Ui.Raw(KindNote(s_Kind), "os-note");
            host.Add(Ui.Segmented(new List<(SessionKind, string)>
            {
                // TRANSLATORS: A label in the multiplayer page. Short text: keep the translation short too
                (SessionKind.Mesh, "Serverless"),
                (SessionKind.Star, "With a server"),
            }, () => s_Kind, v =>
            {
                s_Kind = v;
                kindNote.text = KindNote(v);
            }));
            host.Add(kindNote);
            var port = new TextField { value = s_Port, maxLength = 5 };
            port.RegisterValueChangedCallback(e => s_Port = e.newValue);
            // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
            host.Add(Ui.Field("Port", port));

            // A picture code the game draws, a typed password, or a game open to this network only (#1058, #1165).
            var hostPassword = new TextField { value = s_HostPassword, maxLength = LockstepSession.MaxPasswordChars };
            hostPassword.RegisterValueChangedCallback(e => s_HostPassword = e.newValue);
            // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
            VisualElement passwordField = Ui.Field("Password", hostPassword);
            var lockNote = Ui.Raw(LockNote(s_HostLock), "os-note");
            host.Add(Ui.Segmented(new List<(HostLock, string)>
            {
                // TRANSLATORS: a choice on the Host card: the game's password is a code of pictures the game draws.
                (HostLock.Pictures, "Picture code"),
                // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
                (HostLock.Password, "Password"),
                (HostLock.Network, "This network only"),
            }, () => s_HostLock, v =>
            {
                s_HostLock = v;
                lockNote.text = LockNote(v);
                passwordField.SetShown(v == HostLock.Password);
            }));
            passwordField.SetShown(s_HostLock == HostLock.Password);
            host.Add(passwordField);
            host.Add(lockNote);
            var announce = Ui.Checkbox("Show the game to players on this network", value: s_Announce);
            announce.RegisterValueChangedCallback(e => s_Announce = e.newValue);
            host.Add(announce);
            // TRANSLATORS: A button label in the multiplayer page. Short text: keep the translation short too
            host.Add(Ui.Button("Host", () =>
            {
                if (!int.TryParse(s_Port, NumberStyles.None, CultureInfo.InvariantCulture, out int p) || p < 1 || p > 65535)
                {
                    status.text = Translations.T("A port is a number from 1 to 65535.");
                    return;
                }

                string problem = MultiplayerFlow.Host(new MultiplayerHostOptions
                {
                    Kind = s_Kind, Port = p, PlayerName = s_Name,
                    PictureCode = s_HostLock == HostLock.Pictures,
                    Password = s_HostLock == HostLock.Password ? s_HostPassword : "",
                    OpenOnLocalNetwork = s_HostLock == HostLock.Network,
                }, s_Announce);
                if (problem != null)
                {
                    status.text = problem;
                    return;
                }

                refresh();
            }, "os-primary", "os-mt-m"));
            page.Add(host);

            // Games on this network (#449).
            var lan = Ui.Box("os-card", "os-col", "os-mt-m");
            lan.Add(Ui.Text("Games on this network", "os-h2"));
            var lanNote = Ui.Raw(Translations.T("Looking for games…"), "os-note");
            var lanList = Ui.Box("os-col");
            lan.Add(lanNote);
            lan.Add(lanList);
            page.Add(lan);
            Browse(page, lanList, lanNote, address =>
            {
                s_Address = address;
                string problem = JoinPassword(out string password) ?? MultiplayerFlow.Join(new MultiplayerJoinOptions { Address = address, PlayerName = s_Name, Password = password });
                if (problem != null)
                {
                    status.text = problem;
                    return;
                }

                refresh();
            });

            // Joining.
            var join = Ui.Box("os-card", "os-col", "os-mt-m");
            join.Add(Ui.Text("Join a game", "os-h2"));
            join.Add(Ui.Text("The address of any player of the game (or its server), as host:port.", "os-note"));
            var address = new TextField { value = s_Address, maxLength = 300 };
            address.RegisterValueChangedCallback(e => s_Address = e.newValue);
            // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
            join.Add(Ui.Field("Address", address));
            // TRANSLATORS: A button label in the multiplayer page. Short text: keep the translation short too
            join.Add(Ui.Button("Join", () =>
            {
                string problem = JoinPassword(out string password) ?? MultiplayerFlow.Join(new MultiplayerJoinOptions { Address = s_Address, PlayerName = s_Name, Password = password });
                if (problem != null)
                {
                    status.text = problem;
                    return;
                }

                refresh();
            }, "os-primary", "os-mt-m"));

            // What the game runs, before joining (#587).
            var content = Ui.Box("os-col");
            join.Add(Ui.Button("Check its content", () => Probe(content, s_Address), "os-mt-s"));
            join.Add(content);
            join.Add(Ui.Text("Cannot connect from another network? The game's machine must be reachable: forward its port (TCP) on its router, or put every player on one VPN (NetBird, Tailscale, ZeroTier). In a game with a server only the server must be reachable, so it can run on a rented server. See the multiplayer guide (docs/MULTIPLAYER.md).", "os-note", "os-mt-s"));
            page.Add(join);
            page.Add(status);
            return root;
        }

        // ---------------------------------------------------------------- the local network (#449)

        static LanBrowser s_Browser;

        /// <summary>Lists the games announced on the local network while the page is shown, polling every half second; joining one calls <paramref name="join"/> with its address.</summary>
        static void Browse(VisualElement page, VisualElement list, Label note, Action<string> join)
        {
            StopBrowsing();
            LanBrowser browser;
            try
            {
                browser = new LanBrowser();
            }
            catch (SocketException e)
            {
                // TRANSLATORS: A label in the multiplayer page. {0} is the message
                note.text = Translations.T("Cannot look for games on this network: {0}", e.Message);
                return;
            }

            s_Browser = browser;
            var clock = Stopwatch.StartNew();
            bool first = true;
            bool lookedAWhile = false;
            page.schedule.Execute(() =>
            {
                if (browser != s_Browser)
                {
                    return;
                }

                bool changed = browser.Poll(clock.ElapsedMilliseconds);
                bool looked = clock.ElapsedMilliseconds >= 3000;
                if (changed || first || looked != lookedAWhile)
                {
                    first = false;
                    lookedAWhile = looked;
                    Fill(list, note, browser.Games, join, looked);
                }
            }).Every(500);
            page.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (s_Browser == browser)
                {
                    StopBrowsing();
                }
            });
        }

        static void StopBrowsing()
        {
            s_Browser?.Dispose();
            s_Browser = null;
        }

        static void Fill(VisualElement list, Label note, IReadOnlyList<LanGame> games, Action<string> join, bool lookedAWhile)
        {
            list.Clear();
            note.text = games.Count > 0
                ? string.Empty
                : lookedAWhile
                    ? Translations.T("No games found on this network. Games hosted on it show up here by themselves; a game elsewhere is joined by its address below.")
                    : Translations.T("Looking for games…");
            note.SetShown(games.Count == 0);
            string mine = Core.BuildInfo.Handshake;
            foreach (LanGame g in games)
            {
                LanAnnouncement a = g.Announcement;
                var row = Ui.Box("os-row", "os-mt-s");
                string host = Clean(a.Name);
                // TRANSLATORS: "{0} at {1}: {2}, {3} of {4} pl": A text in the multiplayer page. {0} is the trim; {1} is the address; {2} is the kind name; {3} is the players; {4} is the max players | "A game": A text in the multiplayer page. Short text: keep the translation short too
                string text = Translations.T("{0} at {1}: {2}, {3} of {4} players", host.Trim().Length > 0 ? host : Translations.T("A game"), g.Address, KindName(a.Kind), a.Players, a.MaxPlayers);
                if (a.InProgress)
                {
                    // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
                    text += " · " + Translations.T("in progress");
                }

                if (a.PasswordNeeded)
                {
                    // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
                    text += " · " + Translations.T("password needed");
                }

                bool sameVersion = a.GameVersion == mine;
                if (!sameVersion)
                {
                    // TRANSLATORS: A text in the multiplayer page. {0} is the clean; {1} is the mine
                    text += " · " + Translations.T("version {0}, not {1}", Clean(a.GameVersion), mine);
                }

                row.Add(Ui.Raw(text, "os-grow"));
                string address = g.Address;
                // TRANSLATORS: A button label in the multiplayer page. Short text: keep the translation short too
                Button button = Ui.Button("Join", () => join(address));
                button.SetEnabled(sameVersion && a.Players < a.MaxPlayers);
                row.Add(button);
                list.Add(row);
                if (sameVersion && g.Packages != null)
                {
                    list.Add(ContentCheck(g.Packages));
                }
            }
        }

        // ---------------------------------------------------------------- the game's content, before joining (#587)

        static List<(string Id, SemVersion Version)> s_Installed;
        static int s_ProbeRun;

        /// <summary>Every installed package's id and version, read once while the page is shown (again after a Get).</summary>
        static List<(string Id, SemVersion Version)> Installed()
        {
            if (s_Installed != null) return s_Installed;
            var errors = new List<string>();
            List<ModPackage> packages = Scripting.GameContent.FindInstalled(errors);
            s_Installed = new List<(string, SemVersion)>(packages.Count);
            foreach (ModPackage p in packages)
            {
                s_Installed.Add((p.Id, p.Version));
                p.Dispose();
            }

            return s_Installed;
        }

        /// <summary>What a game runs against what is installed here: what is missing, each with Get when a repository or git source has it.</summary>
        static VisualElement ContentCheck(SessionPackages packages)
        {
            var box = Ui.Box("os-col", "os-mt-s");
            Render(box, packages);
            return box;
        }

        static void Render(VisualElement box, SessionPackages packages)
        {
            box.Clear();
            string[] enabled = UserSettings.Current.LastSetup.EnabledMods ?? Array.Empty<string>();
            SessionPackageCheck check = packages.Check(Installed(), enabled, GameFlow.CanGetPackage);
            if (check.LooksReady && check.NotListed == 0)
            {
                box.Add(Ui.Raw(Translations.T("You have every package this game runs."), "os-note"));
                return;
            }

            var progress = Ui.Raw(string.Empty, "os-note");
            foreach (SessionPackageNeed need in check.Packages)
            {
                string id = Clean(need.Package.Id), range = Clean(need.Package.Range.Text);
                string line = need.State switch
                {
                    // TRANSLATORS: A text in the multiplayer page. {0} is a value; {1} is the range
                    SessionPackageState.Missing => Translations.T("{0} {1}: not installed.", id, range),
                    // TRANSLATORS: A text in the multiplayer page. {0} is a value; {1} is the range
                    SessionPackageState.OtherVersion => Translations.T("{0} {1}: installed at another version.", id, range),
                    // TRANSLATORS: A text in the multiplayer page. {0} is a value; {1} is the range
                    SessionPackageState.Off => Translations.T("{0} {1}: installed but switched off; switch it on in the Content page.", id, range),
                    _ => null,
                };
                if (line == null) continue;
                var row = Ui.Box("os-row");
                Label label = Ui.Raw("• " + line, "os-note", "os-grow");
                label.style.whiteSpace = WhiteSpace.Normal;
                row.Add(label);
                if (need.CanGet && GameFlow.GetPackage != null)
                {
                    SessionPackage package = need.Package;
                    Button get = null;
                    get = Ui.Plain(new Button(() =>
                    {
                        get.SetEnabled(false);
                        // TRANSLATORS: A label in the multiplayer page. {0} is the package
                        progress.text = Translations.T("Getting {0}...", package.Id);
                        System.Threading.Tasks.Task<string> job = GameFlow.GetPackage(package.Id, package.Range);
                        IVisualElementScheduledItem poll = null;
                        poll = box.schedule.Execute(() =>
                        {
                            if (!job.IsCompleted) return;
                            poll.Pause();
                            string error = job.IsFaulted ? job.Exception?.GetBaseException().Message : job.Result;
                            if (error != null)
                            {
                                progress.text = error;
                                get.SetEnabled(true);
                                return;
                            }

                            s_Installed = null; // read what is installed again
                            Render(box, packages);
                        }).Every(250);
                    // TRANSLATORS: A button label in the multiplayer page. {0} is the package
                    }) { text = Translations.T("Get {0}", package.Id) }); // an id the host sent (#1051)
                    row.Add(get);
                }

                box.Add(row);
            }

            foreach (string extra in check.Extra)
            {
                // TRANSLATORS: A text in the multiplayer page (element os-note). {0} is the clean
                box.Add(Ui.Raw("• " + Translations.T("{0}: switched on here, but this game does not run it; switch it off in the Content page.", Clean(extra)), "os-note"));
            }

            if (check.NotListed > 0)
            {
                // TRANSLATORS: A text in the multiplayer page (element os-note). {0} is the count
                box.Add(Ui.Raw(Translations.N(check.NotListed, "The game runs {0} more package it did not list; joining checks it.", "The game runs {0} more packages it did not list; joining checks them.", check.NotListed), "os-note"));
            }

            box.Add(progress);
        }

        /// <summary>Asks the game at the address what it runs (#587) and shows it in <paramref name="box"/>.</summary>
        static void Probe(VisualElement box, string address)
        {
            box.Clear();
            if (!NetAddress.TryParse(address, out _, out _))
            {
                // TRANSLATORS: A text in the multiplayer page (element os-note). {0} is the clean; {1} is the default port
                box.Add(Ui.Raw(Translations.T("\"{0}\" is not an address: write host:port, for example 192.168.1.20:{1}.", Clean(address), NetAddress.DefaultPort), "os-note"));
                return;
            }

            box.Add(Ui.Raw(Translations.T("Asking the game what it runs…"), "os-note"));
            var clock = Stopwatch.StartNew();
            var probe = new SessionProbe(new TcpNetDialer(), address, 0);
            box.RegisterCallback<DetachFromPanelEvent>(_ => probe.Dispose()); // the page went: let the connection go
            int run = ++s_ProbeRun;
            IVisualElementScheduledItem poll = null;
            poll = box.schedule.Execute(() =>
            {
                if (run != s_ProbeRun)
                {
                    // Asked again since: this one is no longer shown.
                    probe.Dispose();
                    poll.Pause();
                    return;
                }

                if (!probe.Poll(clock.ElapsedMilliseconds)) return;
                poll.Pause();
                box.Clear();
                if (!probe.Answered)
                {
                    box.Add(Ui.Raw(Translations.T("The game did not say what it runs (it may be an older version, or not reachable); joining checks the content."), "os-note"));
                    return;
                }

                string mine = Core.BuildInfo.Handshake;
                if (probe.Info.GameVersion != mine)
                {
                    // TRANSLATORS: A text in the multiplayer page (element os-note). {0} is the clean; {1} is the mine
                    box.Add(Ui.Raw(Translations.T("version {0}, not {1}", Clean(probe.Info.GameVersion), mine), "os-note"));
                    return;
                }

                if (probe.Info.PasswordNeeded)
                {
                    box.Add(Ui.Raw(Translations.T("This game has a password."), "os-note"));
                }

                if (probe.Packages == null)
                {
                    box.Add(Ui.Raw(Translations.T("The game did not say what it runs (it may be an older version, or not reachable); joining checks the content."), "os-note"));
                    return;
                }

                box.Add(ContentCheck(probe.Packages));
            }).Every(100);
        }

        static string KindName(LanGameKind kind) => kind switch
        {
            LanGameKind.Server => Translations.T("with a server"),
            LanGameKind.DedicatedServer => Translations.T("a dedicated server"),
            // TRANSLATORS: A text in the multiplayer page. Short text: keep the translation short too
            _ => Translations.T("serverless"),
        };

        /// <summary>Text from the network, shown as plain text: no markup.</summary>
        static string Clean(string s) => (s ?? string.Empty).Replace('<', '‹').Replace('>', '›');

        /// <summary>
        /// The password to join with (#1165): the clicked picture code when it
        /// is whole, else what was typed (a picture code pasted as text counts
        /// as that code, MultiplayerRuntime.Join). Null, or why not: a code
        /// clicked only in part.
        /// </summary>
        static string JoinPassword(out string password)
        {
            password = s_JoinPassword;
            if (s_JoinCode.Count == 0)
            {
                return null;
            }

            if (s_JoinCode.Count < SessionCode.Length)
            {
                // TRANSLATORS: why joining waits; {0} is how many pictures are still to click (1 to 7).
                return Translations.N(SessionCode.Length - s_JoinCode.Count, "The picture code needs {0} more picture.", "The picture code needs {0} more pictures.");
            }

            password = SessionCode.ToPassword(s_JoinCode);
            return null;
        }

        static string LockNote(HostLock how) => how switch
        {
            // TRANSLATORS: under the Host card's choices; {0} is the number of pictures in a picture code (8).
            HostLock.Pictures => Translations.T("The game draws {0} pictures; pass them on to the players who join.", SessionCode.Length),
            HostLock.Password => Translations.T("Players who join give this password."),
            _ => Translations.T("No password: only players on this network can join."),
        };

        static string KindNote(SessionKind kind) => kind == SessionKind.Mesh
            ? Translations.T("No server: every player connects to every other, so each must be reachable at their address. Best for a few friends, up to about 8. The game goes on when its creator leaves.")
            : Translations.T("This machine is the server: players connect only to it, so only it needs a reachable address. For more players, or players behind routers. The game ends when the server leaves.");
    }
}
