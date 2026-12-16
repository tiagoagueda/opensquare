using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Beside each <c>shot</c> picture, <c>name.texts.txt</c> (issue #870): the texts the picture shows
    /// (labels and buttons that are on screen) and the tooltips of those elements, one per line, a new
    /// line written \n and a backslash \\. <c>Tools/weblate/upload_screenshots.py</c> reads it to link
    /// the picture to its texts on Weblate. It never fails a step: with no document or a throwing
    /// element there is simply no file.
    /// </summary>
    public sealed partial class HudScript
    {
        static void WriteShownTexts(string picture)
        {
            try
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var lines = new StringBuilder();
                foreach (UIDocument doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                {
                    VisualElement root = doc.rootVisualElement;
                    if (root == null) continue;
                    foreach (VisualElement e in root.Query<VisualElement>().ToList())
                    {
                        if (!ShownOnScreen(e)) continue;
                        if (e is TextElement label) AddShownText(label.text, seen, lines);
                        AddShownText(e.tooltip, seen, lines);
                    }
                }

                File.WriteAllText(Path.ChangeExtension(picture, ".texts.txt"), lines.ToString(), new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // A picture is the step's work; its list of texts is a bonus.
            }
        }

        static void AddShownText(string text, HashSet<string> seen, StringBuilder lines)
        {
            if (string.IsNullOrWhiteSpace(text) || !seen.Add(text)) return;
            lines.Append(text.Replace("\\", "\\\\").Replace("\r", string.Empty).Replace("\n", "\\n")).Append('\n');
        }

        static bool ShownOnScreen(VisualElement e)
        {
            for (VisualElement v = e; v != null; v = v.parent)
            {
                IResolvedStyle style = v.resolvedStyle;
                if (style.display == DisplayStyle.None || style.visibility == Visibility.Hidden || style.opacity <= 0f) return false;
            }

            return e.worldBound.width > 0f && e.worldBound.height > 0f;
        }
    }
}
