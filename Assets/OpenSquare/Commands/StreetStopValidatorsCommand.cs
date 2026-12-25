using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Puts ticket validators on the drawn street stop nearest <see cref="Point"/> within <see cref="Radius"/> metres, or
    /// takes them off (#1557): one a berth, paid from the budget (nothing in the scenario editor); taking them off pays
    /// nothing back. A line that checks fares at its stops checks its riders there while it has them. Adding is undone
    /// within the minute (<see cref="StreetStopValidatorsUndo"/>).
    /// </summary>
    public sealed class SetStreetStopValidatorsCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;
        public readonly bool Fitted;

        /// <summary>The scenario editor: built for nothing.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The stop changed, or <see cref="Entity.Null"/>.</summary>
        public Entity Stop { get; private set; }

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>What the city paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>For undo: the stop's place when validators were added; empty otherwise.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public SetStreetStopValidatorsCommand(float3 point, bool fitted, float radius = 2f)
            : this(point, fitted, radius, Core.GameSession.IsScenarioEditor)
        {
        }

        public SetStreetStopValidatorsCommand(float3 point, bool fitted, float radius, bool editor)
        {
            Point = point;
            Fitted = fitted;
            Radius = radius;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("radius", Radius, 0f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity stop = TransportEditor.DrawnStreetStopAt(entityManager, Point, Radius);
            if (stop == Entity.Null)
            {
                Reason = Translations.Mark("Only a stop drawn along a lane takes ticket validators.");
                return;
            }

            if (entityManager.GetComponentData<StreetStop>(stop).HasValidators == Fitted) return;
            long cost = Fitted && !Editor ? TransportEditor.StreetStopValidatorsCents(entityManager, stop) : 0L;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (cost > 0 && budget != null && !budget.CanAfford(cost))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            CostCents = budget != null ? cost : 0L;
            if (CostCents > 0) budget.Pay("construction:transport", CostCents);
            TransportEditor.SetStreetStopValidators(entityManager, stop, Fitted, CostCents);
            Stop = stop;
            if (Fitted) UndoPoints = new[] { entityManager.GetComponentData<TransportFacility>(stop).Position };
        }
    }

    /// <summary>
    /// Undo of validators put on a drawn street stop (#1557, <see cref="UndoKind.StreetStopValidators"/>): off again, with
    /// what was paid back. Named by where the stop stands and when they were added (<see cref="StreetStopValidators.AddedMs"/>).
    /// </summary>
    sealed class StreetStopValidatorsUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.StreetStopValidators;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is SetStreetStopValidatorsCommand set && set.Stop != Entity.Null && set.UndoPoints.Length == 1
                ? new UndoEntry<UndoBuildCommand>(UndoKind.StreetStopValidators, 1, now, set.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.StreetStopValidators, builtMs, builtTick, set.UndoPoints))
                : null;

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return Permissions.TransportFacilities;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em) => NetworkUndo.Places(undo);

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points == null || undo.Points.Length != 1) return default;
            float3 p = undo.Points[0];
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                if (!em.HasComponent<StreetStopValidators>(e) || !em.HasComponent<StreetStop>(e)) continue;
                StreetStopValidators added = em.GetComponentData<StreetStopValidators>(e);
                if (!BuildRecords.Undoable(added.AddedMs, undo.BuiltMs) || !BuildRecords.Near(f.Position.x, f.Position.z, p.x, p.z)) continue;
                long refund = NetworkUndo.Refund(new NetworkBuilt { CalendarMs = added.AddedMs, PaidCents = added.PaidCents }, undo.Editor, "refund:transport");
                TransportEditor.UndoStreetStopValidators(em, e);
                return new UndoOutcome(1, refund);
            }

            return default;
        }
    }
}
