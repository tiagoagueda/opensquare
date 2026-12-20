using System;
using System.Collections.Generic;
using OpenSquare.Core.Utilities;

namespace OpenSquare.UI
{
    /// <summary>What a tool wants on screen while it is in hand: a lens, and layers drawn over any lens (issue #481).</summary>
    public sealed class LensRule
    {
        /// <summary>The map mode's id; null leaves the player's lens alone.</summary>
        public string Lens;

        /// <summary>The ids of the layers to turn on (<see cref="LensLayers"/>).</summary>
        public string[] Layers = Array.Empty<string>();

        public LensRule(string lens, params string[] layers)
        {
            Lens = lens;
            Layers = layers ?? Array.Empty<string>();
        }
    }

    /// <summary>The ids of the layers that sit on top of any lens (issue #480).</summary>
    public static class LensLayers
    {
        public const string Contours = "contours";
        public const string Underground = "underground";
        public const string DistrictNames = "district-names";

        /// <summary>The water surface hidden, so the beds show (#1267).</summary>
        public const string NoWater = "no-water";

        /// <summary>The layers in the order the lens box shows them.</summary>
        public static readonly string[] All = { Contours, Underground, NoWater, DistrictNames };

        /// <summary>
        /// Map modes that are layers now and so are not in the palette (they would be exclusive with a lens, and
        /// a layer sits over one): the underground view and the district names. Contours were never a map mode.
        /// </summary>
        public static bool IsLayerMode(string overlayId) => overlayId == Underground;
    }

    /// <summary>
    /// The lens and layers each tool wants (issue #481), as data: the tool's id, else its toolbar group. A tool
    /// not named here leaves the screen alone. Unity-free.
    /// </summary>
    public static class LensRules
    {
        static readonly Dictionary<string, LensRule> s_ById = new Dictionary<string, LensRule>(StringComparer.Ordinal)
        {
            // The terraforming brush and the dams: the lie of the land, not a lens.
            ["terrain.raise"] = new LensRule(null, LensLayers.Contours),
            ["terrain.lower"] = new LensRule(null, LensLayers.Contours),
            ["terrain.flatten"] = new LensRule(null, LensLayers.Contours),
            ["terrain.smooth"] = new LensRule(null, LensLayers.Contours),
            ["water.dam"] = new LensRule("water", LensLayers.Contours),
            // The wind farm tools (turbines, array cable, both substations): the wind lens helps place them (#836).
            [UtilityFamilies.WindTurbines] = new LensRule("wind"),
            [UtilityFamilies.WindArrayCables] = new LensRule("wind"),
            [UtilityFamilies.WindSubstations] = new LensRule("wind"),
            [UtilityFamilies.WindSubstationsMv] = new LensRule("wind"),
        };

        // Keyed by the English group name the toolbar registers (never shown).
        static readonly Dictionary<string, LensRule> s_ByGroup = new Dictionary<string, LensRule>(StringComparer.Ordinal)
        {
            ["Electricity"] = new LensRule("power"),
            ["Water"] = new LensRule("water", LensLayers.Contours),
            ["Sewage"] = new LensRule("sewage", LensLayers.Contours),
            ["Storm drains"] = new LensRule("storm", LensLayers.Contours),
            ["Gas"] = new LensRule("gas"),
            ["Telecommunications"] = new LensRule("telecom"),
            ["District heating"] = new LensRule("heating"),
            ["Zoning"] = new LensRule("zoning"),
            ["Services"] = new LensRule("services"),
        };

        /// <summary>The rule for a tool (by its id, then its group), or null.</summary>
        public static LensRule For(string toolId, string group)
        {
            if (toolId != null && s_ById.TryGetValue(toolId, out LensRule byId)) return byId;
            return group != null && s_ByGroup.TryGetValue(group, out LensRule byGroup) ? byGroup : null;
        }

        /// <summary>
        /// The rule of the network piece the selected card shows (issue #435): its network's lens, which the HUD
        /// puts up while no tool with a rule is in hand, and takes down with the card. Null when none.
        /// </summary>
        public static LensRule Selected { get; private set; }

        /// <summary>Says which lens the selected piece wants (null: none); cheap when it does not change.</summary>
        public static void Select(string lens)
        {
            if (lens != Selected?.Lens) Selected = lens == null ? null : new LensRule(lens);
        }

        /// <summary>The map mode ids the rules ask for (for tests).</summary>
        public static IEnumerable<string> Lenses
        {
            get
            {
                foreach (LensRule r in s_ById.Values) if (r.Lens != null) yield return r.Lens;
                foreach (LensRule r in s_ByGroup.Values) if (r.Lens != null) yield return r.Lens;
            }
        }

        /// <summary>Every layer id the rules ask for (for tests).</summary>
        public static IEnumerable<string> Layers
        {
            get
            {
                foreach (LensRule r in s_ById.Values) foreach (string l in r.Layers) yield return l;
                foreach (LensRule r in s_ByGroup.Values) foreach (string l in r.Layers) yield return l;
            }
        }
    }

    /// <summary>
    /// Makes the lens follow the tool (issue #481): when a tool with a <see cref="LensRule"/> comes into hand it
    /// turns on the lens and layers it wants, remembering what the player had; when the tool is put away, what
    /// the player had comes back. What the player changed meanwhile is left as they set it. Unity-free, tested in
    /// .NET (<c>LensFollowTests</c>); the HUD gives it the screen as a <see cref="IScreen"/>.
    /// </summary>
    public sealed class LensFollower
    {
        /// <summary>What the follower turns on and off.</summary>
        public interface IScreen
        {
            /// <summary>The id of the lens shown, or null for none.</summary>
            string Lens { get; }

            /// <summary>Whether the lens is a map mode that exists and can be shown now.</summary>
            bool CanShow(string lens);

            /// <summary>Shows a lens (one at a time), or none for null.</summary>
            void SetLens(string lens);

            bool Layer(string layer);

            void SetLayer(string layer, bool on);
        }

        readonly IScreen m_Screen;
        bool m_Following;
        string m_AppliedLens;
        string m_PlayersLens;
        readonly Dictionary<string, bool> m_PlayersLayers = new Dictionary<string, bool>();
        readonly HashSet<string> m_AppliedLayers = new HashSet<string>();

        public LensFollower(IScreen screen)
        {
            m_Screen = screen ?? throw new ArgumentNullException(nameof(screen));
        }

        /// <summary>Whether a tool's rule is in force now.</summary>
        public bool Following => m_Following;

        /// <summary>
        /// Called as often as the HUD likes with the rule of the tool in hand (null when none, or the tool has no
        /// rule). Cheap when nothing changes.
        /// </summary>
        public void Tick(LensRule rule)
        {
            if (rule == null)
            {
                if (m_Following) Restore();
                return;
            }

            if (!m_Following)
            {
                m_Following = true;
                m_PlayersLens = m_Screen.Lens;
                m_PlayersLayers.Clear();
                m_AppliedLens = null;
                m_AppliedLayers.Clear();
            }

            // The lens: put up once; if the player picks another meanwhile it is theirs now.
            if (rule.Lens != null && m_AppliedLens != rule.Lens)
            {
                if (m_Screen.CanShow(rule.Lens))
                {
                    m_Screen.SetLens(rule.Lens);
                    m_AppliedLens = rule.Lens;
                }
            }
            else if (rule.Lens == null && m_AppliedLens != null)
            {
                // Moved to a tool that wants no lens: the earlier tool's lens goes, the player's returns.
                RestoreLens();
            }

            // The layers this tool wants on, and those an earlier tool turned on that this one does not.
            foreach (string layer in rule.Layers)
            {
                if (m_AppliedLayers.Contains(layer)) continue;
                if (!m_PlayersLayers.ContainsKey(layer)) m_PlayersLayers[layer] = m_Screen.Layer(layer);
                if (!m_Screen.Layer(layer)) m_Screen.SetLayer(layer, true);
                m_AppliedLayers.Add(layer);
            }

            List<string> stale = null;
            foreach (string layer in m_AppliedLayers)
            {
                if (Array.IndexOf(rule.Layers, layer) < 0) (stale ??= new List<string>()).Add(layer);
            }

            if (stale != null)
            {
                foreach (string layer in stale) RestoreLayer(layer);
            }
        }

        void Restore()
        {
            m_Following = false;
            RestoreLens();
            foreach (string layer in new List<string>(m_AppliedLayers)) RestoreLayer(layer);
            m_PlayersLayers.Clear();
            m_PlayersLens = null;
        }

        void RestoreLens()
        {
            // Only when the lens is still the tool's: one the player chose since is left alone.
            if (m_AppliedLens != null && m_Screen.Lens == m_AppliedLens)
            {
                if (m_PlayersLens == null || m_Screen.CanShow(m_PlayersLens)) m_Screen.SetLens(m_PlayersLens);
            }

            m_AppliedLens = null;
        }

        void RestoreLayer(string layer)
        {
            m_AppliedLayers.Remove(layer);
            if (m_PlayersLayers.TryGetValue(layer, out bool before) && m_Screen.Layer(layer) != before) m_Screen.SetLayer(layer, before);
            m_PlayersLayers.Remove(layer);
        }
    }
}
