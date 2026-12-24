using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Planning;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>reference</c> console command: the reference pictures under the city
    /// (issue #700). They are this computer's own, so it changes them directly.
    /// </summary>
    static class ReferenceConsoleCommands
    {
        const string UsageText = "[list | files | add <file or path> | remove <n> | move <n> <x> <z> | width <n> <metres> | turn <n> <degrees> | " +
                                 "opacity <n> <percent> | show <n> | hide <n> | lock <n> | unlock <n> | match <n> <x1> <z1> <x2> <z2> <metres>]";

        public static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "reference",
                Usage = UsageText,
                Help = "The plans and old maps laid under the city to trace: lists them, adds one from the reference pictures folder, places, turns, fades, hides, locks and removes them, or matches two map points to their real distance.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            var tool = UnityEngine.Object.FindAnyObjectByType<ReferenceImageTool>();
            if (tool == null) return Translations.T("No city is open.");
            string sub = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            switch (sub)
            {
                case "list":
                    return Describe();

                case "files":
                {
                    List<string> files = ReferenceImageTool.Files();
                    return ReferenceImageTool.Folder + "\n" + string.Join("\n", files);
                }

                case "add":
                {
                    if (args.Length < 2) return Usage();
                    // A path may hold spaces: everything after "add".
                    string problem = tool.AddFile(string.Join(" ", args.Skip(1)));
                    return problem != null ? Translations.T(problem) : Describe();
                }
            }

            ReferenceImageSet set = ReferenceImages.Current;
            if (args.Length < 2 || !int.TryParse(args[1], out int n) || n < 1 || n > set.Images.Count) return Usage();
            tool.Select(n - 1);
            var values = new List<float>();
            foreach (string a in args.Skip(2))
            {
                if (!float.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return Usage();
                values.Add(v);
            }

            switch (sub)
            {
                case "remove" when values.Count == 0: tool.RemoveSelected(); break;
                case "move" when values.Count == 2: tool.Edit(r => r.MoveTo(values[0], values[1])); break;
                case "width" when values.Count == 1: tool.Edit(r => r.SetWidth(values[0])); break;
                case "turn" when values.Count == 1: tool.Edit(r => r.SetRotation(values[0])); break;
                case "opacity" when values.Count == 1: tool.Edit(r => r.SetOpacity(values[0] / 100f)); break;
                case "show" when values.Count == 0: tool.Edit(r => r.Visible = true); break;
                case "hide" when values.Count == 0: tool.Edit(r => r.Visible = false); break;
                case "lock" when values.Count == 0: tool.Edit(r => r.Locked = true); break;
                case "unlock" when values.Count == 0: tool.Edit(r => r.Locked = false); break;
                case "match" when values.Count == 5:
                {
                    string problem = null;
                    tool.Edit(r => problem = r.Match(values[0], values[1], values[2], values[3], values[4]));
                    if (problem != null) return Translations.T(problem);
                    break;
                }

                default: return Usage();
            }

            return Describe();
        }

        static string Usage() => "reference " + UsageText;

        static string Describe()
        {
            IReadOnlyList<ReferenceImage> images = ReferenceImages.Current.Images;
            if (images.Count == 0) return Translations.T("No reference pictures.");
            return string.Join("\n", images.Select((r, i) => string.Format(CultureInfo.InvariantCulture,
                "{0}. {1}: {2}x{3} px, {4:0.#} x {5:0.#} m at {6:0.#}, {7:0.#}, {8:0.#}°, {9:0}%{10}{11}",
                i + 1, r.Name, r.PixelWidth, r.PixelHeight, r.Width, r.Height, r.CentreX, r.CentreZ, r.Rotation, r.Opacity * 100f,
                // TRANSLATORS: Console output: a reference picture (a plan or old map on the ground) is hidden
                r.Visible ? string.Empty : ", " + Translations.T("hidden"),
                // TRANSLATORS: Console output: a reference picture (a plan or old map on the ground) is locked in place
                r.Locked ? ", " + Translations.T("locked") : string.Empty)));
        }
    }
}
