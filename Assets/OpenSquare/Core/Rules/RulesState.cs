using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Core.Rules
{
    // UnlockMode and ScenarioOutcome live in ScenarioEnd.cs (Unity-free, linked into the .NET tests).

    /// <summary>
    /// Singleton holding the rule state that belongs to the saved game:
    /// unlocks, objectives and the tax rates the municipality chose. Changed
    /// only by commands (see OpenSquare.Commands.RulesCommands), read by any
    /// system through <see cref="RulesStateAccess"/>.
    /// </summary>
    public struct RulesState : IComponentData
    {
        public UnlockMode Mode;
        public ScenarioOutcome Outcome;

        /// <summary>
        /// The scenario is won or lost and the player chose to keep playing
        /// (<see cref="ScenarioEnd"/>). Until then the HUD asks whether to
        /// keep playing or stop, and the scenario's rules wait.
        /// </summary>
        public bool PlayingOn;

        /// <summary>
        /// How many insolvencies of the company the scenario names (<c>lose_on_insolvency</c>, issue #1414)
        /// have been settled, so each one counts once.
        /// </summary>
        public int InsolvenciesSettled;

        /// <summary>The scenario was lost for everybody because that company went insolvent, not by an objective.</summary>
        public bool LostWithCompany;
    }

    /// <summary>
    /// A player who lost the scenario with the company they ran while it goes on for the others
    /// (<see cref="ScenarioLoss"/>, issue #1414). Kept until the scenario starts again.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct ScenarioLoser : IBufferElementData
    {
        public int Player;
        public long CalendarMs;

        /// <summary>They chose to keep playing; until then their HUD asks.</summary>
        public bool PlayingOn;
    }

    /// <summary>A power link of the scenario's (<see cref="ScenarioPowerLink"/>, issue #1414) that has opened: it does so once.</summary>
    [InternalBufferCapacity(0)]
    public struct OpenedPowerLink : IBufferElementData
    {
        /// <summary><see cref="ScenarioPowerLink.Id"/>.</summary>
        public FixedString64Bytes Id;
        public long CalendarMs;
    }

    /// <summary>A feature the scenario locked at the start ("service.police", "transport.metro").</summary>
    [InternalBufferCapacity(0)]
    public struct LockedFeature : IBufferElementData
    {
        public FixedString64Bytes Id;
    }

    /// <summary>A feature unlocked during play, with the calendar time it happened.</summary>
    [InternalBufferCapacity(0)]
    public struct UnlockedFeature : IBufferElementData
    {
        public FixedString64Bytes Id;
        public long CalendarMs;
    }

    /// <summary>A scenario objective that has been met (or failed, when <see cref="Failed"/>).</summary>
    [InternalBufferCapacity(0)]
    public struct ObjectiveResult : IBufferElementData
    {
        public FixedString64Bytes Id;
        public long CalendarMs;
        public bool Failed;
    }

    /// <summary>A tax rate the municipality set, in basis points (100 = 1 %).</summary>
    [InternalBufferCapacity(0)]
    public struct TaxRateSetting : IBufferElementData
    {
        public FixedString64Bytes TaxId;
        public int RateBp;
    }

    /// <summary>
    /// Reading and creating the <see cref="RulesState"/> singleton. Main
    /// thread. With no singleton (a game that has not started rules yet)
    /// everything counts as unlocked and no tax has been set.
    /// </summary>
    public static class RulesStateAccess
    {
        public static bool TryGet(EntityManager em, out Entity entity)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RulesState>());
            return q.TryGetSingletonEntity<RulesState>(out entity);
        }

        public static Entity GetOrCreate(EntityManager em)
        {
            if (TryGet(em, out Entity entity))
            {
                return entity;
            }

            entity = em.CreateEntity(typeof(RulesState), typeof(LockedFeature), typeof(UnlockedFeature), typeof(ObjectiveResult), typeof(TaxRateSetting), typeof(ScenarioLoser), typeof(OpenedPowerLink));
            em.SetName(entity, "RulesState");
            return entity;
        }

        public static RulesState State(EntityManager em) =>
            TryGet(em, out Entity e) ? em.GetComponentData<RulesState>(e) : default;

        /// <summary>The players who lost with their company while the scenario goes on, to change; added when the singleton has no list yet.</summary>
        public static DynamicBuffer<ScenarioLoser> Losers(EntityManager em, Entity rules) =>
            em.HasBuffer<ScenarioLoser>(rules) ? em.GetBuffer<ScenarioLoser>(rules) : em.AddBuffer<ScenarioLoser>(rules);

        /// <summary>The scenario's power links that have opened, to change; added when the singleton has no list yet.</summary>
        public static DynamicBuffer<OpenedPowerLink> PowerLinks(EntityManager em, Entity rules) =>
            em.HasBuffer<OpenedPowerLink>(rules) ? em.GetBuffer<OpenedPowerLink>(rules) : em.AddBuffer<OpenedPowerLink>(rules);

        /// <summary>Whether the scenario's power link <paramref name="id"/> has opened.</summary>
        public static bool HasOpened(EntityManager em, string id)
        {
            if (!TryGet(em, out Entity e) || !em.HasBuffer<OpenedPowerLink>(e)) return false;
            var key = new FixedString64Bytes(id);
            foreach (OpenedPowerLink l in em.GetBuffer<OpenedPowerLink>(e, true))
            {
                if (l.Id == key) return true;
            }

            return false;
        }

        /// <summary>Whether <paramref name="player"/> lost with their company while the scenario went on for the others.</summary>
        public static bool TryGetLoser(EntityManager em, int player, out ScenarioLoser loser)
        {
            loser = default;
            if (!TryGet(em, out Entity e) || !em.HasBuffer<ScenarioLoser>(e)) return false;
            foreach (ScenarioLoser l in em.GetBuffer<ScenarioLoser>(e, true))
            {
                if (l.Player != player) continue;
                loser = l;
                return true;
            }

            return false;
        }

        /// <summary>
        /// True when the player may use a feature. Sandbox: always. Scenario:
        /// when the scenario never locked it, or it has been unlocked since.
        /// Feature ids are listed in docs/RULESETS.md ("Features"). In either
        /// mode, a feature an achievement unlocks stays locked until the game
        /// has that achievement (docs/ACHIEVEMENTS.md "Unlocks"). A feature a
        /// challenge modifier locks (#654) stays locked for the whole game,
        /// whatever a scenario, a career step or a cheat opens.
        /// </summary>
        public static bool IsUnlocked(EntityManager em, string featureId)
        {
            featureId = Features.Canonical(featureId);
            if (Goals.GoalRunSession.Current.LockedBy(featureId) != null)
            {
                return false;
            }

            if (Achievements.AchievementContent.Current.IsFeatureLocked(featureId))
            {
                return false;
            }

            return !IsLockedByScenario(em, featureId);
        }

        /// <summary>True when the scenario's rules keep the feature locked (achievements aside; never in sandbox).</summary>
        public static bool IsLockedByScenario(EntityManager em, string featureId)
        {
            // The unlock cheat (issue #894).
            if (OpenSquare.Core.Setup.GameSetup.Current?.Has(OpenSquare.Core.Setup.Cheats.UnlockEverything) ?? false) return false;
            if (!TryGet(em, out Entity e) || em.GetComponentData<RulesState>(e).Mode == UnlockMode.AllUnlocked)
            {
                return false;
            }

            FixedString64Bytes id = Features.Key(featureId);
            bool locked = false;
            foreach (LockedFeature l in em.GetBuffer<LockedFeature>(e, true))
            {
                if (l.Id == id)
                {
                    locked = true;
                    break;
                }
            }

            if (!locked)
            {
                return false;
            }

            foreach (UnlockedFeature u in em.GetBuffer<UnlockedFeature>(e, true))
            {
                if (u.Id == id)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The rate the municipality set for a tax, or <paramref name="fallbackBp"/> (the ruleset's default) when never set.</summary>
        public static int TaxRateBp(EntityManager em, string taxId, int fallbackBp)
        {
            if (!TryGet(em, out Entity e))
            {
                return fallbackBp;
            }

            var id = new FixedString64Bytes(taxId);
            foreach (TaxRateSetting t in em.GetBuffer<TaxRateSetting>(e, true))
            {
                if (t.TaxId == id)
                {
                    return t.RateBp;
                }
            }

            return fallbackBp;
        }

        public static bool HasObjective(EntityManager em, string objectiveId, out bool failed)
        {
            failed = false;
            if (!TryGet(em, out Entity e))
            {
                return false;
            }

            var id = new FixedString64Bytes(objectiveId);
            foreach (ObjectiveResult o in em.GetBuffer<ObjectiveResult>(e, true))
            {
                if (o.Id == id)
                {
                    failed = o.Failed;
                    return true;
                }
            }

            return false;
        }
    }
}

namespace OpenSquare.Core.Rules
{
    /// <summary>
    /// Ids of features a scenario can lock, by family: "service.*" (one per
    /// service category id, as in the ruleset's services), "transport.*", "utility.*", "zone.*" (one
    /// per land-use class id), "policy.*" and "tool.*". Systems check them with
    /// <see cref="RulesStateAccess.IsUnlocked"/> before offering a tool or
    /// building. Mods may use new ids in the same style.
    /// </summary>
    public static class Features
    {
        public const string ServicePrefix = "service.";
        public const string TransportPrefix = "transport.";
        public const string UtilityPrefix = "utility.";
        public const string ZonePrefix = "zone.";
        public const string PolicyPrefix = "policy.";
        public const string ToolPrefix = "tool.";

        public const string Police = "service.police";
        public const string Fire = "service.fire";
        public const string Health = "service.health";
        public const string EducationPrimary = "service.education.primary";
        public const string EducationSecondary = "service.education.secondary";
        public const string Garbage = "service.garbage";
        public const string Parks = "service.parks";
        public const string Deathcare = "service.deathcare";
        public const string Bus = "transport.bus";
        public const string Tram = "transport.tram";
        public const string Metro = "transport.metro";
        public const string Rail = "transport.rail";
        public const string Airport = "transport.airport";
        public const string Monorail = "transport.monorail";
        public const string Ferry = "transport.ferry";
        public const string CableCar = "transport.cable_car";
        public const string Port = "transport.port";
        public const string Parking = "transport.parking";
        public const string Electricity = "utility.electricity";
        public const string Water = "utility.water";
        public const string Sewage = "utility.sewage";
        public const string Gas = "utility.gas";
        public const string Telecom = "utility.telecom";
        public const string Heating = "utility.heating";
        public const string Terraform = "tool.terraform";

        /// <summary>Bridges over water (#652): while locked, a road or track may not cross water (<see cref="BridgeLock"/>).</summary>
        public const string Bridge = "tool.bridge";

        /// <summary>Motorways the player builds (#654): locked by the challenge modifier "No motorways".</summary>
        public const string Motorway = "tool.motorway";

        /// <summary>The feature id in use today for one a mod, a scenario or a save may write with an old name (<see cref="Services.ServiceIds"/>).</summary>
        public static string Canonical(string featureId) => Services.ServiceIds.Canonical(featureId);

        /// <summary>A feature id as the rules state holds it, whichever name it was written with.</summary>
        public static FixedString64Bytes Key(string featureId) => new FixedString64Bytes(Canonical(featureId));

        public static string Service(string serviceId) => ServicePrefix + serviceId;
        public static string Zone(string landUseClassId) => ZonePrefix + landUseClassId;
    }
}
