using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Reports;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// "Report an issue" on the Credits page and "Report a problem" in the
    /// pause menu and the error notice (issues #834, #1009): a short form that
    /// files a report without an account, through the project's report relay
    /// (<see cref="UserSettings.ReportServer"/>, Tools/report-relay). The game
    /// fills in its build (<see cref="BuildInfo"/>), the platform and, if the
    /// box stays ticked, the start and the end of the player log with the home
    /// folder hidden; after a session that did not end cleanly, the last
    /// session's log too (<see cref="ErrorWatch.LastSessionUnclean"/>). Before sending it solves
    /// the relay's proof of work (<see cref="AltchaSolver"/>); the relay holds
    /// the only token, so nothing secret ships with the game. The reports land
    /// in a private triage repository, so a link to sign in to the project's
    /// Forgejo stays for anyone who wants to follow up in public.
    /// </summary>
    public static class ReportForm
    {
        public const string FormName = "report-form";

        /// <summary>The relay's challenge, as JsonUtility reads it.</summary>
        [Serializable]
        class Challenge
        {
            public string algorithm;
            public string challenge;
            public long maxnumber;
            public string salt;
            public string signature;
        }

        /// <summary>The relay's answer to a report.</summary>
        [Serializable]
        class Answer
        {
            public bool ok;
            public long number;
            public string error;
        }

        /// <summary>The version a report gives: the build's version and commit (<see cref="BuildInfo"/>), then Unity's.</summary>
        public static string GameVersionText() => ReportDraft.Cut($"{BuildInfo.Describe()}, Unity {Application.unityVersion}", ReportDraft.VersionMax);

        /// <summary>The log Unity kept from the last session, when that session did not end cleanly and the file is there; else null.</summary>
        public static string PreviousLogToOffer()
        {
            if (!ErrorWatch.LastSessionUnclean) return null;
            string previous = ReportDraft.PreviousLogPath(Application.consoleLogPath);
            return previous != null && File.Exists(previous) ? previous : null;
        }

        /// <summary>The platform a report gives: system, OS and graphics card.</summary>
        public static string PlatformText() => ReportDraft.Cut($"{Application.platform}; {SystemInfo.operatingSystem}; {SystemInfo.graphicsDeviceName}", ReportDraft.PlatformMax);

        public static VisualElement Build(Action back)
        {
            var form = Ui.Box("os-col", "os-grow");
            form.name = FormName;

            var header = Ui.Box("os-row");
            // TRANSLATORS: A button label in the report form, beside the previous icon. Short text: keep the translation short too
            Button backButton = Ui.IconButton(IconKind.Previous, "Back", () => back?.Invoke());
            backButton.name = "report-back";
            header.Add(backButton);
            header.Add(Ui.Text("Report an issue", "os-h2"));
            form.Add(header);

            TextField title = TextBox("report-title", ReportDraft.TitleMax, false, Translations.T("What went wrong, in a few words"));
            TextField description = TextBox("report-description", ReportDraft.DescriptionMax, true, Translations.T("What did you do, what did you expect, and what happened?"));
            description.style.minHeight = 140;
            TextField contact = TextBox("report-contact", ReportDraft.ContactMax, false, Translations.T("Email or name, if you want an answer (optional)"));
            Ui.LocaliseTooltip(contact, "Only the project's maintainer sees it.");
            form.Add(title);
            form.Add(description);
            form.Add(contact);

            Toggle attachLog = Ui.Checkbox("Attach the game's log", true);
            attachLog.name = "report-log";
            Ui.LocaliseTooltip(attachLog, "The start and the end of the game's log, with your home folder hidden. They help find the cause.");
            attachLog.AddToClassList("os-mt-s");
            form.Add(attachLog);

            // After a crash the cause is in the last session's log (issue #1009).
            string previousLog = PreviousLogToOffer();
            Toggle attachPrevious = Ui.Checkbox("Attach the log of the last session too", previousLog != null);
            attachPrevious.name = "report-previous-log";
            Ui.LocaliseTooltip(attachPrevious, "The game did not close normally last time. That session's log often shows why.");
            attachPrevious.SetShown(previousLog != null);
            form.Add(attachPrevious);

            Label about = Ui.Raw(GameVersionText() + " - " + PlatformText(), "os-tiny", "os-faint", "os-mt-s");
            about.enableRichText = false;
            about.name = "report-about";
            form.Add(about);

            var actions = Ui.Box("os-row", "os-mt-s");
            Label status = Ui.Raw("", "os-note", "os-grow");
            status.name = "report-status";
            status.enableRichText = false;
            // TRANSLATORS: A button label in the report form. Short text: keep the translation short too
            Button send = Ui.Button("Send", null);
            send.name = "report-send";
            Ui.LocaliseTooltip(send, "No account needed. The report goes to the project's maintainer first.");
            actions.Add(send);
            actions.Add(status);
            form.Add(actions);

            Button signIn = Ui.Button("Sign in to follow up", () => Application.OpenURL(CreditsPage.ReportIssueUrl), "os-mt-s");
            signIn.name = "report-sign-in";
            signIn.tooltip = CreditsPage.ReportIssueUrl;
            form.Add(signIn);

            bool sending = false;
            void Refresh()
            {
                title.EnableInClassList("os-error", title.value.Length > 0 && !ReportDraft.TitleFits(title.value));
                description.EnableInClassList("os-error", description.value.Length > 0 && !ReportDraft.DescriptionFits(description.value));
                send.SetEnabled(!sending && ReportDraft.CanSend(title.value, description.value, contact.value));
            }

            title.RegisterValueChangedCallback(_ => Refresh());
            description.RegisterValueChangedCallback(_ => Refresh());
            contact.RegisterValueChangedCallback(_ => Refresh());
            Refresh();

            send.clicked += () =>
            {
                sending = true;
                send.SetEnabled(false);
                status.RemoveFromClassList("os-error");
                // TRANSLATORS: A label in the report form. Short text: keep the translation short too
                status.text = Translations.T("Sending…");
                Send(title.value, description.value, contact.value, attachLog.value, attachLog.value && attachPrevious.value ? previousLog : null, (ok, message) =>
                {
                    sending = false;
                    status.text = message;
                    status.EnableInClassList("os-error", !ok);
                    if (ok)
                    {
                        title.value = string.Empty;
                        description.value = string.Empty;
                    }

                    Refresh();
                });
            };

            return form;
        }

        static TextField TextBox(string name, int maxLength, bool multiline, string placeholder)
        {
            var field = new TextField { name = name, maxLength = maxLength, multiline = multiline };
            field.textEdition.placeholder = placeholder;
            field.AddToClassList("os-mt-s");
            if (multiline)
            {
                field.style.whiteSpace = WhiteSpace.Normal;
            }

            return field;
        }

        /// <summary>The relay's address, or null when the setting is not an http(s) address.</summary>
        static string Server()
        {
            string server = UserSettings.Current.ReportServer;
            if (string.IsNullOrWhiteSpace(server) || !Uri.TryCreate(server.Trim(), UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            {
                return null;
            }

            return uri.ToString().TrimEnd('/');
        }

        /// <summary>
        /// Asks the relay for a challenge, solves it off the main thread, then
        /// sends the report; <paramref name="done"/> gets whether it was filed
        /// and the words to show.
        /// </summary>
        static void Send(string title, string description, string contact, bool withLog, string previousLog, Action<bool, string> done)
        {
            string server = Server();
            if (server == null)
            {
                done(false, Translations.T("The report server in the settings is not a web address."));
                return;
            }

            UnityWebRequest ask = UnityWebRequest.Get(server + "/api/challenge");
            ask.SetRequestHeader("User-Agent", BuildInfo.UserAgent);
            ask.timeout = 20;
            ask.SendWebRequest().completed += _ =>
            {
                Challenge challenge = null;
                try
                {
                    if (ask.result == UnityWebRequest.Result.Success)
                    {
                        challenge = JsonUtility.FromJson<Challenge>(ask.downloadHandler.text);
                    }
                }
                catch (Exception)
                {
                    challenge = null;
                }
                finally
                {
                    ask.Dispose();
                }

                if (challenge == null || challenge.algorithm != AltchaSolver.Algorithm || challenge.maxnumber <= 0)
                {
                    done(false, Translations.T("The report server cannot be reached. Try again later, or sign in to report it."));
                    return;
                }

                // A log is read now, so it ends just before the report: its start and its end, read by seeking (issue #1009).
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string log = withLog
                    ? ReportDraft.Attachment(ReportDraft.LogHeadAndTail(Application.consoleLogPath, home),
                        previousLog != null ? ReportDraft.LogHeadAndTail(previousLog, home) : null)
                    : string.Empty;
                string version = GameVersionText(), platform = PlatformText();
                string performance = Core.Setup.FrameTimings.ReportLine(PerfOverlay.Timings.Current()); // #1268
                Task.Run(() => AltchaSolver.Solve(challenge.salt, challenge.challenge, Math.Min(challenge.maxnumber, 50_000_000L), CancellationToken.None))
                    .ContinueWith(solved =>
                    {
                        long number = solved.Status == TaskStatus.RanToCompletion ? solved.Result : -1;
                        if (number < 0)
                        {
                            done(false, Translations.T("The report server cannot be reached. Try again later, or sign in to report it."));
                            return;
                        }

                        var form = new WWWForm();
                        form.AddField("title", ReportDraft.Cut(title, ReportDraft.TitleMax), Encoding.UTF8);
                        form.AddField("description", ReportDraft.WithPerformance(description, performance), Encoding.UTF8);
                        form.AddField("contact", ReportDraft.Cut(contact, ReportDraft.ContactMax), Encoding.UTF8);
                        form.AddField("version", version, Encoding.UTF8);
                        form.AddField("platform", platform, Encoding.UTF8);
                        form.AddField("source", "game", Encoding.UTF8);
                        form.AddField("altcha", AltchaSolver.Payload(challenge.algorithm, challenge.challenge, number, challenge.salt, challenge.signature), Encoding.UTF8);
                        if (log.Length > 0)
                        {
                            form.AddBinaryData("attachment", Encoding.UTF8.GetBytes(log), "Player.log", "text/plain");
                        }

                        Deliver(server, form, done);
                    }, TaskScheduler.FromCurrentSynchronizationContext());
            };
        }

        static void Deliver(string server, WWWForm form, Action<bool, string> done)
        {
            UnityWebRequest post = UnityWebRequest.Post(server + "/api/report", form);
            post.SetRequestHeader("User-Agent", BuildInfo.UserAgent);
            post.timeout = 60;
            post.SendWebRequest().completed += _ =>
            {
                try
                {
                    Answer answer = null;
                    try
                    {
                        answer = JsonUtility.FromJson<Answer>(post.downloadHandler?.text ?? string.Empty);
                    }
                    catch (Exception)
                    {
                        answer = null;
                    }

                    if (post.result == UnityWebRequest.Result.Success && answer != null && answer.ok)
                    {
                        done(true, Translations.T("Thank you: your report is in."));
                        return;
                    }

                    done(false, ErrorText(answer?.error));
                }
                finally
                {
                    post.Dispose();
                }
            };
        }

        /// <summary>The words for the relay's error codes (Tools/report-relay/README.md, "The API").</summary>
        public static string ErrorText(string code) => code switch
        {
            "rate-limited" => Translations.T("Too many reports from here. Try again in an hour."),
            "daily-cap" => Translations.T("Too many reports today. Try again tomorrow, or sign in to report it."),
            "proof" => Translations.T("The check before sending failed. Try again."),
            "too-large" => Translations.T("The report is too large. Try again without the log."),
            "attachment-type" => Translations.T("The log could not be sent. Try again without it."),
            "invalid" => Translations.T("Check the title and the description."),
            _ => Translations.T("The report server cannot be reached. Try again later, or sign in to report it."),
        };
    }
}
