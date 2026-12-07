using System;

namespace OpenSquare.Core.Pictures
{
    /// <summary>
    /// The ids the HUD asks the thumbnail service for (issues #467, #468). An
    /// id is <c>kind:key</c>: <c>tool:road.preset.core.collector</c>,
    /// <c>dock:transport/rail</c>, <c>manager:economy</c>, <c>lens:traffic</c>,
    /// <c>advisor:transport</c>. An asset's picture is asked for by its full
    /// id (<c>package/asset</c>), which has no kind. Unity-free.
    /// <para>
    /// A package may ship the picture of any of them as
    /// <c>pictures/&lt;kind&gt;/&lt;key&gt;.png</c> (or <c>.jpg</c>); see
    /// <see cref="ShippedPictures"/>. The key's slashes are folders.
    /// </para>
    /// </summary>
    public static class PictureIds
    {
        public const string ToolKind = "tool", DockKind = "dock", ManagerKind = "manager", LensKind = "lens", AdvisorKind = "advisor", GlyphKind = "glyph";

        /// <summary>The folder of shipped pictures in a package.</summary>
        public const string Folder = "pictures";

        /// <summary>A road, track or zone tool, or any other tool: the id of its <c>HudTool</c> or menu option.</summary>
        public static string Tool(string toolId) => ToolKind + ":" + toolId;

        /// <summary>A dock category, a tab of it, or a section of the tab (ids of <c>Core.Dock</c>).</summary>
        public static string Dock(string category, string tab = null, string section = null)
        {
            string key = category;
            if (tab != null) key += "/" + tab;
            if (section != null) key += "/" + section;
            return DockKind + ":" + key;
        }

        /// <summary>A manager's panel (the id of its <c>HudPanel</c>, such as "economy").</summary>
        public static string Manager(string managerId) => ManagerKind + ":" + managerId;

        /// <summary>A map mode (the id of its <c>HudOverlay</c>, such as "traffic").</summary>
        public static string Lens(string overlayId) => LensKind + ":" + overlayId;

        /// <summary>
        /// A small glyph for a verb or a status (close, pin, undo, warning; issue #469): the name of its
        /// <c>IconKind</c> in lower case with dashes (<c>glyph:close</c>, <c>glyph:thumbs-up</c>), or the
        /// name of a game icon (<c>glyph:os-bridge-arch</c>). Without a shipped picture the package glyph is drawn (GlyphNames).
        /// </summary>
        public static string Glyph(string glyphId) => GlyphKind + ":" + glyphId;

        /// <summary>An advisor: the notification area it speaks for, lower case ("transport", "finance").</summary>
        public static string Advisor(string area) => AdvisorKind + ":" + area;

        /// <summary>
        /// Splits an id. Also takes a dock picture key as <c>DockCatalog.PictureKey</c>
        /// writes it (<c>dock/transport/rail</c>) and a bare key a dock file's
        /// <c>picture</c> names (<c>my-key</c>), both as kind <c>dock</c>. False
        /// for an empty id, an unknown kind or a key that is not safe as a file path.
        /// </summary>
        public static bool TryParse(string id, out string kind, out string key)
        {
            kind = key = null;
            if (string.IsNullOrEmpty(id)) return false;
            int colon = id.IndexOf(':');
            if (colon > 0)
            {
                kind = id.Substring(0, colon);
                key = id.Substring(colon + 1);
            }
            else if (id.StartsWith("dock/", StringComparison.Ordinal))
            {
                kind = DockKind;
                key = id.Substring(5);
            }
            else
            {
                kind = DockKind;
                key = id;
            }

            if (!IsKind(kind) || !IsSafeKey(key))
            {
                kind = key = null;
                return false;
            }

            return true;
        }

        /// <summary>The id in its one written form (<c>dock/rail</c> becomes <c>dock:rail</c>); null when it is not one.</summary>
        public static string Normalise(string id) => TryParse(id, out string kind, out string key) ? kind + ":" + key : null;

        /// <summary>The path of the picture a package ships for the id, without extension (<c>pictures/tool/road.straight</c>); null for no valid id.</summary>
        public static string ShippedPath(string id) => TryParse(id, out string kind, out string key) ? Folder + "/" + kind + "/" + key : null;

        public static bool IsKind(string kind) =>
            kind == ToolKind || kind == DockKind || kind == ManagerKind || kind == LensKind || kind == AdvisorKind || kind == GlyphKind;

        /// <summary>Letters, digits, dot, dash, underscore and single slashes between names; never empty, never starting with a dot or slash, never "..".</summary>
        public static bool IsSafeKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key[0] == '/' || key[0] == '.' || key[key.Length - 1] == '/') return false;
            if (key.Contains("..") || key.Contains("//")) return false;
            foreach (char c in key)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_' || c == '/';
                if (!ok) return false;
            }

            return true;
        }
    }
}
