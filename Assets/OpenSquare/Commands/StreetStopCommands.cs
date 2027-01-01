using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws a street stop along a lane (#1401, the street stop tool): on the road nearest <see cref="RoadPoint"/> (tram
    /// track only, for a tram stop), from <see cref="From"/> to <see cref="To"/> metres along its segment, for the lane or
    /// track under <see cref="Across"/> metres right of its centre line, for buses or trams, or both at a tram island or cape (#1558) (<see cref="Serves"/>), with a
    /// shelter or a pole. Planned by <see cref="TransportEditor.PlanStreetStop"/> (<see cref="StreetStopPlan.Check"/>: the
    /// lane, the junctions, the berths, the waiting room); a new stop is also checked as the stop tool checks one (the
    /// feature, the map, where stopping is allowed). An old street stop on that side of the stretch is drawn again (C11):
    /// its lines keep calling. Refused with <see cref="Reason"/>; the city pays <see cref="StreetStopPlan.CostCents"/> (the
    /// cost on the cursor, E3), nothing in the scenario editor. Undone within the minute (<see cref="StreetStopUndo"/>).
    /// </summary>
    public sealed class DrawStreetStopCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 RoadPoint;
        public readonly float From;
        public readonly float To;
        public readonly float Across;
        public readonly byte Serves;
        public readonly bool Shelter;

        /// <summary>Step-free boarding at a kerbside stop or a cape: a raised kerb with its ramps, the road raised at a kerbside tram stop (#1403, C1, C9).</summary>
        public readonly bool StepFree;

        /// <summary>The player took the offer of the parking lane for the ramps and a clear footway (#1403, C9).</summary>
        public readonly bool TakeParking;

        /// <summary>Ticket validators on the stop, one a berth (#1557).</summary>
        public readonly bool Validators;

        /// <summary>The scenario editor: built for nothing.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The stop drawn (new or drawn again), or <see cref="Entity.Null"/>.</summary>
        public Entity Stop { get; private set; }

        /// <summary>Whether an old stop was drawn again rather than a new one built.</summary>
        public bool Redrawn { get; private set; }

        public string Reason { get; private set; }

        /// <summary>What the city paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>
        /// For undo: a new stop's place (one point); an old stop drawn again, its new place, its old place and its old yaw
        /// (in x) with its old type (in y, <see cref="StreetStopUndo.TypeCode"/>) (three points). Empty when nothing was built.
        /// </summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public DrawStreetStopCommand(float3 roadPoint, float from, float to, float across, StreetStopServes serves, bool shelter)
            : this(roadPoint, from, to, across, serves, shelter, Core.GameSession.IsScenarioEditor)
        {
        }

        public DrawStreetStopCommand(float3 roadPoint, float from, float to, float across, StreetStopServes serves, bool shelter, bool editor)
            : this(roadPoint, from, to, across, serves, shelter, editor, false, false)
        {
        }

        /// <summary>A stop with or without step-free boarding, taking the parking lane where the player accepted it (#1403).</summary>
        public DrawStreetStopCommand(float3 roadPoint, float from, float to, float across, StreetStopServes serves, bool shelter, bool editor, bool stepFree, bool takeParking)
            : this(roadPoint, from, to, across, serves, shelter, editor, stepFree, takeParking, false)
        {
        }

        /// <summary>A stop with or without ticket validators (#1557).</summary>
        public DrawStreetStopCommand(float3 roadPoint, float from, float to, float across, StreetStopServes serves, bool shelter, bool editor, bool stepFree, bool takeParking, bool validators)
        {
            Validators = validators;
            StepFree = stepFree;
            TakeParking = takeParking;
            RoadPoint = roadPoint;
            From = from;
            To = to;
            Across = across;
            Serves = (byte)serves;
            Shelter = shelter;
            Editor = editor;
        }

        public string Validate() =>
            CommandLimits.Range("stop start", From, 0f, 100000f) ??
            CommandLimits.Range("stop end", To, 0f, 100000f) ??
            CommandLimits.Range("stop across", Across, -200f, 200f) ??
            (math.all(math.isfinite(RoadPoint)) && math.all(math.abs(RoadPoint) < 1e7f) ? null : "road point is not a place") ??
            (Serves == (byte)StreetStopServes.Buses || Serves == (byte)StreetStopServes.Trams || Serves == (byte)(StreetStopServes.Trams | StreetStopServes.Buses) // both: buses call at a tram island or cape (#1558)
                ? null : $"stop serves {Serves} is not buses, trams or both");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var serves = (StreetStopServes)Serves;
            bool trams = (serves & StreetStopServes.Trams) != 0;
            Entity segment = TransportEditor.StreetStopRoadAt(entityManager, RoadPoint, trams, out float _, out float _);
            if (segment == Entity.Null)
            {
                Reason = trams ? StreetStopPlan.NoTramTrack : StreetStopPlan.NoRoad;
                return;
            }

            var request = new StreetStopRequest { Serves = serves, From = From, To = To, Across = Across, Shelter = Shelter, StepFree = StepFree, TakeParking = TakeParking, Validators = Validators };
            StreetStopPlan plan = TransportEditor.PlanStreetStop(entityManager, segment, request, out Entity redraws);
            if (!plan.Allowed)
            {
                Reason = plan.Reason;
                return;
            }

            TransportEditor.StreetStopPose(entityManager, segment, plan, out float3 position, out float yaw, out float _);
            if (redraws == Entity.Null)
            {
                // A new stop: the stop tool's checks of the place (the feature unlocked, on the map, stopping allowed there).
                TransportFacilityType type = TransportCatalog.Type(Shelter ? "bus.shelter" : "bus.stop");
                if (TransportEditor.Check(entityManager, type, position, yaw, Editor) is string refused)
                {
                    Reason = refused;
                    return;
                }
            }

            long cost = Editor ? 0 : plan.CostCents;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (cost > 0 && budget != null && !budget.CanAfford(cost))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            TransportFacility before = redraws != Entity.Null ? entityManager.GetComponentData<TransportFacility>(redraws) : default;
            long paid = budget != null ? cost : 0;
            Stop = TransportEditor.BuildStreetStop(entityManager, segment, plan, Shelter, redraws, paid);
            paid = TransportEditor.BuildIslandAccess(entityManager, Stop, plan, segment, paid); // #1402: its crossing, ramps and step-free boarding
            Redrawn = redraws != Entity.Null;
            if (paid > 0)
            {
                CostCents = paid;
                budget.Pay("construction:transport", paid);
                // TRANSLATORS: What a bus or tram stop drawn along a street is called in the city's list of projects (#1401).
                budget.ReportProject(paid, new ProjectSite(Translations.Mark("Street stop"), position.x, position.z), ProjectTags.ForTransport(TransportFacilityKind.BusStop));
            }

            if (Redrawn)
            {
                UndoPoints = new[] { position, before.Position, new float3(before.Yaw, StreetStopUndo.TypeCode(before.Type.ToString()), 0f) };
            }
            else
            {
                NetworkBuilt.Stamp(entityManager, Stop, CostCents); // its build day and price, as a placed stop's (#902)
                UndoPoints = new[] { position };
            }
        }
    }

    /// <summary>
    /// Undo of the street stop tool (#1401, <see cref="UndoKind.StreetStop"/>): one per drag. A new stop (one point) drawn
    /// then goes, with what was paid back, unless a line calls at it now (remove the line first). An old stop drawn again
    /// (three points) goes back to where it stood, a pole or a shelter as it was, an old street stop again (C11), with what
    /// the drawing cost; as nothing on the stop says where that was, only with its sender's proof
    /// (<see cref="UndoLedger.NeedsProof"/>), which covers all three points. Named by
    /// where it stands and when it was drawn (<see cref="StreetStop.DrawnMs"/>), never by entity ids.
    /// </summary>
    sealed class StreetStopUndo : IUndoKind
    {
        public UndoKind Kind => UndoKind.StreetStop;

        /// <summary>A redrawn stop's old type in its undo: 1 a pole (bus.stop), 2 a shelter (bus.shelter), 0 any other, which a redraw leaves alone. Append only.</summary>
        internal static float TypeCode(string type) => type == "bus.stop" ? 1f : type == "bus.shelter" ? 2f : 0f;

        /// <summary>The type of a <see cref="TypeCode"/>, or null for none to put back.</summary>
        static string TypeOf(float code) => code == 1f ? "bus.stop" : code == 2f ? "bus.shelter" : null;

        public UndoEntry<UndoBuildCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is DrawStreetStopCommand draw && draw.Stop != Entity.Null && (draw.UndoPoints.Length == 1 || draw.UndoPoints.Length == 3)
                ? new UndoEntry<UndoBuildCommand>(UndoKind.StreetStop, 1, now, draw.CostCents,
                    UndoBuildCommand.ForPlaces(UndoKind.StreetStop, builtMs, builtTick, draw.UndoPoints))
                : null;

        public IEnumerable<string> PermissionsIn(UndoBuildCommand undo, EntityManager em)
        {
            yield return undo.Points != null && undo.Points.Length == 3 ? Permissions.TransportFacilities : Permissions.TransportRemove;
        }

        public IEnumerable<float2> PlacesIn(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points != null && undo.Points.Length > 0) yield return undo.Points[0].xz;
            if (undo.Points != null && undo.Points.Length == 3) yield return undo.Points[1].xz; // where a redrawn stop goes back to
        }

        public UndoOutcome Apply(UndoBuildCommand undo, EntityManager em)
        {
            if (undo.Points == null || (undo.Points.Length != 1 && undo.Points.Length != 3)) return default;
            Entity stop = Find(em, undo, out StreetStop drawn);
            if (stop == Entity.Null) return default;
            long refund = NetworkUndo.Refund(new NetworkBuilt { CalendarMs = drawn.DrawnMs, PaidCents = drawn.PaidCents }, undo.Editor, "refund:transport", ProjectTags.ForTransport(Core.Transport.TransportFacilityKind.BusStop));
            if (undo.Points.Length == 1)
            {
                if (LinesCall(em, stop))
                {
                    return UndoOutcome.Refused(Translations.Mark("A line uses it now: remove the line first."));
                }

                TransportEditor.UndoIslandAccess(em, stop); // #1402: a new crossing goes with it
                em.DestroyEntity(stop);
                TransportEditor.Touch(em);
                return new UndoOutcome(1, refund);
            }

            // Drawn again: back where it stood, as an old street stop.
            TransportFacility f = em.GetComponentData<TransportFacility>(stop);
            f.Position = undo.Points[1];
            f.Yaw = undo.Points[2].x;
            if (TypeOf(undo.Points[2].y) is string type && TransportCatalog.Type(type) != null) f.Type = new Unity.Collections.FixedString64Bytes(type);
            f.CostCents = math.max(0L, f.CostCents - drawn.PaidCents);
            em.SetComponentData(stop, f);
            TransportEditor.UndoIslandAccess(em, stop); // #1402
            TransportEditor.ForgetStreetStop(em, stop);
            return new UndoOutcome(1, refund);
        }

        /// <summary>The drawn stop drawn at the undo's millisecond standing at its first point, in persistent-id order.</summary>
        static Entity Find(EntityManager em, UndoBuildCommand undo, out StreetStop drawn)
        {
            drawn = default;
            float3 p = undo.Points[0];
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                if (!em.HasComponent<StreetStop>(e)) continue;
                StreetStop s = em.GetComponentData<StreetStop>(e);
                if (BuildRecords.Undoable(s.DrawnMs, undo.BuiltMs) && BuildRecords.Near(f.Position.x, f.Position.z, p.x, p.z))
                {
                    drawn = s;
                    return e;
                }
            }

            return Entity.Null;
        }

        static bool LinesCall(EntityManager em, Entity stop)
        {
            foreach ((Entity lineEntity, BusLine line) in TransportEditor.Lines(em))
            {
                if (line.Depot == stop) return true;
                if (em.HasBuffer<BusLineStop>(lineEntity))
                {
                    foreach (BusLineStop s in em.GetBuffer<BusLineStop>(lineEntity, true)) if (s.Stop == stop) return true;
                }

                if (em.HasBuffer<BusLineReturnStop>(lineEntity))
                {
                    foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(lineEntity, true)) if (s.Stop == stop) return true;
                }
            }

            return false;
        }
    }
}
