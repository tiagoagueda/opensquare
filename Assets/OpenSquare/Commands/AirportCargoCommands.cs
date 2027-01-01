using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Sets how many m² of a room a cargo shed holds (issue #1421;
    /// <see cref="AirportEditor.SetCargoRoom"/>): a cold room, a dangerous goods room, an
    /// animal centre, a vault or a bonded zone. More is built and paid for; less is taken away.
    /// </summary>
    public sealed class SetAirportCargoRoomCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int ShedId;
        public readonly int Kind;
        public readonly int M2;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The new part's id when floor was added, else 0; and where it is, for undo.</summary>
        public int Added { get; private set; }
        public float2 At { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public bool Done { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportCargoRoomCommand(int number, int shedId, AirportPartKind kind, int m2)
            : this(number, shedId, kind, m2, GameSession.IsScenarioEditor)
        {
        }

        public SetAirportCargoRoomCommand(int number, int shedId, AirportPartKind kind, int m2, bool editor)
        {
            Number = number;
            ShedId = shedId;
            Kind = (int)kind;
            M2 = m2;
            Editor = editor;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kind", Kind, (int)AirportPartKind.ColdRoom, (int)AirportPartKind.BondedZone),
            CommandLimits.Range("M2", M2, 0, AirportCargo.MaxRoomM2));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Validate() != null)
            {
                Reason = Translations.Mark("There is no such part.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            Reason = AirportEditor.SetCargoRoom(entityManager, Number, ShedId, (AirportPartKind)Kind, M2, Editor, out int added, out long cost,
                Editor || budget == null ? (System.Func<long, bool>)null : budget.CanAfford);
            Added = added;
            CostCents = cost;
            Done = Reason == null;
            if (added != 0 && AirportEditor.Book(entityManager).Find(Number)?.Plan?.Find(added) is AirportPart room) At = new float2(room.At.x, room.At.z);
            if (Done && cost > 0) budget?.Pay("construction:transport", cost);
        }
    }

    /// <summary>
    /// Works a cargo shed at another grade (issue #1421; <see cref="AirportEditor.SetCargoGrade"/>):
    /// 0 manual, 1 standard, 2 automated, its high-bay stores with it. The dearer grade's
    /// difference is paid; nothing comes back for a cheaper one.
    /// </summary>
    public sealed class SetAirportCargoCommand : ISimCommand, IGovernedCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int ShedId;
        public readonly int Grade;
        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public bool Done { get; private set; }

        public string Permission => Permissions.TransportFacilities;

        public SetAirportCargoCommand(int number, int shedId, CargoGrade grade)
            : this(number, shedId, grade, GameSession.IsScenarioEditor)
        {
        }

        public SetAirportCargoCommand(int number, int shedId, CargoGrade grade, bool editor)
        {
            Number = number;
            ShedId = shedId;
            Grade = (int)grade;
            Editor = editor;
        }

        public string Validate() => CommandLimits.Range("Grade", Grade, 0, (int)CargoGrade.Automated);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Validate() != null)
            {
                Reason = Translations.Mark("There is no such part.");
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            Reason = AirportEditor.SetCargoGrade(entityManager, Number, ShedId, (CargoGrade)Grade, Editor, out long cost,
                Editor || budget == null ? (System.Func<long, bool>)null : budget.CanAfford);
            CostCents = cost;
            Done = Reason == null;
            if (Done && cost > 0) budget?.Pay("construction:transport", cost);
        }
    }

    /// <summary>
    /// Undo of one part of an airport's cargo (issue #1421): a shed, a sort hub, a mail centre,
    /// truck docks, a lorry yard, a high-bay store, a room's floor or a freighter stand, with
    /// what was paid for it given back; ground levelled for it stays level. It is found by its
    /// airport's number, its id there (ids are never given twice), its kind and its place, and
    /// is the build then only if the day it opens is that build's: nothing new is saved. A
    /// building something was put in or at since is refused.
    /// </summary>
    sealed class AirportCargoUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.AirportCargoPart;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            switch (command)
            {
                case AddAirportPartCommand add when add.Added != 0:
                {
                    AirportPart p = add.Part();
                    if (!AirportCargo.Is(p.Kind) && !AirportCargo.IsFreighterStand(p)) return null;
                    return Entry(add.Number, add.Added, p.Kind, add.Points[0], add.CostCents, builtMs, builtTick, now);
                }

                case SetAirportCargoRoomCommand room when room.Added != 0:
                    return Entry(room.Number, room.Added, (AirportPartKind)room.Kind, room.At, room.CostCents, builtMs, builtTick, now);
                default:
                    return null;
            }
        }

        static UndoEntry<UndoBuildCommand> Entry(int number, int part, AirportPartKind kind, float2 at, long cents, long builtMs, ulong builtTick, double now) =>
            new UndoEntry<UndoBuildCommand>(UndoKind.AirportCargoPart, 1, now, cents,
                UndoBuildCommand.ForAirportPart(builtMs, builtTick, number, part, (int)kind, new float3(at.x, 0f, at.y)));

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        static AirportPart Find(UndoBuildCommand undo, EntityManager em, out Airport airport)
        {
            airport = null;
            if (undo.Ids == null || undo.Ids.Length != 3 || undo.Points == null || undo.Points.Length != 1) return null;
            airport = AirportEditor.Book(em).Find(undo.Ids[0]);
            AirportPart p = airport?.Plan?.Find(undo.Ids[1]);
            if (p == null || (int)p.Kind != undo.Ids[2] || !(AirportCargo.Is(p.Kind) || AirportCargo.IsFreighterStand(p))) return null;
            if (!BuildRecords.Near(p.At.x, p.At.z, undo.Points[0].x, undo.Points[0].z)) return null;
            // The day it opens says the day it was ordered; what stood ready at once (the scenario editor's, or built with the
            // instant-construction cheat) has no such day, and its id, kind and place say enough.
            if (p.OpensDay == long.MinValue) return p;
            long ordered = p.OpensDay - ConstructionSpeeds.Days(AirportPartCatalog.BuildDays(p), GameSetup.Current.ConstructionSpeed);
            return ordered == GameCalendar.DayNumber(undo.BuiltMs) ? p : null;
        }

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            AirportPart p = Find(undo, em, out Airport airport);
            if (p == null) return default;
            if (AirportCargoPlacing.HangingOn(airport.Plan, p).Count > 0)
            {
                // TRANSLATORS: Undo was refused: a room, a high-bay store or truck docks have been added to the airport's cargo building since.
                return UndoOutcome.Refused(Translations.Mark("Something was added to this cargo building since: take that out first."));
            }

            long paid = p.CostCents;
            if (!AirportEditor.RemovePart(em, airport.Number, p.Id, out string reason)) return UndoOutcome.Refused(reason);
            long refund = BuildRecords.Refund(paid, undo.Editor);
            if (refund > 0) EconomySession.Current?.Budget?.Receive("refund:transport", refund);
            return new UndoOutcome(1, refund);
        }
    }
}
