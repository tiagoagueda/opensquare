using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transport;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Traffic
{
    // Lorries seen at a firm's own bay while they are worked (#943, #1358, #1365): the timber lorries, the livestock lorries, and any
    // other sent as a model of its own that has something to show for it. A bay is a number of the firm's (Deliveries.BaysFor), not a place, so they
    // are shown beside the road at the firm. Display only: nothing here is on the road, changes when goods arrive, or is saved.
    public sealed partial class TrafficFreightCarrier
    {
        /// <summary>A lorry unloading at the buyer's own bay: its trip is over, so the traffic no longer has it.</summary>
        sealed class BayLorry
        {
            public string Asset;
            public float Share;
            public MapPoint At;

            /// <summary>The ticks its unloading runs from (when a bay is free) and to.</summary>
            public ulong From, To;
            public int Slot;

            /// <summary>The lane it stands beside, on the network the carrier follows, and the firm's point along it.</summary>
            public int Lane;
            public float Along;
        }

        readonly List<BayLorry> m_AtBays = new();

        /// <summary>
        /// Whether a model (its full id) shows a lorry being worked, by its load stages, doors, ramp or crane
        /// (<see cref="LorryLoads.ShowsWork"/>); set by the view, which has the models. Null (no view): every lorry sent as a model
        /// of its own does. It decides only what is shown.
        /// </summary>
        public Func<string, bool> ShowsWork { get; set; }

        /// <summary>The model the lorry of <paramref name="profile"/> stands at a bay as: the one it drives as, when it has one of its own that shows the work; null when it is not shown there.</summary>
        string StandsAs(AgentProfile profile) => profile.AssetKey != null && (ShowsWork == null || ShowsWork(profile.AssetKey)) ? profile.AssetKey : null;

        /// <summary>A lorry standing beside the road at a firm while it is unloaded there (#1358).</summary>
        public readonly struct Unloading
        {
            /// <summary>The firm's place; the lane the lorry stands beside and how far along it its front is; how far through the unloading it is (0 to 1); its model and its share of a full load as it came.</summary>
            public readonly MapPoint At;
            public readonly int Lane;
            public readonly float Along;
            public readonly float Progress;
            public readonly string Asset;
            public readonly float Share;

            public Unloading(MapPoint at, int lane, float along, float progress, string asset, float share)
            {
                At = at;
                Lane = lane;
                Along = along;
                Progress = progress;
                Asset = asset;
                Share = share;
            }
        }

        /// <summary>
        /// The lorries being unloaded at firms' own bays at <paramref name="tick"/> (#1358), at most
        /// <see cref="LorryLoads.BaySlots"/> at a firm with those that load there. One that waits for a bay is not shown
        /// until it has it. Display only: a loaded game has none until its next arrivals.
        /// </summary>
        public void UnloadingLorries(ulong tick, List<Unloading> into)
        {
            foreach (BayLorry l in m_AtBays)
            {
                if (tick < l.From || tick >= l.To) continue;
                into.Add(new Unloading(l.At, l.Lane, l.Along + LorryLoads.SlotAlong(l.Slot), LorryLoads.Progress(tick, l.From, l.To), l.Asset, l.Share));
            }
        }

        /// <summary>A lorry just sent: one that shows its work (<see cref="StandsAs"/>) gets its place beside the road for its loading, from its start to the tick it leaves.</summary>
        void StandToLoad(int agent, Vehicle v, int lane, float along)
        {
            v.Asset = StandsAs(m_Bound.Agents[agent].Profile);
            if (v.Asset == null) return;
            ulong leaves = m_Bound.Agents[agent].DepartTick;
            v.BaySlot = FreeSlot(v.Origin, v.LoadFrom, leaves, lane, along);
            v.Leaves = leaves;
        }

        /// <summary>A lorry whose trip ended is unloaded from <paramref name="from"/> to <paramref name="to"/>: one that shows its work, at a firm's own bay, is shown meanwhile, as the model it drove as (<paramref name="profile"/>), where there is a place for it.</summary>
        void StandToUnload(Vehicle v, AgentProfile profile, ulong from, ulong to)
        {
            if (v.ToFirm < 0 || BayKindOf(v.ToFirm, v.LinkId) == BayKind.Kerbside) return;
            string asset = StandsAs(profile);
            if (asset == null) return;
            ulong now = m_Bound.Tick;
            m_AtBays.RemoveAll(l => l.To <= now);
            var lorry = new BayLorry { Asset = asset, Share = LorryLoads.Share(v.Load.Vehicle, v.Load.MassKg), At = v.To, From = from, To = to };
            if (!FindLane(lorry)) return;
            lorry.Slot = FreeSlot(lorry.At, from, to, lorry.Lane, lorry.Along);
            if (lorry.Slot >= 0) m_AtBays.Add(lorry);
        }

        /// <summary>The first place beside the road at <paramref name="at"/> that no lorry loading or unloading there has at any time between the two ticks; -1 when all are taken.</summary>
        int FreeSlot(MapPoint at, ulong from, ulong to, int lane, float along)
        {
            int taken = 0;
            foreach (BayLorry l in m_AtBays)
            {
                if (l.At.Equals(at) && l.From < to && from < l.To) taken |= 1 << l.Slot;
            }

            foreach (Vehicle v in m_InTransit.Values)
            {
                if (v.BaySlot >= 0 && v.Origin.Equals(at) && v.LoadFrom < to && from < v.Leaves) taken |= 1 << v.BaySlot;
            }

            return LorryLoads.FreeSlot(taken, along, m_Bound.Network.LengthOf(lane));
        }

        /// <summary>Finds the lane nearest its firm, as the trips there do; false when there is none.</summary>
        bool FindLane(BayLorry l) =>
            m_Locator != null && m_Locator.TryNearest(new float2(l.At.X, l.At.Z), TravelMode.Car, MaxAccessMetres, out l.Lane, out l.Along, out _);

        /// <summary>Whether a lorry finds a road from a place, within <see cref="MaxAccessMetres"/>; true while the roads are not known yet (a game just loaded).</summary>
        public bool HasRoad(MapPoint at) =>
            m_Locator == null || m_Bound != m_Sim() || m_Locator.TryNearest(new float2(at.X, at.Z), TravelMode.Car, MaxAccessMetres, out int _, out float _, out _);

        /// <summary>After a road edit the lorries at the bays stand beside the new road; one that has no room there any more is shown no longer.</summary>
        void MoveBays() => m_AtBays.RemoveAll(l => !FindLane(l) || !LorryLoads.SlotFits(l.Slot, l.Along, m_Bound.Network.LengthOf(l.Lane)));
    }
}
