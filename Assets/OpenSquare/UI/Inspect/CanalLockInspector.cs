using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The selected card of a canal lock or weir (issue #842): its lift, its
    /// chambers (a staircase) or flight, and its traffic (boats waiting, in
    /// the chamber, lockings and boats today and yesterday, how long a
    /// locking takes); out of use after a flood or an earthquake, a priced
    /// button repairs it (<see cref="RepairCanalLockCommand"/>). Picked
    /// before the canal around it. <see cref="InspectTarget.Id"/> is the
    /// lock's key (<see cref="Waterworks.LockKey"/>).
    /// </summary>
    public sealed class CanalLockInspector : IInspector
    {
        public static readonly CanalLockInspector Instance = new CanalLockInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>How far from a lock a click on the ground still picks it, metres.</summary>
        const float PickRadius = 30f;

        ISimCommand m_Pending;
        string m_Said;
        long m_SaidFor;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            Waterworks works = WaterworksSession.Current;
            if (works == null || float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 p = ray.GetPoint(groundDistance);
            (WaterCanal canal, int k) = works.LockAt(p.x, p.z, PickRadius);
            if (canal == null) return false;
            target = new InspectTarget(Entity.Null, Waterworks.LockKey(canal.Id, k));

            // In front of the canal's own card (picked at a quarter of a metre), so a click on the lock opens the lock's.
            distance = groundDistance - 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target)
        {
            Waterworks works = WaterworksSession.Current;
            return works != null && Waterworks.IsLockKey(target.Id) && works.Lock(Waterworks.LockCanal(target.Id), Waterworks.LockIndex(target.Id)) != null;
        }

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        // TRANSLATORS: A text in the canal lock inspector. {0} is the max
        static string Minutes(float seconds) => Translations.T("{0} min", Mathf.Max(1, Mathf.RoundToInt(seconds / 60f)));

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Waterworks works = WaterworksSession.Current;
            if (works == null || !Waterworks.IsLockKey(target.Id)) return;
            long id = target.Id;
            int canalId = Waterworks.LockCanal(id), index = Waterworks.LockIndex(id);
            WaterCanal c = works.Canal(canalId);
            CanalLock l = works.Lock(canalId, index);
            if (c == null || l == null) return;
            if (m_SaidFor != id) m_Said = null;
            CollectResult(id);

            string lift = DisplayUnits.Height(l.RiseM);
            if (l.Navigable)
            {
                // TRANSLATORS: "Lock {0} of canal {1}": A heading in the canal lock inspector, beside the ferry icon. {0} is the index; {1} is a value | "Lifts boats {0}": A heading in the canal lock inspector, beside the ferry icon. {0} is the lift
                view.Title(IconKind.Ferry, Translations.T("Lock {0} of canal {1}", index + 1, c.Id), Translations.T("Lifts boats {0}", lift));
            }
            else
            {
                // TRANSLATORS: "Weir {0} of canal {1}": A heading in the canal lock inspector, beside the water icon. {0} is the index; {1} is a value | "Drops the water {0}": A heading in the canal lock inspector, beside the water icon. {0} is the lift
                view.Title(IconKind.Water, Translations.T("Weir {0} of canal {1}", index + 1, c.Id), Translations.T("Drops the water {0}", lift));
            }

            view.GoTo(new float3(l.X, MapSession.GroundHeight(l.X, l.Z), l.Z));
            // TRANSLATORS: A row in a panel in the canal lock inspector, beside the raise icon. {0} is a height; {1} is a height
            view.Row(IconKind.Raise, Translations.T("Upper water {0}, lower water {1}", DisplayUnits.Height(l.Upper), DisplayUnits.Height(l.Lower)));
            if (l.ByHand) view.Row(IconKind.Construction, Translations.T("Placed by hand"), Translations.T("It can be taken out again where the canal stays navigable without it."));
            if (!l.Navigable)
            {
                if (!string.IsNullOrEmpty(m_Said)) view.Note(m_Said);
                return;
            }

            if (l.Staircase)
            {
                // TRANSLATORS: A row in a panel in the canal lock inspector, beside the construction icon. {0} is the chambers; {1} is a height
                view.Row(IconKind.Construction, Translations.T("A staircase of {0} chambers, {1} each", l.Chambers, DisplayUnits.Height(l.ChamberRiseM)),
                    Translations.T("On ground this steep the chambers share their gates: a boat goes straight from one to the next."));
            }
            else if (Waterworks.InFlight(c.Locks, index))
            {
                view.Row(IconKind.Construction, Translations.T("In a flight of locks"), Translations.T("On steep ground the locks stand close together, with short pounds between."));
            }

            float width = CanalLockDesign.ChamberWidthM(Waterworks.WidthAt(c, l.Along));
            // TRANSLATORS: A row in a panel in the canal lock inspector, beside the ruler icon. {0} is a length; {1} is a length
            view.Row(IconKind.Ruler, Translations.T("Chamber {0} by {1}", DisplayUnits.Length(CanalLockDesign.ChamberLengthM(width)), DisplayUnits.Length(width)));

            // TRANSLATORS: A text in the canal lock inspector, beside the ferry icon. Short text: keep the translation short too
            // Its traffic (#842): the boats at it and its lockings.
            view.Section(IconKind.Ferry, Translations.T("Traffic"));
            CanalLockGate gate = CanalLockSession.Gate(canalId, index);
            // TRANSLATORS: A row in a panel in the canal lock inspector, beside the clock icon. {0} is the minutes
            view.Row(IconKind.Clock, Translations.T("A locking takes {0}", Minutes(CanalLockDesign.PassageSeconds(l.RiseM, l.Chambers))),
                Translations.T("Boats in, the gates worked, the chamber filled or emptied, boats out."));
            if (gate != null)
            {
                FactTone busy = gate.Waiting > CanalLockDesign.MaxBoatsPerLocking ? FactTone.Warning : FactTone.Normal;
                // TRANSLATORS: A row in a panel in the canal lock inspector, beside the ferry icon. {0} is the waiting; {1} is the in chamber
                view.Row(IconKind.Ferry, Translations.T("{0} boats waiting, {1} in the chamber", gate.Waiting, gate.InChamber), null, busy);
                // TRANSLATORS: A row in a panel in the canal lock inspector, beside the calendar icon. {0} is the lockings today; {1} is the boats today
                view.Row(IconKind.Calendar, Translations.T("Today: {0} lockings, {1} boats through", gate.LockingsToday, gate.BoatsToday),
                    // TRANSLATORS: A row in a panel in the canal lock inspector, beside the calendar icon. {0} is the lockings yesterday; {1} is the boats yesterday
                    Translations.T("Yesterday: {0} lockings, {1} boats through", gate.LockingsYesterday, gate.BoatsYesterday));
                if (gate.Working)
                {
                    view.Row(gate.ChamberUp ? IconKind.Lower : IconKind.Raise,
                        // TRANSLATORS: "Emptying: {0} left": A row in a panel in the canal lock inspector, beside the lower icon. {0} is the minutes | "Filling: {0} left": A row in a panel in the canal lock inspector, beside the lower icon. {0} is the minutes
                        gate.ChamberUp ? Translations.T("Emptying: {0} left", Minutes(gate.LeftSeconds)) : Translations.T("Filling: {0} left", Minutes(gate.LeftSeconds)));
                }
            }

            // TRANSLATORS: A row in a panel in the canal lock inspector, beside the water icon. {0} is a volume
            // Its water (#842): each locking draws a chamber from the upper pound; the canal's source must give it.
            view.Row(IconKind.Water, Translations.T("Each locking uses {0} of water", DisplayUnits.Volume(Waterworks.LockingWaterM3(c, l))),
                Translations.T("The chamber's area times the lift, let down from the upper pound to the lower."));
            if (Waterworks.IsShort(c))
            {
                // TRANSLATORS: A row in a panel in the canal lock inspector, beside the warning icon. {0} is a volume; {1} is a volume
                view.Row(IconKind.Warning, Translations.T("The canal is short of water: its locks use {0} a day, the water it fills from gives {1}",
                    DisplayUnits.Volume(Waterworks.NavigationDemandM3s(c) * 86_400d), DisplayUnits.Volume(c.SupplyM3s * 86_400d)), null, FactTone.Warning);
            }

            // Short of water, a locking waits until the pounds hold its chamber again (#842).
            if (gate != null && gate.WaitingForWater)
            {
                // TRANSLATORS: A row in a panel in the canal lock inspector, beside the clock icon. {0} is the minutes
                view.Row(IconKind.Clock, Translations.T("Waiting for water: about {0}", Minutes(gate.WaterWaitSeconds)),
                    Translations.T("The pounds hold too little water for the next locking; the boats wait until the canal's source fills them."), FactTone.Warning);
            }

            if (!c.Open) view.Row(IconKind.Ban,Translations.T("The canal is closed: no boat comes."), null, FactTone.Warning);

            // Out of use (#842): a flood or an earthquake; repaired for a share of its cost.
            if (l.Damaged)
            {
                string why = l.Damage == CanalLockDamage.Flood ? Translations.T("Out of use: flood water drowned its gear")
                    : l.Damage == CanalLockDamage.Shaking ? Translations.T("Out of use: cracked by an earthquake")
                    : Translations.T("Out of use: wrecked by a disaster");
                VisualElement row = view.Row(IconKind.Critical, why, Translations.T("No boat passes until it is repaired."), FactTone.Bad);
                row.Add(Ui.Box("os-grow"));
                string price = c.StateOwned ? string.Empty : " " + Money(LockDamage.RepairCents(em, canalId, index));
                // TRANSLATORS: A button label in the canal lock inspector. Short text: keep the translation short too
                var repair = Ui.Plain(new Button(() => Send(new RepairCanalLockCommand(canalId, index), id)) { text = Translations.T("Repair") + price });
                row.Add(repair);
            }

            if (!string.IsNullOrEmpty(m_Said)) view.Note(m_Said);
        }

        void Send(ISimCommand command, long target)
        {
            SentCommands.Send(command);
            m_Pending = command;
            m_SaidFor = target;
            m_Said = null;
        }

        void CollectResult(long target)
        {
            if (m_Pending == null || m_SaidFor != target) return;
            if (SentCommands.Result(m_Pending) is RepairCanalLockCommand r && (r.Reason != null || r.Repaired))
            {
                // TRANSLATORS: A text in the canal lock inspector. Short text: keep the translation short too
                m_Said = r.Reason != null ? Translations.T(r.Reason) : Translations.T("Repaired.") + (r.CostCents > 0 ? " " + Money(r.CostCents) : string.Empty);
                m_Pending = null;
            }
        }
    }
}
