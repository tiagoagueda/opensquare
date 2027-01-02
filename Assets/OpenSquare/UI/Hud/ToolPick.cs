using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Tutorials;
using OpenSquare.Core.Zoning;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// A tool an idea offers to take in hand (#1998, <see cref="NextGoal.Tools"/>):
    /// found in <see cref="HudRegistry"/>, with what locks it now by the
    /// toolbar's own rule.
    /// </summary>
    public sealed class ToolPick
    {
        const string ServicePrefix = "service:";

        readonly HudTool m_Tool;
        readonly HudMenuOption m_Option;

        /// <summary>Its name, translated.</summary>
        public string Name { get; }

        /// <summary>Why it cannot be used now, its name included, translated; null when it can.</summary>
        public string Locked { get; }

        /// <summary>The registry id.</summary>
        public string Id => m_Tool?.Id ?? m_Option.Id;

        ToolPick(HudTool tool)
        {
            m_Tool = tool;
            Name = Translations.T(tool.Name);
            Locked = WhyNot(Name, tool.Feature, tool.Id, null, tool.Refusal?.Invoke());
        }

        ToolPick(HudMenuOption option)
        {
            m_Option = option;
            Name = option.Title();
            string why = option.LockedWhy?.Invoke();
            Locked = why != null ? Hud.LockedBecause(Name, why) : WhyNot(Name, option.Feature, option.Id, option.Permission?.Invoke(), option.Refusal?.Invoke());
        }

        /// <summary>The first tool of <paramref name="wanted"/> that can be used, else the first there is; null when this city has none.</summary>
        public static ToolPick Of(IReadOnlyList<string> wanted)
        {
            ToolPick locked = null;
            foreach (string id in wanted ?? Array.Empty<string>())
            {
                foreach (ToolPick pick in Matching(id))
                {
                    if (pick.Locked == null) return pick;
                    locked ??= pick;
                }
            }

            return locked;
        }

        static IEnumerable<ToolPick> Matching(string wanted)
        {
            if (wanted.StartsWith(ServicePrefix, StringComparison.Ordinal))
            {
                string category = wanted.Substring(ServicePrefix.Length);
                return HudRegistry.Options.Where(o => o.Tab == category && o.Id.StartsWith("services.type.", StringComparison.Ordinal))
                    .OrderBy(o => o.Order).ToList().Select(o => new ToolPick(o));
            }

            return HudRegistry.Tools.Where(t => TutorialHighlight.Matches(wanted, t.Id, z => ZoneCatalog.Find(z)?.Group)).ToList().Select(t => new ToolPick(t));
        }

        /// <summary>Takes it in hand; one in hand already stays there.</summary>
        public void Take()
        {
            if (m_Tool != null)
            {
                if (!m_Tool.IsActive()) m_Tool.Toggle();
            }
            else if (m_Option.IsSelected == null || !m_Option.IsSelected())
            {
                m_Option.Select?.Invoke();
            }
        }

        public Icon Picture()
        {
            string named = m_Tool != null ? m_Tool.LucideIcon : m_Option.LucideIcon;
            return !string.IsNullOrEmpty(named) ? new Icon(named) : new Icon(m_Tool != null ? m_Tool.Icon : m_Option.Icon);
        }

        /// <summary>
        /// Why an entry of the toolbar is greyed (#602, <see cref="HudAvailability"/>), as its
        /// name and the reason, translated; null when it is not. Shared with the tool search.
        /// </summary>
        /// <param name="permission">The permission it needs; null: its tool id's.</param>
        public static string WhyNot(string translatedName, string feature, string toolId, string permission, string refusal = null)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            bool unlocked = string.IsNullOrEmpty(feature) || world == null || !world.IsCreated || RulesStateAccess.IsUnlocked(world.EntityManager, feature);
            permission ??= ToolPermissions.For(toolId);
            return HudAvailability.Of(false, unlocked, refusal, GovernanceSession.LocalMay(permission) || RegionalOffice.LocalMayAsRegion(permission), permission) switch
            {
                HudBlock.None => null,
                HudBlock.Locked => Hud.LockedBecause(translatedName, Scripting.GameAchievements.WhyLocked(world.EntityManager, feature)),
                // TRANSLATORS: A text in the tool search box. {0} is the translated name; {1} is the t
                HudBlock.Refused => Translations.T("{0} ({1})", translatedName, Translations.T(refusal)),
                // TRANSLATORS: A text in the tool search box. {0} is the translated name
                HudBlock.States => Translations.T("{0} (the state's)", translatedName),
                _ => Hud.NotYoursTool(translatedName, toolId),
            };
        }
    }
}
