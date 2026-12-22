using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The trust and consent prompts' wording never comes from a package's language file (#1060):
    /// every text they show must be in <see cref="Translations.Guarded"/>, and every guarded text must
    /// still be one the game shows (a reworded prompt would otherwise lose its guard unnoticed).
    /// </summary>
    public class GuardedTextsTests
    {
        /// <summary>Files whose every translated text is part of a trust or consent prompt.</summary>
        static readonly string[] PromptFiles = { "UI/Menu/TrustedPluginPanel.cs", "UI/Menu/PackageListItem.cs", "Core/Modding/TrustedCode.cs" };

        static readonly Regex Shown = new Regex(
            @"(?:Translations\.(?:T|Mark|N)|Ui\.(?:Text|Button|Checkbox|LocaliseTooltip|Localise))\s*\((?:[^""()]*?,\s*)?""((?:[^""\\]|\\.)*)""");

        static string Source => Path.Combine(Application.dataPath, "OpenSquare");

        static string Unescape(string literal) => Regex.Unescape(literal);

        [Test]
        public void EveryTextOfTheTrustPromptsIsGuarded()
        {
            var missing = new List<string>();
            foreach (string file in PromptFiles)
            {
                foreach (Match m in Shown.Matches(File.ReadAllText(Path.Combine(Source, file))))
                {
                    string english = Unescape(m.Groups[1].Value);
                    if (!Translations.IsGuarded(english)) missing.Add(file + ": " + english);
                }
            }

            foreach (ModCompatibilityState s in Enum.GetValues(typeof(ModCompatibilityState)))
            {
                if (!Translations.IsGuarded(ModCompatibility.EnglishName(s))) missing.Add("ModCompatibility: " + ModCompatibility.EnglishName(s));
            }

            foreach (ModCompatibilityEvidence e in Enum.GetValues(typeof(ModCompatibilityEvidence)))
            {
                if (!Translations.IsGuarded(ModVerification.EnglishName(e))) missing.Add("ModVerification: " + ModVerification.EnglishName(e));
            }

            Assert.That(missing, Is.Empty, "Add these to Translations' guarded texts, so no package can reword them.");
        }

        [Test]
        public void EveryGuardedTextIsStillShownByTheGame()
        {
            var shown = new HashSet<string>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(Source, "*.cs", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\', '/');
                if (path.Contains("/Tests/") || path.EndsWith("/Core/Localization/Translations.cs")) continue;
                foreach (Match m in Shown.Matches(File.ReadAllText(file))) shown.Add(Unescape(m.Groups[1].Value));
            }

            List<string> stale = Translations.Guarded.Where(g => !shown.Contains(g)).ToList();
            Assert.That(stale, Is.Empty, "These guarded texts are no longer shown: update the list to the new wording.");
        }
    }
}
