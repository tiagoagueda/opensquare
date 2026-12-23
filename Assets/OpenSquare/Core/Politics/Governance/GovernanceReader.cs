using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>A governance script is wrong; the message names the place ("offices[3]: 'appointed_by' ...").</summary>
    public sealed class GovernanceException : Exception
    {
        public GovernanceException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// A script's table after it left the interpreter: string keys to
    /// strings, numbers (double), booleans, lists (<see cref="IReadOnlyList{T}"/>
    /// of object) and nested tables. The scripting layer converts Lua tables
    /// to this, so the governance model needs no interpreter and is tested
    /// in plain .NET.
    /// </summary>
    public sealed class DataTable
    {
        readonly IReadOnlyDictionary<string, object> m_Values;

        public string Where { get; }

        public DataTable(IReadOnlyDictionary<string, object> values, string where)
        {
            m_Values = values ?? new Dictionary<string, object>();
            Where = where;
        }

        public IEnumerable<string> Keys => m_Values.Keys.OrderBy(k => k, StringComparer.Ordinal);

        public bool Has(string key) => m_Values.TryGetValue(key, out object v) && v != null;

        public object Raw(string key) => m_Values.TryGetValue(key, out object v) ? v : null;

        public GovernanceException Error(string message) => new GovernanceException($"{Where}: {message}");

        public string String(string key)
        {
            if (!(Raw(key) is string s) || s.Length == 0)
            {
                throw Error($"'{key}' must be a non-empty string");
            }

            return s;
        }

        public string String(string key, string fallback) => Has(key) ? String(key) : fallback;

        public bool Bool(string key, bool fallback)
        {
            object v = Raw(key);
            if (v == null)
            {
                return fallback;
            }

            return v is bool b ? b : throw Error($"'{key}' must be true or false");
        }

        public int Integer(string key, int fallback, int min, int max)
        {
            object v = Raw(key);
            if (v == null)
            {
                return fallback;
            }

            if (!(v is double d) || d != Math.Floor(d) || d < min || d > max)
            {
                throw Error(string.Format(CultureInfo.InvariantCulture, "'{0}' must be a whole number from {1} to {2}", key, min, max));
            }

            return (int)d;
        }

        /// <summary>A list of strings (a single string counts as a list of one), or empty when absent.</summary>
        public List<string> Strings(string key)
        {
            object v = Raw(key);
            switch (v)
            {
                case null:
                    return new List<string>();
                case string single when single.Length > 0:
                    return new List<string> { single };
                case IReadOnlyList<object> list:
                {
                    var result = new List<string>();
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!(list[i] is string s) || s.Length == 0)
                        {
                            throw Error($"{key}[{i + 1}] must be a non-empty string");
                        }

                        result.Add(s);
                    }

                    return result;
                }
                case IReadOnlyDictionary<string, object> empty when empty.Count == 0:
                    return new List<string>();
                default:
                    throw Error($"'{key}' must be a list of strings");
            }
        }

        /// <summary>A list of tables, in order, or empty when absent.</summary>
        public List<DataTable> List(string key)
        {
            object v = Raw(key);
            switch (v)
            {
                case null:
                    return new List<DataTable>();
                case IReadOnlyDictionary<string, object> empty when empty.Count == 0:
                    return new List<DataTable>();
                case IReadOnlyList<object> list:
                {
                    var result = new List<DataTable>();
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (!(list[i] is IReadOnlyDictionary<string, object> t))
                        {
                            throw Error($"{key}[{i + 1}] must be a table");
                        }

                        result.Add(new DataTable(t, $"{Where}: {key}[{i + 1}]"));
                    }

                    return result;
                }
                default:
                    throw Error($"'{key}' must be a list of tables");
            }
        }

        /// <summary>A snake_case word naming an enum member.</summary>
        public T Enum<T>(string key, T fallback) where T : struct
        {
            if (!Has(key))
            {
                return fallback;
            }

            string word = String(key);
            if (word.Any(char.IsDigit) || !System.Enum.TryParse(word.Replace("_", string.Empty), true, out T value))
            {
                string names = string.Join(", ", System.Enum.GetNames(typeof(T)).Select(SnakeCase));
                throw Error($"'{key}' must be one of {names}, not \"{word}\"");
            }

            return value;
        }

        public static string SnakeCase(string pascal)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < pascal.Length; i++)
            {
                if (i > 0 && char.IsUpper(pascal[i]) && !char.IsUpper(pascal[i - 1]))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(pascal[i]));
            }

            return sb.ToString();
        }
    }

    /// <summary>
    /// Reads and checks a governance script's table (format in
    /// docs/GOVERNANCE.md). Every reference (levels, bodies, offices,
    /// permissions) is checked here, so a wrong script fails when the game
    /// loads it, with a message for its author, never in play.
    /// </summary>
    public static class GovernanceReader
    {
        static readonly HashSet<string> s_TopKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "description", "country", "levels", "bodies", "offices", "permissions",
            "player_level", "head_office", "opposition_office", "state_office", "organisations",
        };

        static readonly HashSet<string> s_OfficeKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "icon", "level", "body", "filled_by", "elected_by", "appointed_by", "holder_of", "chosen_from",
            "reports_to", "dismissed_by", "appointment_vote", "dismissal_vote", "head", "playable", "max_holders",
            "permissions", "delegable", "territorial",
        };

        // An organisation's office (issue #1410) has no level, body or territory, and no politics' votes.
        static readonly HashSet<string> s_OrganisationOfficeKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "icon", "filled_by", "appointed_by", "reports_to", "dismissed_by", "playable", "max_holders",
            "permissions", "delegable",
        };

        static readonly HashSet<string> s_OrganisationKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "id", "name", "icon", "kind", "owns", "offices", "capital", "debt_limit",
        };

        static readonly HashSet<string> s_AddedKeys = new HashSet<string>(StringComparer.Ordinal) { "organisations" };

        /// <summary>
        /// A copy of <paramref name="definition"/> with the <c>organisations</c> of <paramref name="added"/> after its
        /// own (issue #1414: a scenario's company), checked as a governance file's are: ids and owner keys may
        /// not be taken already. <paramref name="definition"/>, which other games share, is left as it is.
        /// </summary>
        public static GovernanceDefinition WithOrganisations(GovernanceDefinition definition, DataTable added)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (added == null) throw new ArgumentNullException(nameof(added));
            RejectUnknown(added, s_AddedKeys);
            GovernanceDefinition d = definition.Copy();
            ReadOrganisations(added, d);
            CheckChains(d, added);
            return d;
        }

        /// <summary>Reads a definition. <paramref name="packageId"/> prefixes the id (<c>core.rules/generic</c>).</summary>
        public static GovernanceDefinition Read(DataTable root, string packageId = null)
        {
            RejectUnknown(root, s_TopKeys);
            string id = root.String("id");
            var d = new GovernanceDefinition
            {
                Id = string.IsNullOrEmpty(packageId) ? id : packageId + "/" + id,
                Name = root.String("name", id),
                Description = root.String("description", string.Empty),
                Country = root.String("country", string.Empty),
            };

            d.KnownPermissions = ReadPermissions(root);
            d.Levels = ReadLevels(root);
            d.Bodies = ReadBodies(root, d);
            d.Offices = ReadOffices(root, d);
            ReadOrganisations(root, d);

            d.PlayerLevel = root.String("player_level", d.Levels.FirstOrDefault(l => l.Kind == LevelKind.Municipality)?.Id);
            if (d.PlayerLevel == null || d.Level(d.PlayerLevel) == null)
            {
                throw root.Error("'player_level' must name a level (or one level must be a municipality)");
            }

            d.HeadOffice = root.String("head_office", d.Offices.FirstOrDefault(o => o.Head && o.Level == d.PlayerLevel)?.Id);
            OfficeDefinition head = d.HeadOffice == null ? null : d.Office(d.HeadOffice);
            if (head == null)
            {
                throw root.Error("the player's level needs a head office: set 'head = true' on one office of that level, or 'head_office'");
            }

            if (head.Level != d.PlayerLevel || head.Filling != OfficeFilling.Election || head.Playable != Playability.Yes)
            {
                throw root.Error($"head office '{head.Id}' must be on the player's level, filled by election and playable");
            }

            d.OppositionOffice = root.String("opposition_office", null);
            if (d.OppositionOffice != null)
            {
                OfficeDefinition o = d.Office(d.OppositionOffice) ?? throw root.Error($"'opposition_office' names no office: '{d.OppositionOffice}'");
                if (o.Filling != OfficeFilling.Election || o.Playable != Playability.Yes)
                {
                    throw root.Error($"opposition office '{o.Id}' must be filled by election and playable");
                }
            }

            d.StateOffice = root.String("state_office",
                d.Offices.FirstOrDefault(o => o.Head && d.Level(o.Level).Kind == LevelKind.State)?.Id);
            if (d.StateOffice != null && d.Office(d.StateOffice) == null)
            {
                throw root.Error($"'state_office' names no office: '{d.StateOffice}'");
            }

            CheckChains(d, root);
            return d;
        }

        static IReadOnlyList<string> ReadPermissions(DataTable root)
        {
            var known = new SortedSet<string>(Permissions.Builtin, StringComparer.Ordinal);
            foreach (DataTable p in root.List("permissions"))
            {
                string id = p.String("id");
                if (!Permissions.IsWellFormed(id) || id.Contains("*"))
                {
                    throw p.Error($"permission '{id}' must be dotted snake_case words (\"harbour.build\")");
                }

                if (!known.Add(id))
                {
                    throw p.Error($"permission '{id}' already exists");
                }
            }

            return known.ToList();
        }

        static List<GovernmentTier> ReadLevels(DataTable root)
        {
            var levels = new List<GovernmentTier>();
            foreach (DataTable t in root.List("levels"))
            {
                levels.Add(new GovernmentTier
                {
                    Id = t.String("id"),
                    Name = t.String("name", t.String("id")),
                    Kind = t.Enum("kind", LevelKind.Municipality),
                    Parent = t.String("parent", null),
                });
            }

            if (levels.Count == 0)
            {
                throw root.Error("'levels' must list at least one level");
            }

            RejectDuplicates(levels.Select(l => l.Id), "level", root);
            foreach (GovernmentTier l in levels.Where(l => l.Parent != null))
            {
                if (levels.All(o => o.Id != l.Parent))
                {
                    throw root.Error($"level '{l.Id}': parent '{l.Parent}' is not a level");
                }
            }

            // Every chain of parents must end at the top.
            foreach (GovernmentTier l in levels)
            {
                var seen = new HashSet<string>();
                for (GovernmentTier at = l; at != null; at = levels.FirstOrDefault(o => o.Id == at.Parent))
                {
                    if (!seen.Add(at.Id))
                    {
                        throw root.Error($"level '{l.Id}': its parents go round in a circle");
                    }
                }
            }

            return levels;
        }

        static List<GovernmentBody> ReadBodies(DataTable root, GovernanceDefinition d)
        {
            var bodies = new List<GovernmentBody>();
            foreach (DataTable b in root.List("bodies"))
            {
                var body = new GovernmentBody
                {
                    Id = b.String("id"),
                    Name = b.String("name", b.String("id")),
                    Level = b.String("level"),
                    Elections = b.String("elections", null),
                };
                if (d.Level(body.Level) == null)
                {
                    throw b.Error($"'level' names no level: '{body.Level}'");
                }

                bodies.Add(body);
            }

            RejectDuplicates(bodies.Select(b => b.Id), "body", root);
            return bodies;
        }

        static List<OfficeDefinition> ReadOffices(DataTable root, GovernanceDefinition d)
        {
            var offices = new List<OfficeDefinition>();
            foreach (DataTable t in root.List("offices"))
            {
                offices.Add(ReadOffice(t, d, null));
            }

            if (offices.Count == 0)
            {
                throw root.Error("'offices' must list at least one office");
            }

            RejectDuplicates(offices.Select(o => o.Id), "office", root);
            for (int i = 0; i < offices.Count; i++)
            {
                CheckOffice(offices[i], $"{root.Where}: offices[{i + 1}] ('{offices[i].Id}')", d, offices);
            }

            return offices;
        }

        // One office's table: of the government (organisation null) or of an organisation (issue #1410), which has no level.
        static OfficeDefinition ReadOffice(DataTable t, GovernanceDefinition d, OrganisationDefinition organisation)
        {
            RejectUnknown(t, organisation == null ? s_OfficeKeys : s_OrganisationOfficeKeys);
            var o = new OfficeDefinition
            {
                Id = t.String("id"),
                Name = t.String("name", t.String("id")),
                Icon = t.String("icon", organisation == null ? "user" : "briefcase"),
                Level = organisation == null ? t.String("level") : null,
                Body = t.String("body", null),
                ElectedBy = t.String("elected_by", null),
                AppointedBy = t.String("appointed_by", null),
                HolderOf = t.String("holder_of", null),
                ChosenFrom = t.String("chosen_from", null),
                AppointmentVote = t.Bool("appointment_vote", false),
                DismissalVote = t.Bool("dismissal_vote", false),
                Head = t.Bool("head", false),
                MaxHolders = t.Integer("max_holders", 1, 1, 1000),
                Grants = t.Strings("permissions"),
                Delegable = t.Strings("delegable"),
                Organisation = organisation?.Id,
            };

            if (organisation == null)
            {
                if (d.Level(o.Level) == null)
                {
                    throw t.Error($"'level' names no level: '{o.Level}'");
                }

                o.Territorial = t.Bool("territorial", d.Level(o.Level).Kind == LevelKind.SubMunicipal);
            }

            o.Filling = t.Has("filled_by") ? t.Enum("filled_by", OfficeFilling.Election)
                : o.AppointedBy != null ? OfficeFilling.Appointment
                : o.HolderOf != null ? OfficeFilling.ExOfficio
                : OfficeFilling.Election;
            if (organisation != null && o.Filling == OfficeFilling.ExOfficio)
            {
                throw t.Error("an organisation's office is filled by election (its owners' choice) or appointment, not ex officio");
            }

            object playable = t.Raw("playable");
            o.Playable = playable switch
            {
                null => Playability.No,
                bool b => b ? Playability.Yes : Playability.No,
                "god_mode" => Playability.GodMode,
                _ => throw t.Error("'playable' must be true, false or \"god_mode\""),
            };

            o.ReportsTo = t.String("reports_to", o.AppointedBy);
            o.DismissedBy = t.Has("dismissed_by") ? t.Strings("dismissed_by")
                : o.Filling == OfficeFilling.Appointment ? new List<string> { o.AppointedBy } : new List<string>();

            foreach (string g in o.Grants.Concat(o.Delegable))
            {
                if (!Permissions.IsWellFormed(g))
                {
                    throw t.Error($"permission '{g}' is not well formed (\"roads.build\", \"finance.*\" or \"*\")");
                }

                if (!d.KnownPermissions.Any(p => Permissions.Covers(g, p)))
                {
                    throw t.Error($"permission '{g}' matches nothing the game or this script knows");
                }
            }

            return o;
        }

        // The references of one office; `offices` are those it may name (an organisation's: its own and the government's).
        static void CheckOffice(OfficeDefinition o, string where, GovernanceDefinition d, IReadOnlyList<OfficeDefinition> offices)
        {
            void Office(string what, string id)
            {
                if (id != null && offices.All(x => x.Id != id))
                {
                    throw new GovernanceException(o.Organisation == null || d.Offices.All(x => x.Id != id)
                        ? $"{where}: '{what}' names no office: '{id}'"
                        : $"{where}: '{what}' names another organisation's office: '{id}'");
                }
            }

            void Body(string what, string id)
            {
                if (id != null && d.Body(id) == null)
                {
                    throw new GovernanceException($"{where}: '{what}' names no body: '{id}'");
                }
            }

            Body("body", o.Body);
            Body("elected_by", o.ElectedBy);
            Body("chosen_from", o.ChosenFrom);
            Office("appointed_by", o.AppointedBy);
            Office("holder_of", o.HolderOf);
            Office("reports_to", o.ReportsTo);
            foreach (string by in o.DismissedBy)
            {
                Office("dismissed_by", by);
            }

            switch (o.Filling)
            {
                case OfficeFilling.Appointment when o.AppointedBy == null:
                    throw new GovernanceException($"{where}: an appointed office needs 'appointed_by'");
                case OfficeFilling.ExOfficio when o.HolderOf == null:
                    throw new GovernanceException($"{where}: an ex officio office needs 'holder_of'");
                case OfficeFilling.ExOfficio when o.Delegated:
                    throw new GovernanceException($"{where}: an ex officio office cannot take 'delegable' permissions");
            }

            if (o.Filling != OfficeFilling.Appointment && o.Delegated)
            {
                throw new GovernanceException($"{where}: only an appointed office can take 'delegable' permissions");
            }

            if (o.Head && o.MaxHolders != 1)
            {
                throw new GovernanceException($"{where}: a head office has one holder");
            }
        }

        /// <summary>
        /// The <c>organisations</c> (issue #1410): companies beside the
        /// government, each with what it owns (owner patterns, <see cref="Owners"/>;
        /// no key may be two organisations') and its offices, whose ids are
        /// unique across the whole file and which name offices of their own
        /// organisation or of the government (a municipal company's head,
        /// appointed by the mayor), never another organisation's. Their offices
        /// are added after the government's.
        /// </summary>
        static void ReadOrganisations(DataTable root, GovernanceDefinition d)
        {
            var organisations = new List<OrganisationDefinition>(d.Organisations); // none but with WithOrganisations
            var offices = new List<OfficeDefinition>(d.Offices);
            var where = new List<(OfficeDefinition office, string where, List<OfficeDefinition> own)>();
            List<DataTable> tables = root.List("organisations");
            for (int i = 0; i < tables.Count; i++)
            {
                DataTable t = tables[i];
                RejectUnknown(t, s_OrganisationKeys);
                var org = new OrganisationDefinition
                {
                    Id = t.String("id"),
                    Name = t.String("name", t.String("id")),
                    Icon = t.String("icon", "building-2"),
                    Kind = t.Enum("kind", OrganisationKind.Company),
                    Owns = t.Strings("owns"),
                    // Its books' starting cash (issue #1411), whole money units.
                    CapitalCents = t.Integer("capital", (int)(OrganisationDefinition.DefaultCapitalCents / 100), 0, int.MaxValue) * 100L,
                };
                // How deep its overdraft may go before it is insolvent at once (issue #1411), whole money units: its capital when unnamed.
                org.DebtLimitCents = t.Integer("debt_limit", (int)(org.CapitalCents / 100), 0, int.MaxValue) * 100L;

                foreach (string pattern in org.Owns)
                {
                    if (!Owners.IsWellFormed(pattern))
                    {
                        throw t.Error($"'owns': '{pattern}' must be a kind of owner ({string.Join(", ", Owners.Kinds)}), a colon and an id or *");
                    }

                    foreach (OrganisationDefinition other in organisations)
                    {
                        string clash = other.Owns.FirstOrDefault(p => Owners.Overlap(p, pattern));
                        if (clash != null)
                        {
                            throw t.Error($"'owns': '{pattern}' is already organisation '{other.Id}''s ('{clash}')");
                        }
                    }
                }

                var own = new List<OfficeDefinition>();
                List<DataTable> officeTables = t.List("offices");
                if (officeTables.Count == 0)
                {
                    throw t.Error("an organisation needs at least one office in 'offices'");
                }

                for (int k = 0; k < officeTables.Count; k++)
                {
                    OfficeDefinition o = ReadOffice(officeTables[k], d, org);
                    own.Add(o);
                    offices.Add(o);
                    where.Add((o, $"{root.Where}: organisations[{i + 1}] ('{org.Id}'): offices[{k + 1}] ('{o.Id}')", own));
                }

                organisations.Add(org);
            }

            RejectDuplicates(organisations.Select(o => o.Id), "organisation", root);
            RejectDuplicates(offices.Select(o => o.Id), "office", root);
            d.Organisations = organisations;
            d.Offices = offices;
            List<OfficeDefinition> government = offices.Where(o => o.Organisation == null).ToList();
            foreach ((OfficeDefinition office, string at, List<OfficeDefinition> own) in where)
            {
                CheckOffice(office, at, d, own.Concat(government).ToList());
            }
        }

        static void CheckChains(GovernanceDefinition d, DataTable root)
        {
            foreach (OfficeDefinition o in d.Offices)
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                for (OfficeDefinition at = o; at != null; at = at.ReportsTo == null ? null : d.Office(at.ReportsTo))
                {
                    if (!seen.Add(at.Id))
                    {
                        throw root.Error($"office '{o.Id}': 'reports_to' goes round in a circle");
                    }
                }

                seen.Clear();
                for (OfficeDefinition at = o; at != null && at.Filling != OfficeFilling.Election; at = d.Office(at.AppointedBy ?? at.HolderOf))
                {
                    if (!seen.Add(at.Id))
                    {
                        throw root.Error($"office '{o.Id}': appointments go round in a circle, so nobody can ever fill it");
                    }
                }
            }
        }

        static void RejectDuplicates(IEnumerable<string> ids, string what, DataTable at)
        {
            string dup = ids.GroupBy(i => i).FirstOrDefault(g => g.Count() > 1)?.Key;
            if (dup != null)
            {
                throw at.Error($"{what} '{dup}' is defined twice");
            }
        }

        static void RejectUnknown(DataTable t, HashSet<string> known)
        {
            foreach (string k in t.Keys)
            {
                if (!known.Contains(k))
                {
                    throw t.Error($"unknown key '{k}' (expected one of {string.Join(", ", known.OrderBy(x => x, StringComparer.Ordinal))})");
                }
            }
        }
    }
}
