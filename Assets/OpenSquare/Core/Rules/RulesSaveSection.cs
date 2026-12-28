using System.IO;
using OpenSquare.Core.Saving;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Core.Rules
{
    /// <summary>
    /// The game's rule state (<see cref="RulesState"/>): sandbox or scenario
    /// unlocks, the scenario's outcome, the features it locked and those
    /// unlocked since, the objectives met or failed, the tax rates the
    /// municipality set, who lost with their company, and the scenario's power links that opened. A singleton nothing
    /// refers to, so the section owns no entities: it writes the values and sets them on read. Lists are
    /// written in the order the commands added them, which is the same on
    /// every replay.
    /// </summary>
    [SaveSection]
    public sealed class RulesSaveSection : SaveSection
    {
        public override string Id => "rules.state";
        // 2: whether the player kept playing after the scenario ended (RulesState.PlayingOn).
        // 3: who lost with the company they ran, and the insolvencies settled (issue #1414), after the lists of version 2.
        // 4: the scenario's power links that have opened (issue #1414), after those.
        public override int Version => 4;
        public override int Order => 550;

        /// <summary>
        /// The most entries of any one list a save may hold: features, objectives
        /// and taxes are counted in hundreds, and each entry is a 64-byte buffer
        /// element, so a count from the file is checked first (#1071, F80).
        /// </summary>
        public const int MaxEntries = 10_000;

        public override void Write(SaveWriter w)
        {
            BinaryWriter o = w.Out;
            EntityManager em = w.EntityManager;
            bool has = RulesStateAccess.TryGet(em, out Entity e);
            o.Write(has);
            if (!has)
            {
                return;
            }

            RulesState state = em.GetComponentData<RulesState>(e);
            o.Write((byte)state.Mode);
            o.Write((byte)state.Outcome);
            o.Write(state.PlayingOn);

            DynamicBuffer<LockedFeature> locked = em.GetBuffer<LockedFeature>(e, true);
            o.Write(locked.Length);
            foreach (LockedFeature f in locked) o.Write(f.Id.ToString());

            DynamicBuffer<UnlockedFeature> unlocked = em.GetBuffer<UnlockedFeature>(e, true);
            o.Write(unlocked.Length);
            foreach (UnlockedFeature f in unlocked)
            {
                o.Write(f.Id.ToString());
                o.Write(f.CalendarMs);
            }

            DynamicBuffer<ObjectiveResult> objectives = em.GetBuffer<ObjectiveResult>(e, true);
            o.Write(objectives.Length);
            foreach (ObjectiveResult r in objectives)
            {
                o.Write(r.Id.ToString());
                o.Write(r.CalendarMs);
                o.Write(r.Failed);
            }

            DynamicBuffer<TaxRateSetting> taxes = em.GetBuffer<TaxRateSetting>(e, true);
            o.Write(taxes.Length);
            foreach (TaxRateSetting t in taxes)
            {
                o.Write(t.TaxId.ToString());
                o.Write(t.RateBp);
            }

            o.Write(state.InsolvenciesSettled);
            o.Write(state.LostWithCompany);
            bool any = em.HasBuffer<ScenarioLoser>(e);
            o.Write(any ? em.GetBuffer<ScenarioLoser>(e, true).Length : 0);
            if (any)
            {
                foreach (ScenarioLoser l in em.GetBuffer<ScenarioLoser>(e, true))
                {
                    o.Write(l.Player);
                    o.Write(l.CalendarMs);
                    o.Write(l.PlayingOn);
                }
            }

            any = em.HasBuffer<OpenedPowerLink>(e);
            o.Write(any ? em.GetBuffer<OpenedPowerLink>(e, true).Length : 0);
            if (!any) return;
            foreach (OpenedPowerLink l in em.GetBuffer<OpenedPowerLink>(e, true))
            {
                o.Write(l.Id.ToString());
                o.Write(l.CalendarMs);
            }
        }

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            EntityManager em = r.EntityManager;
            if (!i.ReadBoolean())
            {
                Clear(em);
                return;
            }

            Entity e = RulesStateAccess.GetOrCreate(em);
            var state = new RulesState { Mode = (UnlockMode)i.ReadByte(), Outcome = (ScenarioOutcome)i.ReadByte() };
            // Version 1 never asked at the end: a won or lost game from then is asked once it opens.
            state.PlayingOn = r.Version >= 2 && i.ReadBoolean();
            em.SetComponentData(e, state);

            DynamicBuffer<LockedFeature> locked = em.GetBuffer<LockedFeature>(e);
            locked.Clear();
            int n = r.ReadCount(1, MaxEntries, "the locked features");
            for (int k = 0; k < n; k++)
            {
                // A lock saved under an old name is from before it held anything (#1583): the town could build those
                // schools and may have, so they stay open in it. The game writes only today's names.
                string id = i.ReadString();
                if (!Services.ServiceIds.IsOldName(id)) locked.Add(new LockedFeature { Id = Features.Key(id) });
            }

            DynamicBuffer<UnlockedFeature> unlocked = em.GetBuffer<UnlockedFeature>(e);
            unlocked.Clear();
            n = r.ReadCount(9, MaxEntries, "the unlocked features");
            for (int k = 0; k < n; k++) unlocked.Add(new UnlockedFeature { Id = Features.Key(i.ReadString()), CalendarMs = i.ReadInt64() });

            DynamicBuffer<ObjectiveResult> objectives = em.GetBuffer<ObjectiveResult>(e);
            objectives.Clear();
            n = r.ReadCount(10, MaxEntries, "the objectives");
            for (int k = 0; k < n; k++)
            {
                objectives.Add(new ObjectiveResult { Id = new FixedString64Bytes(i.ReadString()), CalendarMs = i.ReadInt64(), Failed = i.ReadBoolean() });
            }

            DynamicBuffer<TaxRateSetting> taxes = em.GetBuffer<TaxRateSetting>(e);
            taxes.Clear();
            n = r.ReadCount(5, MaxEntries, "the tax rates");
            for (int k = 0; k < n; k++) taxes.Add(new TaxRateSetting { TaxId = new FixedString64Bytes(i.ReadString()), RateBp = i.ReadInt32() });

            RulesStateAccess.PowerLinks(em, e).Clear();
            DynamicBuffer<ScenarioLoser> losers = RulesStateAccess.Losers(em, e);
            losers.Clear();
            if (r.Version < 3) return; // nobody had lost alone before version 3
            state.InsolvenciesSettled = i.ReadInt32();
            state.LostWithCompany = i.ReadBoolean();
            n = r.ReadCount(13, MaxEntries, "the players who lost");
            for (int k = 0; k < n; k++) losers.Add(new ScenarioLoser { Player = i.ReadInt32(), CalendarMs = i.ReadInt64(), PlayingOn = i.ReadBoolean() });
            em.SetComponentData(e, state);
            if (r.Version < 4) return; // no scenario had links before version 4
            DynamicBuffer<OpenedPowerLink> links = RulesStateAccess.PowerLinks(em, e);
            n = r.ReadCount(9, MaxEntries, "the scenario's power links");
            for (int k = 0; k < n; k++) links.Add(new OpenedPowerLink { Id = new FixedString64Bytes(i.ReadString()), CalendarMs = i.ReadInt64() });
        }

        /// <summary>A save from before rule state was saved: unlocks, objectives and tax rates start afresh, as they did then.</summary>
        public override void ReadMissing(SaveReader r) => Clear(r.EntityManager);

        /// <summary>No rule state: everything unlocked, no tax set (what a world with no singleton means).</summary>
        static void Clear(EntityManager em)
        {
            if (RulesStateAccess.TryGet(em, out Entity e))
            {
                em.DestroyEntity(e);
            }
        }
    }
}
