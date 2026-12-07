using System.Collections.Generic;

namespace OpenSquare.Core.Draw
{
    /// <summary>
    /// What to do with the tool in hand, and its keys (issue #463): the HUD puts the tool's hint here each frame and
    /// the card by the cursor shows it under the readout and the price. It replaced the hint line above the toolbar.
    /// A hint nobody renews goes away, so a tool put down leaves nothing behind. Unity-free.
    /// </summary>
    public static class ToolHint
    {
        static string s_Text;
        static int s_Frame = int.MinValue;

        /// <summary>The hint of this frame, already translated; null or empty says there is none.</summary>
        public static void Show(string text, int frame)
        {
            if (string.IsNullOrEmpty(text))
            {
                Clear();
                return;
            }

            s_Text = text;
            s_Frame = frame;
        }

        public static void Clear()
        {
            s_Text = null;
            s_Frame = int.MinValue;
        }

        /// <summary>The hint of this frame or the one before.</summary>
        public static bool TryGet(int frame, out string text)
        {
            text = s_Text;
            return s_Frame != int.MinValue && frame - s_Frame <= 1 && !string.IsNullOrEmpty(text);
        }

        /// <summary>The hint's lines for the card: one a line, blank ones dropped.</summary>
        public static List<string> Lines(string text)
        {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text)) return lines;
            foreach (string line in text.Split('\n'))
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0) lines.Add(trimmed);
            }

            return lines;
        }
    }
}
