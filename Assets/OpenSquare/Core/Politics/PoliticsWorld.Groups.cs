using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Politics
{
    // Interest groups (issue #756): neighbourhood associations, the business
    // association and the environmental group. Who belongs to which is worked
    // out each day from the households (a hash of the household against a chance
    // its traits give), so it is not saved; what a group remembers (its mood,
    // its demands, whom it endorses) is. Everything here runs inside StepDay,
    // where the households are fresh, except ReportBuilt's note of a build.
    public sealed partial class PoliticsWorld
    {
        /// <summary>Electors an area needs for a neighbourhood association to form; it lives on until half are left.</summary>
        public const int MinAssociationElectors = 50;

        /// <summary>Members the town's business association and environmental group need to form (half to live on).</summary>
        public const int MinGroupMembers = 20;

        /// <summary>The most neighbourhood associations at once: the areas with the most electors.</summary>
        public const int MaxAssociations = 250;

        /// <summary>The most a group asks for at once.</summary>
        public const int MaxGroupDemands = 3;

        /// <summary>The most a household's groups move its approval of the mayor, in basis points.</summary>
        public const int GroupApprovalBp = 1_000;

        /// <summary>How far a group's side on a proposal moves its members' stance (which counts from <see cref="StanceThreshold"/>).</summary>
        public const int GroupStanceShift = 1_000;

        /// <summary>A stance beyond this either way counts as for or against; between, the household is undecided.</summary>
        public const int StanceThreshold = 1_500;

        /// <summary>What a group's endorsement is worth to its members at the election, in the points of <see cref="Electorate.Utility"/>: about a kept promise.</summary>
        public const int GroupEndorsement = 50;

        /// <summary>Neighbourhood associations big enough to make the news: the largest few.</summary>
        const int NewsworthyAssociations = 3;

        /// <summary>Months a demand waits before the group resents it.</summary>
        const int DemandPatienceDays = 180;

        readonly List<InterestGroup> m_Groups = new List<InterestGroup>();
        readonly Dictionary<int, InterestGroup> m_GroupById = new Dictionary<int, InterestGroup>();
        long[] m_Stances = Array.Empty<long>();

        /// <summary>The town's interest groups: the business association, the environmental group, then the neighbourhood associations by area.</summary>
        public IReadOnlyList<InterestGroup> Groups => m_Groups;

        public InterestGroup Group(int id) => m_GroupById.TryGetValue(id, out InterestGroup g) ? g : null;

        // ------------------------------------------------------------------ the day

        /// <summary>The groups' day, once the households are read: who belongs, what was decided since <paramref name="previousDay"/>, and each month their mood.</summary>
        void StepGroups(long previousDay, bool firstOfMonth)
        {
            if (m_Groups.Count == 0 || firstOfMonth) FormGroups();
            AssignMembers();
            foreach (InterestGroup g in m_Groups)
            {
                if (g.Demands.Count == 0) SetDemands(g);
            }

            JudgeDecisions(previousDay);
            if (firstOfMonth) MonthlyMood();
        }

        int AreaOf(in VoterHousehold v) => GroupAreas.Of(v.Home, m_Services.Areas?.DistrictAt(v.Home) ?? 0);

        /// <summary>Forms associations where enough electors live, and lets those left with too few go; the town's two groups likewise, by their members.</summary>
        void FormGroups()
        {
            var areas = new SortedDictionary<int, (long electors, long x, long z)>();
            long business = 0, environment = 0;
            long income = MeanIncome();
            foreach ((VoterHousehold v, HouseholdOpinion o) in Households())
            {
                int e = v.Electors;
                if (InBusiness(v, income)) business += e;
                if (InEnvironment(v, o)) environment += e;
                int area = AreaOf(v);
                areas.TryGetValue(area, out (long electors, long x, long z) a);
                areas[area] = (a.electors + e, a.x + (long)v.Home.X * e, a.z + (long)v.Home.Z * e);
            }

            var before = new List<InterestGroup>(m_Groups);
            m_Groups.Clear();
            Keep(InterestGroup.BusinessId, InterestGroupKind.Business, business);
            Keep(InterestGroup.EnvironmentId, InterestGroupKind.Environment, environment);

            IEnumerable<int> standing = areas.Where(a => a.Value.electors >= (Group(a.Key) != null ? MinAssociationElectors / 2 : MinAssociationElectors))
                .OrderByDescending(a => a.Value.electors).ThenBy(a => a.Key).Take(MaxAssociations).Select(a => a.Key).OrderBy(a => a);
            foreach (int area in standing.ToList())
            {
                (long electors, long x, long z) = areas[area];
                var centre = new MapPoint((int)(x / electors), (int)(z / electors));
                InterestGroup g = Group(area);
                if (g == null)
                {
                    g = new InterestGroup { Id = area, Kind = InterestGroupKind.Neighbourhood };
                    // Redrawing the districts does not wipe the slate: the new association remembers what the one there before it felt.
                    InterestGroup heir = before.Where(b => b.Kind == InterestGroupKind.Neighbourhood && b.Centre.DistanceTo(centre) < GroupAreas.CellM * 3 / 2)
                        .OrderBy(b => b.Centre.DistanceTo(centre)).ThenBy(b => b.Id).FirstOrDefault();
                    if (heir != null) g.MoodBp = heir.MoodBp;
                }

                g.Centre = centre;
                m_Groups.Add(g);
            }

            m_GroupById.Clear();
            foreach (InterestGroup g in m_Groups) m_GroupById[g.Id] = g;
            NamePlaces();

            void Keep(int id, InterestGroupKind kind, long members)
            {
                InterestGroup g = Group(id);
                if (members < (g != null ? MinGroupMembers / 2 : MinGroupMembers)) return;
                m_Groups.Add(g ?? new InterestGroup { Id = id, Kind = kind });
            }
        }

        /// <summary>Names the associations: a district's by its name today, an automatic neighbourhood's once, by its main street.</summary>
        void NamePlaces()
        {
            IPoliticalAreas places = m_Services.Areas;
            if (places == null) return;
            var nameless = new List<InterestGroup>();
            foreach (InterestGroup g in m_Groups)
            {
                if (g.Kind != InterestGroupKind.Neighbourhood) continue;
                if (g.District != 0) g.Place = places.DistrictName(g.District) ?? string.Empty;
                else if (string.IsNullOrEmpty(g.Place)) nameless.Add(g);
            }

            if (nameless.Count == 0) return;
            var names = new string[nameless.Count];
            places.MainStreets(nameless.ConvertAll(g => g.Centre), GroupAreas.CellM / 2, names);
            for (int i = 0; i < names.Length; i++) nameless[i].Place = names[i] ?? string.Empty;
        }

        /// <summary>The households with electors, with their opinions.</summary>
        IEnumerable<(VoterHousehold, HouseholdOpinion)> Households()
        {
            for (int i = 0; i < Electorate.Voters.Count; i++)
            {
                if (Electorate.Voters[i].Electors > 0) yield return (Electorate.Voters[i], Electorate.Opinions[i]);
            }
        }

        long MeanIncome()
        {
            long sum = 0;
            foreach (VoterHousehold v in Electorate.Voters) sum += Math.Max(0, v.MonthlyIncomeCents);
            return sum / Math.Max(1, Electorate.Voters.Count);
        }

        bool Joins(int household, int group, int chanceBp) =>
            chanceBp > 0 && PoliticsRandom.Bp(PoliticsRandom.Hash(m_Seed, 0x6409, household, group)) < chanceBp;

        /// <summary>Homeowners join their neighbourhood's association more often than tenants, and the old more often than the young.</summary>
        bool InAssociation(in VoterHousehold v) => Joins(v.Id, 0, (v.OwnsHome ? 4_500 : 2_000) + (v.AgeYears >= 45 ? 1_000 : 0));

        /// <summary>Owners and managers, as far as households show them: well above the town's own mean income (whatever its country's), and not the young.</summary>
        bool InBusiness(in VoterHousehold v, long meanIncome)
        {
            if (meanIncome <= 0) return false;
            long share = Math.Max(0, v.MonthlyIncomeCents) * 10_000 / meanIncome;
            int chance = (int)PMath.Clamp((share - 11_000) / 2, 0, 5_000);
            return Joins(v.Id, InterestGroup.BusinessId, v.AgeYears < 30 ? chance / 2 : chance);
        }

        /// <summary>Green views first, then education.</summary>
        bool InEnvironment(in VoterHousehold v, HouseholdOpinion o) =>
            o.Ideology.Environment > 10 && Joins(v.Id, InterestGroup.EnvironmentId, o.Ideology.Environment * 50 + v.Education * 400);

        /// <summary>Who belongs to which group today, and what each group's members feel and stand for on average.</summary>
        void AssignMembers()
        {
            foreach (InterestGroup g in m_Groups)
            {
                g.Members = 0;
                Array.Clear(g.Sums, 0, g.Sums.Length);
            }

            InterestGroup business = Group(InterestGroup.BusinessId), environment = Group(InterestGroup.EnvironmentId);
            long income = MeanIncome();
            for (int i = 0; i < Electorate.Voters.Count; i++)
            {
                VoterHousehold v = Electorate.Voters[i];
                HouseholdOpinion o = Electorate.Opinions[i];
                o.Association = v.Electors > 0 && InAssociation(v) ? Group(AreaOf(v)) : null;
                o.Business = v.Electors > 0 && business != null && InBusiness(v, income) ? business : null;
                o.Environment = v.Electors > 0 && environment != null && InEnvironment(v, o) ? environment : null;
                Add(o.Association, o, v.Electors);
                Add(o.Business, o, v.Electors);
                Add(o.Environment, o, v.Electors);
            }

            foreach (InterestGroup g in m_Groups)
            {
                long n = Math.Max(1, g.Members);
                for (int t = 0; t < Topics.Count; t++) g.Satisfaction[t] = g.Members == 0 ? 5_000 : (int)(g.Sums[t] / n);
                int Mean(Axis a) => (int)(g.Sums[Topics.Count + (int)a] / n);
                g.Ideology = new Ideology(Mean(Axis.Economy), Mean(Axis.Environment), Mean(Axis.Growth), Mean(Axis.Social));
            }

            void Add(InterestGroup g, HouseholdOpinion o, int electors)
            {
                if (g == null) return;
                g.Members += electors;
                for (int t = 0; t < Topics.Count; t++) g.Sums[t] += (long)o.Satisfaction[t] * electors;
                for (int a = 0; a < Ideology.AxisCount; a++) g.Sums[Topics.Count + a] += (long)o.Ideology[(Axis)a] * electors;
            }
        }

        // ------------------------------------------------------------------ demands

        static PromiseSpec Catalogue(PromiseKind kind, string target, Topic topic) =>
            PromiseCatalog.General.First(s => s.Kind == kind && s.Target == target && s.Topic == topic);

        static PromiseSpec Improve(Topic topic) => Catalogue(PromiseKind.Improve, null, topic);

        static readonly Topic[] s_NeighbourhoodTopics = { Topic.Noise, Topic.Safety, Topic.Pollution, Topic.Services, Topic.Commute, Topic.Housing };

        /// <summary>What a group asks of the mayor for the term, by how its members live now. One place is left for a project to stop.</summary>
        void SetDemands(InterestGroup g)
        {
            g.Demands.Clear();
            if (g.Members == 0) return;
            switch (g.Kind)
            {
                case InterestGroupKind.Neighbourhood:
                    // Its members' two worst worries; a contented neighbourhood still asks for one thing.
                    List<Topic> worst = s_NeighbourhoodTopics.OrderBy(t => g.Satisfaction[(int)t]).ThenBy(t => (int)t).Take(2).ToList();
                    for (int k = 0; k < worst.Count; k++)
                    {
                        if (k > 0 && g.Satisfaction[(int)worst[k]] >= 6_000) break;
                        Ask(g, worst[k] != Topic.Services ? Improve(worst[k])
                            : Catalogue(PromiseKind.Build, Draw(0x6410, g.Id + Day, 0, 2) == 0 ? PromiseTags.Park : PromiseTags.School, Topic.Services));
                    }

                    break;
                case InterestGroupKind.Business:
                    if (HeaviestTax() is TaxView tax)
                    {
                        PromiseKind kind = m_Services.City.TaxRateBp(tax.Id) > tax.DefaultRateBp ? PromiseKind.CutTax : PromiseKind.FreezeTax;
                        Ask(g, PromiseCatalog.Options(m_Rules).First(s => s.Kind == kind && s.Target == tax.Id));
                    }

                    if (m_Services.City.UnemploymentRateBp >= 500) Ask(g, Catalogue(PromiseKind.MoreJobs, null, Topic.Jobs));
                    if (g.Demands.Count < 2) Ask(g, g.Satisfaction[(int)Topic.Commute] < 6_000 ? Improve(Topic.Commute) : Catalogue(PromiseKind.Build, PromiseTags.Road, Topic.Commute));
                    break;
                default:
                    bool dirty = g.Satisfaction[(int)Topic.Pollution] < 8_000;
                    if (dirty) Ask(g, Improve(Topic.Pollution));
                    bool park = Draw(0x6410, g.Id + Day, 0, 2) == 0;
                    if (!dirty || park) Ask(g, Catalogue(PromiseKind.Build, PromiseTags.Park, Topic.Services));
                    if (!dirty || !park) Ask(g, Catalogue(PromiseKind.Build, PromiseTags.Transit, Topic.Commute));
                    break;
            }
        }

        void Ask(InterestGroup g, PromiseSpec spec) =>
            g.Demands.Add(new GroupDemand { Spec = spec, SinceDay = Day, Baseline = MeasureFor(g, spec) });

        /// <summary>The tax businesses feel most: the ruleset's tax on business profits where the town sets one, else the one nearest its legal maximum.</summary>
        TaxView? HeaviestTax()
        {
            TaxView? best = null;
            long bestShare = -1;
            foreach (TaxView tax in m_Rules.MunicipalTaxes)
            {
                if (tax.Id == "business_profit") return tax;
                long share = (long)m_Services.City.TaxRateBp(tax.Id) * 10_000 / Math.Max(1, tax.MaxRateBp);
                if (share > bestShare)
                {
                    bestShare = share;
                    best = tax;
                }
            }

            return best;
        }

        /// <summary>A demand's measure: as a promise's, but "improve" is for the group's own members.</summary>
        long MeasureFor(InterestGroup g, PromiseSpec spec) => spec.Kind == PromiseKind.Improve ? g.Satisfaction[(int)spec.Topic] : Measure(spec);

        /// <summary>How a demand stands: by the measures the same promise is judged by, over the group's own members where it is about their lives. Reads only.</summary>
        public PromiseProgress ProgressOf(InterestGroup g, GroupDemand d)
        {
            switch (d.Spec.Kind)
            {
                case PromiseKind.Build:
                    // TRANSLATORS: A text in the politics world. Short text: keep the translation short too
                    return new PromiseProgress(d.Built ? 10_000 : 0, d.Built, false, d.Built ? Translations.T("Built") : Translations.T("Not built yet"));
                case PromiseKind.Improve:
                    int now = g.Satisfaction[(int)d.Spec.Topic], goal = DemandGoal(d);
                    return new PromiseProgress((int)(Math.Max(0, now - d.Baseline) * 10_000 / Math.Max(1, goal - d.Baseline)), now >= goal, false,
                        // TRANSLATORS: A text in the politics world. {0} is the share percent; {1} is the share percent
                        Translations.T("Satisfaction {0}, aiming for {1}", MunicipalBudget.SharePercent(now), MunicipalBudget.SharePercent(goal)));
                default:
                    return ProgressOf(new Promise { PartyId = MayorPartyId, Spec = d.Spec, Baseline = d.Baseline, MadeDay = d.SinceDay, DueDay = NextElectionDay });
            }
        }

        /// <summary>The satisfaction an "improve" demand asks for.</summary>
        static int DemandGoal(GroupDemand d) => (int)Math.Min(10_000, d.Baseline + ImproveTargetBp);

        /// <summary>A build a demand may be about: an association counts it in its own neighbourhood only (where the builder says where).</summary>
        void NoteBuiltForGroups(string tag, MapPoint? where)
        {
            int area = where.HasValue ? GroupAreas.Of(where.Value, m_Services.Areas?.DistrictAt(where.Value) ?? 0) : 0;
            foreach (InterestGroup g in m_Groups)
            {
                if (g.Kind == InterestGroupKind.Neighbourhood && where.HasValue && g.Id != area) continue;
                foreach (GroupDemand d in g.Demands)
                {
                    if (d.Spec.Kind == PromiseKind.Build && d.Spec.Target == tag) d.Built = true;
                }
            }
        }

        // ------------------------------------------------------------------ mood

        /// <summary>Each month a group warms to the mayor for what it asked and got, cools for what it still waits for, and otherwise forgets a little.</summary>
        void MonthlyMood()
        {
            foreach (InterestGroup g in m_Groups)
            {
                int change = (5_000 - g.MoodBp) / 20;
                foreach (GroupDemand d in g.Demands)
                {
                    if (d.SinceDay == Day) continue; // asked only today
                    PromiseProgress p = ProgressOf(g, d);
                    if (p.Holding) change += p.Met ? 50 : -250; // a tax held is taken for granted; one raised is not
                    else if (p.Met) change += 150;
                    else if (Day - d.SinceDay >= DemandPatienceDays) change -= 60;
                }

                ShiftMood(g, change);
            }
        }

        void ShiftMood(InterestGroup g, int change)
        {
            int before = g.MoodBp;
            g.MoodBp = PMath.Clamp(before + change, 0, 10_000);
            bool lost = before >= 3_000 && g.MoodBp < 3_000, won = before <= 7_000 && g.MoodBp > 7_000;
            if ((!lost && !won) || !Newsworthy(g)) return;
            if (lost)
            {
                // TRANSLATORS: A headline in the politics news. {0} is an interest group ("Residents of Alfama")
                PublishGroup(g, "{0}: patience with the mayor has run out", MayorPartyId, -800);
            }
            else
            {
                // TRANSLATORS: A headline in the politics news. {0} is an interest group ("Residents of Alfama")
                PublishGroup(g, "{0}: praise for the mayor", MayorPartyId, 800);
            }
        }

        /// <summary>The town's two groups and its largest few associations make the news; the rest are heard by their members.</summary>
        bool Newsworthy(InterestGroup g) => g.Kind != InterestGroupKind.Neighbourhood
            || m_Groups.Count(x => x.Kind == InterestGroupKind.Neighbourhood && (x.Members > g.Members || (x.Members == g.Members && x.Id < g.Id))) < NewsworthyAssociations;

        void PublishGroup(InterestGroup g, [Localised] string headline, int partyId, int sentiment, params object[] more)
        {
            var args = new List<object> { g.Name };
            args.AddRange(more);
            Publish(NewsKind.Group, headline, partyId, sentiment, 1, decayDays: 45,
                location: g.Kind == InterestGroupKind.Neighbourhood ? g.Centre : (MapPoint?)null,
                radius: g.Kind == InterestGroupKind.Neighbourhood ? GroupAreas.CellM : 0, args: args.ToArray());
        }

        /// <summary>
        /// What was decided since the last day, as the groups see it: a project a
        /// group asked to stop, then every proposal that was put to the town and
        /// they took a side on. Worked out from the proposals, so nothing more is saved.
        /// </summary>
        void JudgeDecisions(long previousDay)
        {
            foreach (InterestGroup g in m_Groups)
            {
                for (int k = g.Demands.Count - 1; k >= 0; k--)
                {
                    if (g.Demands[k].Spec.Kind != PromiseKind.BlockProject) continue;
                    Proposal p = Blocked(g.Demands[k].Spec);
                    if (p != null && p.IsOpen) continue;
                    g.Demands.RemoveAt(k);
                    // Its own proposal that fell is no favour of the mayor's; one withdrawn or beaten is.
                    if (p != null) ShiftMood(g, p.Stage == ProposalStage.Enacted ? -900 : 500);
                }
            }

            foreach (Proposal p in m_Proposals)
            {
                if (p.IsOpen || p.SettledDay < previousDay || p.SettledDay >= Day || (!p.Contested && p.Vote == null) || p.Kind == Decisions.NoConfidence) continue;
                TakeSides(p);
                bool mayors = p.SponsorParty < 0 || p.SponsorParty == MayorPartyId;
                foreach (InterestGroup g in m_Groups)
                {
                    int side = p.SideOf(g);
                    if (side == 0) continue;
                    if (p.Stage == ProposalStage.Enacted) ShiftMood(g, mayors ? side * 300 : 0);
                    else if (p.Stage == ProposalStage.Withdrawn) ShiftMood(g, mayors ? -side * 200 : 0);
                }
            }
        }

        /// <summary>The project a "stop it" promise or demand is about, or null when politics no longer keeps it.</summary>
        Proposal Blocked(PromiseSpec spec) => int.TryParse(spec.Target, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int id) ? Proposal(id) : null;

        /// <summary>A new term: the groups ask afresh, and a new mayor is met with most of what the last one earned forgotten.</summary>
        void GroupsNewTerm(bool newMayor)
        {
            foreach (InterestGroup g in m_Groups)
            {
                g.EndorsedParty = -1;
                if (newMayor) g.MoodBp = 5_000 + (g.MoodBp - 5_000) / 4;
                List<GroupDemand> stop = g.Demands.Where(d => d.Spec.Kind == PromiseKind.BlockProject).ToList();
                SetDemands(g);
                g.Demands.AddRange(stop.Take(MaxGroupDemands - g.Demands.Count));
            }
        }

        // ------------------------------------------------------------------ sides on proposals

        /// <summary>
        /// Reads every household's own stance on a proposal, and from its
        /// members' (and what it stands for) the side each group takes:
        /// 1 for, -1 against, 0 none. The stances stay in <see cref="m_Stances"/>,
        /// before the groups move them. A neighbourhood association speaks only on
        /// what touches its streets.
        /// </summary>
        void TakeSides(Proposal p)
        {
            IReadOnlyList<VoterHousehold> voters = Electorate.Voters;
            IReadOnlyList<HouseholdOpinion> opinions = Electorate.Opinions;
            if (m_Stances.Length < voters.Count) m_Stances = new long[voters.Count];
            foreach (InterestGroup g in m_Groups)
            {
                g.StanceSum = g.NearElectors = 0;
                g.Counted = false;
            }

            for (int i = 0; i < voters.Count; i++)
            {
                VoterHousehold v = voters[i];
                HouseholdOpinion o = opinions[i];
                StanceParts parts = Electorate.StanceOf(o, v, p, null);
                m_Stances[i] = parts.Views + parts.Town + parts.Street;
                if (v.Electors <= 0) continue;
                Add(o.Association, parts, v.Electors);
                Add(o.Business, parts, v.Electors);
                Add(o.Environment, parts, v.Electors);
            }

            p.GroupSides.Clear();
            foreach (InterestGroup g in m_Groups)
            {
                if (g.Members == 0 || !g.Counted) continue;
                if (g.Kind == InterestGroupKind.Neighbourhood && g.NearElectors * 10 < g.Members) continue;
                long view = g.StanceSum / g.Members + Charter(g.Kind, p);
                if (view > StanceThreshold) p.GroupSides[g.Id] = 1;
                else if (view < -StanceThreshold) p.GroupSides[g.Id] = -1;
            }

            void Add(InterestGroup g, in StanceParts parts, int electors)
            {
                if (g == null) return;
                g.Counted = true;
                g.StanceSum += (long)parts.Stance * electors;
                if (parts.Near) g.NearElectors += electors;
            }
        }

        /// <summary>What a group stands for beyond its members' own views, on a proposal: points for (positive) or against.</summary>
        static long Charter(InterestGroupKind kind, Proposal p)
        {
            int[] city = p.CityImpactBp, local = p.LocalImpactBp;
            switch (kind)
            {
                case InterestGroupKind.Business: return p.Stance.Economy * 25L + city[(int)Topic.Taxes] / 2 + city[(int)Topic.Jobs];
                case InterestGroupKind.Environment: return p.Stance.Environment * 25L + city[(int)Topic.Pollution] + local[(int)Topic.Pollution] / 2;
                default: return 0;
            }
        }

        /// <summary>How far a household's groups move its stance on a proposal, by the sides they took at the last count.</summary>
        internal static int GroupShift(HouseholdOpinion o, Proposal p) =>
            p.GroupSides.Count == 0 ? 0 : PMath.Clamp(p.SideOf(o.Association) + p.SideOf(o.Business) + p.SideOf(o.Environment), -1, 1) * GroupStanceShift;

        /// <summary>A contested project a group objects to where it matters to it becomes a demand: stop it.</summary>
        void AskToStop(Proposal p)
        {
            if (!p.Contested || !p.HasLocation || !p.IsOpen) return;
            foreach (InterestGroup g in m_Groups)
            {
                if (p.SideOf(g) >= 0 || g.Kind == InterestGroupKind.Business || g.Demands.Count >= MaxGroupDemands) continue;
                PromiseSpec stop = StopProject(p);
                if (!g.Demands.Any(d => d.Spec.Kind == PromiseKind.BlockProject)) g.Demands.Add(new GroupDemand { Spec = stop, SinceDay = Day });
            }
        }

        static PromiseSpec StopProject(Proposal p) => new PromiseSpec
        {
            Kind = PromiseKind.BlockProject,
            Target = p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Topic = Topic.Pollution,
            // Its title is a text of its own: the promise reads it from the proposal when shown (PromiseSpec.Describe).
            // TRANSLATORS: What residents ask of the mayor, and what a campaign may promise them; {0} is a proposal's title, such as "Build a contested project: Landfill"
            Text = "Stop this: {0}",
            Stance = new Ideology(0, 30, -30, 0),
        };

        // ------------------------------------------------------------------ approval and votes

        /// <summary>A household's approval points from its groups' mood towards the mayor: up to <see cref="GroupApprovalBp"/> either way.</summary>
        internal static int GroupEffect(HouseholdOpinion o)
        {
            int Of(InterestGroup g) => g == null ? 0 : (g.MoodBp - 5_000) * GroupApprovalBp / 5_000;
            return PMath.Clamp(Of(o.Association) + Of(o.Business) + Of(o.Environment), -GroupApprovalBp, GroupApprovalBp);
        }

        /// <summary>What its groups' endorsements add to a household's liking for a party (<see cref="Electorate.Utility"/>).</summary>
        internal static int EndorsementBonus(HouseholdOpinion o, int partyId)
        {
            bool Backs(InterestGroup g) => g != null && g.EndorsedParty == partyId;
            int n = (Backs(o.Association) ? 1 : 0) + (Backs(o.Business) ? 1 : 0) + (Backs(o.Environment) ? 1 : 0);
            return n == 0 ? 0 : GroupEndorsement + (n - 1) * GroupEndorsement / 2;
        }

        /// <summary>
        /// In the campaign, each group backs the party that answers it best:
        /// one that promises what it asks, that its members feel close to and
        /// trust, and the mayor's by its mood. Looked at every day, so a promise
        /// made to a group can win it over.
        /// </summary>
        void ReviewEndorsements()
        {
            foreach (InterestGroup g in m_Groups)
            {
                if (g.Members == 0) continue;
                int best = -1, bestScore = int.MinValue;
                foreach (Party party in m_Parties)
                {
                    int score = EndorsementScore(g, party) + (party.Id == g.EndorsedParty ? 40 : 0); // no wavering over a trifle
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = party.Id;
                    }
                }

                if (best == g.EndorsedParty) continue;
                g.EndorsedParty = best;
                if (Newsworthy(g))
                {
                    // TRANSLATORS: A headline in the politics news. {0} is an interest group ("Residents of Alfama"); {1} is a party
                    PublishGroup(g, "{0}: our vote goes to {1}", best, 800, m_Parties[best].Name);
                }
            }
        }

        /// <summary>How well a party answers a group, in points.</summary>
        internal int EndorsementScore(InterestGroup g, Party party)
        {
            int score = -g.Ideology.DistanceTo(party.Ideology) / 4 + (party.TrustBp - 5_000) / 50;
            if (party.Id == MayorPartyId) score += (g.MoodBp - 5_000) / 10;
            foreach (GroupDemand d in g.Demands)
            {
                if (m_Promises.Any(p => p.PartyId == party.Id && p.Status == PromiseStatus.Open && !p.CoalitionTerm && p.Spec.Equals(d.Spec))) score += 120;
            }

            return score;
        }

        /// <summary>A promise in words, translated when shown: a project to stop reads its own title from the proposal.</summary>
        LocalText TextOf(PromiseSpec spec) =>
            spec.Kind == PromiseKind.BlockProject && Blocked(spec) is Proposal p ? new LocalText(spec.Text, p.Title) : spec.AsText;

        /// <summary>The projects the player's campaign may promise to stop: those a group asks to, but the party's own.</summary>
        IEnumerable<PromiseSpec> ProjectsToStop() => m_Groups.SelectMany(g => g.Demands).Select(d => d.Spec)
            .Where(s => s.Kind == PromiseKind.BlockProject && Blocked(s) is Proposal p && p.IsOpen && p.SponsorParty != PlayerPartyId && !(PlayerIsMayor && p.SponsorParty < 0))
            .Distinct();

        // ------------------------------------------------------------------ saving

        /// <summary>The groups as saved from version 16: at the end of <see cref="Write"/>.</summary>
        internal void WriteGroups(BinaryWriter o)
        {
            o.Write(m_Groups.Count);
            foreach (InterestGroup g in m_Groups)
            {
                o.Write(g.Id);
                o.Write((byte)g.Kind);
                WriteString(o, g.Place);
                o.Write(g.Centre.X);
                o.Write(g.Centre.Z);
                o.Write(g.MoodBp);
                o.Write(g.EndorsedParty);
                o.Write(g.Members);
                WriteInts(o, g.Satisfaction);
                o.Write(g.Demands.Count);
                foreach (GroupDemand d in g.Demands)
                {
                    WriteSpec(o, d.Spec);
                    o.Write(d.Baseline);
                    o.Write(d.SinceDay);
                    o.Write(d.Built);
                }
            }
        }

        void ReadGroups(BinaryReader i)
        {
            int count = BoundedRead.Count(i, 40, MaxAssociations + 2, "the interest groups");
            for (int k = 0; k < count; k++)
            {
                var g = new InterestGroup { Id = i.ReadInt32(), Kind = (InterestGroupKind)i.ReadByte(), Place = ReadString(i) ?? string.Empty };
                g.Centre = new MapPoint(i.ReadInt32(), i.ReadInt32());
                g.MoodBp = PMath.Clamp(i.ReadInt32(), 0, 10_000);
                g.EndorsedParty = i.ReadInt32();
                g.Members = i.ReadInt64();
                int[] satisfaction = ReadInts(i);
                Array.Copy(satisfaction, g.Satisfaction, Math.Min(satisfaction.Length, g.Satisfaction.Length));
                int demands = BoundedRead.Count(i, 20, MaxGroupDemands, "a group's demands");
                for (int d = 0; d < demands; d++)
                {
                    g.Demands.Add(new GroupDemand { Spec = ReadSpec(i), Baseline = i.ReadInt64(), SinceDay = i.ReadInt64(), Built = i.ReadBoolean() });
                    PromiseSpec spec = g.Demands[d].Spec;
                    if (spec.Kind > PromiseKind.BlockProject || (int)spec.Topic >= Topics.Count) throw new InvalidDataException("politics save has a demand nothing knows");
                }

                if (g.Kind > InterestGroupKind.Environment || m_GroupById.ContainsKey(g.Id) || g.EndorsedParty < -1 || g.EndorsedParty >= m_Parties.Count)
                {
                    throw new InvalidDataException($"politics save has a damaged interest group {g.Id}");
                }

                m_Groups.Add(g);
                m_GroupById.Add(g.Id, g);
            }
        }
    }
}
