using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Territory;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The rulesets neighbour towns take their institutions from (issue #1414,
    /// <see cref="GovernanceSession.InstitutionsOf"/>), read from the running game's packages
    /// the first time one is asked for and kept until the game ends. Only their offices,
    /// elections, approvals, taxes and country are used: the game has one ruleset for
    /// everything else (<see cref="Rules.Current"/>), and the calendar hooks of these never run.
    /// </summary>
    public sealed class NeighbourRules : IDisposable
    {
        sealed class Town
        {
            public byte Number;
            public RulesetPolitics Politics;
            public RulesetFiscalRules Fiscal;
        }

        readonly Dictionary<string, Ruleset> m_Rulesets = new Dictionary<string, Ruleset>(StringComparer.Ordinal);
        readonly List<Town> m_Towns = new List<Town>();
        List<FiscalProfile> m_Profiles;

        /// <summary>
        /// The institutions neighbour <paramref name="number"/> has under ruleset
        /// <paramref name="rulesetId"/>, or null when no package of the game has it, or it cannot
        /// be read (<paramref name="problem"/> says which, in English, for the log).
        /// </summary>
        public TownInstitutions Find(string rulesetId, byte number, in SimClock clock, out string problem)
        {
            problem = null;
            if (!m_Rulesets.TryGetValue(rulesetId, out Ruleset ruleset))
            {
                IReadOnlyList<ModPackage> packages = GameContent.Loaded?.LoadOrder;
                try
                {
                    ruleset = Load(packages, rulesetId, clock);
                }
                catch (Exception e) when (e is ScriptException || e is ModException)
                {
                    problem = e.Message;
                    return null;
                }

                if (ruleset == null)
                {
                    problem = $"ruleset '{rulesetId}' is in no package of this game";
                    return null;
                }

                m_Rulesets[rulesetId] = ruleset;
            }

            m_Profiles ??= EconomyContent.LoadFiscalProfiles(GameContent.Loaded.LoadOrder, clock, new List<string>());   // its errors were reported as the game started
            var town = new Town
            {
                Number = number,
                Politics = new RulesetPolitics(ruleset) { Clock = clock, Municipality = NameOf(number) },
                Fiscal = new RulesetFiscalRules(ruleset, FiscalProfile.For(m_Profiles, ruleset.FullId), clock),
            };
            m_Towns.RemoveAll(t => t.Number == number);
            m_Towns.Add(town);
            return new TownInstitutions(ruleset.FullId, ruleset.Country, ruleset.Governance, town.Fiscal, town.Politics);
        }

        /// <summary>The ruleset with this full id (<c>package/ruleset</c>) among <paramref name="packages"/>, or null. The caller disposes it.</summary>
        public static Ruleset Load(IEnumerable<ModPackage> packages, string rulesetId, in SimClock clock)
        {
            int slash = rulesetId?.IndexOf('/') ?? -1;
            if (slash <= 0 || packages == null)
            {
                return null;
            }

            string packageId = rulesetId.Substring(0, slash);
            ModPackage package = packages.FirstOrDefault(p => p.Id == packageId);
            if (package == null)
            {
                return null;
            }

            foreach (string path in package.Manifest.Rulesets)
            {
                Ruleset r = Ruleset.Load(package, path, clock);
                if (r.FullId == rulesetId)
                {
                    return r;
                }

                r.Dispose();
            }

            return null;
        }

        /// <summary>The scripts of these rulesets read the game's date, and the towns' names. Each tick.</summary>
        public void Follow(in SimClock clock)
        {
            foreach (Town t in m_Towns)
            {
                t.Politics.Clock = clock;
                t.Politics.Municipality = NameOf(t.Number);
                t.Fiscal.SetClock(clock);
            }
        }

        static string NameOf(byte number) => NeighbourSession.Current?.Find(number)?.Name ?? string.Empty;

        public void Dispose()
        {
            foreach (Ruleset r in m_Rulesets.Values) r.Dispose();
            m_Rulesets.Clear();
            m_Towns.Clear();
            m_Profiles = null;
        }
    }
}
