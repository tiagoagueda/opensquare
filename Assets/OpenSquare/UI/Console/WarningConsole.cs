using System.Globalization;
using System.Text;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.Disasters;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>warnings</c> console command (issue #357): the city's warning
    /// facilities and the lead each kind of disaster would get, the warnings
    /// out, and who a warning reached at a point (see docs/COMMANDS.md).
    /// </summary>
    static class WarningConsole
    {
        const string UsageText = "Usage: warnings [x z]";

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "warnings",
                Usage = "[x z]",
                Help = "Lists the city's warning facilities, the lead each kind of disaster would get at the map's centre, and the warnings out; with a point, who the warning there reached and how long before.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            WarningCentre centre = WarningSession.Centre;
            WarningNetwork network = WarningSession.Network;
            if (args.Length == 2)
            {
                if (!float.TryParse(args[0], NumberStyles.Float, Inv, out float x) || !float.TryParse(args[1], NumberStyles.Float, Inv, out float z)) return UsageText;
                WarningReach r = centre.ReachAt(x, z);
                if (r.WarningId == 0) return Translations.T("No warning is out there.");
                return r.Siren
                    // TRANSLATORS: Console output in the warning console. {0} is the kind name; {1} is the share bp; {2} is a length of time
                    ? Translations.T("{0} warning: sirens heard, {1}% of the people there warned, {2} before it gets there.", WarningReadout.KindName(r.Kind), r.ShareBp / 100,
                        WarningReadout.Duration(r.LeadMs / 1000d))
                    // TRANSLATORS: Console output in the warning console. {0} is the kind name; {1} is the share bp; {2} is a length of time
                    : Translations.T("{0} warning: {1}% of the people there warned, {2} before it gets there.", WarningReadout.KindName(r.Kind), r.ShareBp / 100,
                        WarningReadout.Duration(r.LeadMs / 1000d));
            }

            if (args.Length != 0) return UsageText;

            var sb = new StringBuilder();
            int working = 0;
            foreach (WarningFacility f in network.Facilities)
            {
                if (f.Working) working++;
            }

            // TRANSLATORS: Console output in the warning console. {0} is the count; {1} is the working; {2} is the has centre
            sb.Append(Translations.T("{0} warning facilities, {1} working; civil protection centre: {2}.", network.Facilities.Count, working,
                // TRANSLATORS: "yes": Console output in the warning console. Short text: keep the translation short too | "no": Console output in the warning console. Short text: keep the translation short too
                network.HasCentre ? Translations.T("yes") : Translations.T("no")));
            foreach (string kind in HazardKinds.All)
            {
                if (!WarningRules.Applies(kind)) continue;
                WarningLead lead = network.LeadFor(kind, 0f, 0f);
                // TRANSLATORS: Console output in the warning console. {0} is the kind name; {1} is the any
                sb.Append('\n').Append(Translations.T("{0}: {1}", WarningReadout.KindName(kind), lead.Any
                    // TRANSLATORS: "warned {0} ahead by the city's": Console output in the warning console. {0} is a length of time | "the national notice, {0} ahead": Console output in the warning console. {0} is a length of time
                    ? (lead.Sensed ? Translations.T("warned {0} ahead by the city's sensors", WarningReadout.Duration(lead.Seconds)) : Translations.T("the national notice, {0} ahead", WarningReadout.Duration(lead.Seconds)))
                    // TRANSLATORS: Console output in the warning console. Short text: keep the translation short too
                    : Translations.T("no warning")));
            }

            if (centre.Active.Count == 0) sb.Append('\n').Append(Translations.T("No warning is out."));
            foreach (DisasterWarning w in centre.Active)
            {
                // TRANSLATORS: Console output in the warning console. {0} is the to string; {1} is the kind name; {2} is the stage name; {3} is a length of time; {4} is the count; {5} is the broadcast bp
                sb.Append('\n').Append(Translations.T("Warning {0}: {1}, {2}, lead {3}, {4} sirens, alerts {5}%.", w.Id.ToString(Inv), WarningReadout.KindName(w.Kind), StageName(w),
                    WarningReadout.Duration(w.LeadSeconds), w.Sirens.Count, w.BroadcastBp / 100));
            }

            // TRANSLATORS: Console output in the warning console. {0} is the issued count; {1} is the unwarned count
            sb.Append('\n').Append(Translations.T("Warnings issued: {0}; disasters that struck unwarned: {1}.", centre.IssuedCount, centre.UnwarnedCount));
            return sb.ToString();
        }

        static string StageName(DisasterWarning w) => w.Stage switch
        {
            WarningStage.Pending => w.Planned ? Translations.T("goes out in time") : Translations.T("no warning coming"),
            // TRANSLATORS: Console output in the warning console. Short text: keep the translation short too
            WarningStage.Issued => Translations.T("out"),
            // TRANSLATORS: Console output in the warning console. Short text: keep the translation short too
            WarningStage.Struck => Translations.T("struck"),
            // TRANSLATORS: Console output in the warning console. Short text: keep the translation short too
            _ => Translations.T("over"),
        };
    }
}
