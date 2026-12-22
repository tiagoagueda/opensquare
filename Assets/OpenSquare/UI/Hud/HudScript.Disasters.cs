using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The check of issue #829 (from #615) for every notice a disaster posts, not just the first one that offers Evacuate
    /// (M13 wave 7, lane D4): <c>Tools/hudrun/checks/disaster-notices.hud</c> plays it.
    /// </summary>
    public sealed partial class HudScript
    {
        /// <summary>The titles of a hazard's own notices at warning level or above, in the language the game runs in.</summary>
        static string[] DisasterNoticeTitles(string kind)
        {
            switch (kind)
            {
                case "landslide":
                    // TRANSLATORS: "Landslide watch": A text in the hud script. Short text: keep the translation short too | "Landslide threat": A text in the hud script. Short text: keep the translation short too | "Landslide": A text in the hud script. Short text: keep the translation short too
                    return new[] { Translations.T("Landslide watch"), Translations.T("Landslide threat"), Translations.T("Landslide") };
                case "meteor":
                    // TRANSLATORS: "Meteor coming": A text in the hud script. Short text: keep the translation short too | "Meteor strike": A text in the hud script. Short text: keep the translation short too
                    return new[] { Translations.T("Meteor coming"), Translations.T("Meteor strike") };
                case "volcano":
                    return new[]
                    {
                        Translations.T("Volcano unrest: alert yellow"), Translations.T("Volcano alert orange"), Translations.T("Volcano alert red"),
                        // TRANSLATORS: A text in the hud script. Short text: keep the translation short too
                        Translations.T("Volcanic eruption"), Translations.T("Lava and ash damage"),
                    };
                case "tsunami":
                    return new[] { TsunamiReadout.Title(TsunamiNotice.Coming), TsunamiReadout.Title(TsunamiNotice.FirstWave) };
                default:
                    return Array.Empty<string>();
            }
        }

        /// <summary>The title of the notice that tells a hazard has struck: once it is judged the step does not wait for the aftermath.</summary>
        static string DisasterStrikeTitle(string kind)
        {
            switch (kind)
            {
                // TRANSLATORS: A text in the hud script. Short text: keep the translation short too
                case "landslide": return Translations.T("Landslide");
                // TRANSLATORS: A text in the hud script. Short text: keep the translation short too
                case "meteor": return Translations.T("Meteor strike");
                // TRANSLATORS: A text in the hud script. Short text: keep the translation short too
                case "volcano": return Translations.T("Volcanic eruption");
                case "tsunami": return TsunamiReadout.Title(TsunamiNotice.FirstWave);
                default: return null;
            }
        }

        /// <summary>
        /// <c>expect-notices-placed kind [s]</c>: waits for the city's warning of that hazard kind, then judges every notice of that
        /// hazard at warning level or above, as it is posted while the warning lasts (up to s seconds, 120): each lies within
        /// <see cref="EvacuationNotices.SamePlaceM"/> of the warning and offers Evacuate, or lies farther and offers none
        /// (<see cref="NoticePlacement"/>). Fails on the first that does neither, naming it, and when no notice offers Evacuate at all.
        /// </summary>
        static IEnumerator ExpectNoticesPlaced(string kind, float seconds, Outcome outcome)
        {
            if (s_DisasterSkipped)
            {
                outcome.Fail("its disaster was not set off", "SKIPPED");
                yield break;
            }

            string[] titles = DisasterNoticeTitles(kind);
            var judged = new HashSet<long>();
            var report = new List<string>();
            float until = Time.realtimeSinceStartup + seconds;
            float overAt = -1f;
            int withButton = 0;
            bool strikeJudged = false;
            string strikeTitle = DisasterStrikeTitle(kind);
            DisasterWarning warning = null;
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                IReadOnlyList<DisasterWarning> active = WarningSession.Centre.Active;
                DisasterWarning now = active.FirstOrDefault(x => x != null && x.Kind == kind && x.Stage != WarningStage.Over);
                if (warning == null) warning = now;
                if (warning != null && now == null)
                {
                    // Its notices after the end (the toll) are information; wait a moment for the last, then stop.
                    if (overAt < 0f) overAt = Time.realtimeSinceStartup;
                    if (Time.realtimeSinceStartup - overAt > 2f) break;
                }

                if (now != null && world != null && world.IsCreated)
                {
                    EvacuationLedger ledger = EvacuationSystem.Of(world);
                    foreach (Notification n in NotificationFeed.Items)
                    {
                        if (n.Importance < Importance.Warning || Array.IndexOf(titles, n.Title) < 0 || !judged.Add(n.Id)) continue;
                        float away = n.HasLocation
                            ? Vector2.Distance(new Vector2(n.Location.x, n.Location.z), new Vector2(now.X, now.Z))
                            : float.NaN;
                        bool offers = false;
                        if (n.HasLocation)
                        {
                            NoticeEvacuation action = EvacuationNotices.For(active, ledger, n.Location.x, n.Location.z);
                            offers = action.Kind != NoticeEvacuationKind.None && action.Warning == now;
                        }

                        NoticePlacementVerdict verdict = NoticePlacement.Judge(away, offers);
                        if (offers) withButton++;
                        if (n.Title == strikeTitle) strikeJudged = true;
                        report.Add(FormattableString.Invariant($"\"{n.Title}\" {away:0} m, {(offers ? "Evacuate" : "no button")}"));
                        if (!NoticePlacement.Allowed(verdict))
                        {
                            outcome.Fail(FormattableString.Invariant($"warning {now.Id} {kind} at {now.X:0} {now.Z:0}: notice \"{n.Title}\" is {away:0} m away ")
                                + (verdict == NoticePlacementVerdict.NearWithoutButton ? "and offers no Evacuate" : "and offers Evacuate")
                                + FormattableString.Invariant($" (the limit is {EvacuationNotices.SamePlaceM:0} m)"));
                            yield break;
                        }
                    }
                }

                // Done once the strike's notice is judged: the run's player has 15 minutes for all its steps, and the aftermath may take
                // a slow runner longer than that (#829). The wait is also bounded by `until` in real time, whatever the game does.
                if (NoticePlacement.Complete(strikeJudged, withButton)) break;
                s_Progress = warning == null ? $"waiting for a {kind} warning" : $"{kind} warning {warning.Id} out, {report.Count} notices judged";
                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (warning == null)
            {
                outcome.Fail($"no {kind} warning in {seconds:0} s");
                yield break;
            }

            if (withButton == 0)
            {
                outcome.Fail($"warning {warning.Id} {kind}: none of {report.Count} notices ({string.Join("; ", report)}) offers Evacuate");
                yield break;
            }

            outcome.Detail = $"warning {warning.Id} {kind}: {string.Join("; ", report)}";
        }
    }
}
