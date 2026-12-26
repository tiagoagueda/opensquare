using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>A stop that stands already, as the line wizard may use it (issue #715).</summary>
    public struct WizardPlace
    {
        /// <summary>Its key, above 0.</summary>
        public long Key;
        public float3 At;

        /// <summary>Whether vehicles call at it from either way: a central platform, a station, bays off the street.</summary>
        public bool EitherSide;

        /// <summary>Whether vehicles keep to the other side in its street than on the map (#1729): their doors open on that one there.</summary>
        public bool OtherSide;
    }

    /// <summary>One stop of a proposed line (issue #715): one that stands (<see cref="Key"/> above 0) or a new one.</summary>
    public struct WizardStop
    {
        public long Key;

        /// <summary>Where it stands or would stand.</summary>
        public float3 At;

        /// <summary>For a new one, the point it is placed for: it snaps to the kerb from there.</summary>
        public float3 Cursor;

        /// <summary>Metres along the way it is on, from that way's start.</summary>
        public float Along;

        /// <summary>The player put it here (dragged or added): it stays when the way changes.</summary>
        public bool Pinned;

        public readonly bool IsNew => Key == 0;
    }

    /// <summary>What the player changed of a proposal (issue #715), kept while the way changes.</summary>
    public sealed class WizardEdits
    {
        /// <summary>Stops the player dragged or added, each way.</summary>
        public readonly List<WizardStop> Out = new List<WizardStop>();
        public readonly List<WizardStop> Back = new List<WizardStop>();

        /// <summary>Where the player dropped a stop: the one there is not used (<see cref="LineWizard.DropMetres"/>), and none takes its place.</summary>
        public readonly List<float2> Dropped = new List<float2>();

        /// <summary>The same for the way back alone. A stop dropped on the way out takes the one across the street with it.</summary>
        public readonly List<float2> DroppedBack = new List<float2>();

        public void Clear()
        {
            Out.Clear();
            Back.Clear();
            Dropped.Clear();
            DroppedBack.Clear();
        }
    }

    /// <summary>The stops of a proposed line, out and back (issue #715).</summary>
    public sealed class LineProposal
    {
        public readonly List<WizardStop> Out = new List<WizardStop>();

        /// <summary>The stops of the way back, from the far end to the first stop; empty when the line has no row of its own (rail: the same stations).</summary>
        public readonly List<WizardStop> Back = new List<WizardStop>();

        /// <summary>Stretches of the way out, metres along it, with no station where one was due (rail only builds none).</summary>
        public readonly List<(float from, float to)> Missing = new List<(float from, float to)>();

        public int NewStops
        {
            get
            {
                int n = 0;
                foreach (WizardStop s in Out) if (s.IsNew) n++;
                foreach (WizardStop s in Back) if (s.IsNew && !Out.Exists(o => o.IsNew && LineWizard.Same(o, s))) n++;
                return n;
            }
        }
    }

    /// <summary>
    /// The line wizard's choice of stops (issue #715). Given the way a line's vehicles go out and back, the stops
    /// that stand near it and how far apart its kind of line stops, it keeps the stops that serve the line's side of
    /// the street and fills the gaps with new ones. A new stop slides along the kerb to the nearest place that may
    /// have one, and is left out when there is none. Railways only use stations that stand; where one is missing it
    /// says so. Plain logic: the same input gives the same stops.
    /// </summary>
    public static class LineWizard
    {
        /// <summary>A stop this near the way is on it.</summary>
        public const float OnWayMetres = 30f;

        /// <summary>A stop up to this far from the way is used where one is due: the way then goes by it.</summary>
        public const float NearWayMetres = 120f;

        /// <summary>How far along the way a new stop may slide, and an existing one be from where one is due.</summary>
        public const float SlideMetres = 80f;
        public const float SlideStep = 10f;

        /// <summary>Stops closer than this share of the spacing are one too many.</summary>
        public const float ClosestShare = 0.4f;

        /// <summary>How far along the way back a stop may be from the one across the street.</summary>
        public const float PairMetres = 120f;

        /// <summary>No stop is proposed this near one the player dropped.</summary>
        public const float DropMetres = 60f;

        /// <summary>Two directions whose dot product is above this go the same way; below minus this, opposite ways.</summary>
        const float OneWay = 0.7f;

        /// <summary>Stops a proposed line has at most, each way.</summary>
        public const int MaxStops = 60;

        /// <summary>Where a stop could stand for a point on the way, travelling in <paramref name="direction"/> (x, z): false when none may.</summary>
        public delegate bool StandsAt(float3 onWay, float2 direction, out float3 at, out float3 cursor);

        /// <summary>How far apart a line of a system stops, metres: its own figure, or four fifths of the walk to its stops.</summary>
        public static float SpacingOf(TransitSystem system) =>
            system == null ? 400f : system.StopSpacingMetres > 0f ? system.StopSpacingMetres : math.max(100f, system.WalkReachMetres * 0.8f);

        public static bool Same(in WizardStop a, in WizardStop b) =>
            a.Key > 0 || b.Key > 0 ? a.Key == b.Key : math.distance(a.At.xz, b.At.xz) < 2f;

        /// <summary>
        /// The stops of a line whose vehicles go along <paramref name="way"/> and return along <paramref name="back"/>
        /// (null: no row for the way back). <paramref name="reuseOnly"/> builds none (railways and coaches);
        /// <paramref name="leftHand"/> is where vehicles keep to the left, so doors open on that side.
        /// </summary>
        public static LineProposal Propose(IReadOnlyList<float3> way, IReadOnlyList<float3> back, IReadOnlyList<WizardPlace> places, float spacing, bool reuseOnly,
            bool leftHand, StandsAt stands, WizardEdits edits = null)
        {
            var proposal = new LineProposal();
            if (way == null || way.Count < 2) return proposal;
            spacing = math.max(50f, spacing);
            places ??= Array.Empty<WizardPlace>();
            var path = new WayMeasure(way);
            proposal.Out.AddRange(Row(path, places, spacing, reuseOnly, leftHand, stands, edits, proposal.Missing));
            if (back != null && back.Count >= 2 && !reuseOnly && proposal.Out.Count > 0)
            {
                proposal.Back.AddRange(BackRow(new WayMeasure(back), path, proposal.Out, places, spacing, leftHand, stands, edits));
                // One stop is no way back: the line then finds its own (#1321).
                if (proposal.Back.Count < 2) proposal.Back.Clear();
            }

            return proposal;
        }

        static List<WizardStop> Row(WayMeasure path, IReadOnlyList<WizardPlace> places, float spacing, bool reuseOnly, bool leftHand, StandsAt stands, WizardEdits edits,
            List<(float from, float to)> missing)
        {
            float closest = spacing * ClosestShare;
            var row = new List<WizardStop>();
            Pins(row, path, edits?.Out);

            // The stops that stand on the way: the ones at its ends first, then the rest in order.
            var on = new List<WizardStop>();
            var near = new List<(WizardStop stop, float away)>();
            foreach (WizardPlace place in places)
            {
                if (IsDropped(edits?.Dropped, place.At.xz)) continue;
                float along = path.Project(place.At.xz, out float away, out float side);
                if (away > (reuseOnly ? OnWayMetres * 2f : NearWayMetres)) continue;
                var stop = new WizardStop { Key = place.Key, At = place.At, Cursor = place.At, Along = along };
                if (away > (reuseOnly ? OnWayMetres * 2f : OnWayMetres)) near.Add((stop, away));
                else if (place.EitherSide || reuseOnly || RightSide(side, leftHand != place.OtherSide)) on.Add(stop);
            }

            on.Sort(ByAlong);
            near.Sort((a, b) => a.away != b.away ? a.away.CompareTo(b.away) : a.stop.Key.CompareTo(b.stop.Key));
            float end = math.min(closest, path.Length * 0.25f);
            Offer(row, First(on, s => s.Along <= end), closest);
            Offer(row, Last(on, s => s.Along >= path.Length - end), closest);
            foreach (WizardStop s in on) Offer(row, s, closest);

            if (reuseOnly)
            {
                row.Sort(ByAlong);
                float at = 0f;
                foreach (WizardStop s in row)
                {
                    if (s.Along - at > spacing * 1.5f) missing?.Add((at, s.Along));
                    at = s.Along;
                }

                if (path.Length - at > spacing * 1.5f) missing?.Add((at, path.Length));
                return row;
            }

            // A stop at each end, then the gaps.
            if (!row.Exists(s => s.Along <= end)) Fill(row, path, 0f, near, spacing, stands, edits?.Dropped);
            if (!row.Exists(s => s.Along >= path.Length - end)) Fill(row, path, path.Length, near, spacing, stands, edits?.Dropped);
            row.Sort(ByAlong);
            var held = new List<WizardStop>(row);
            for (int i = 0; i + 1 < held.Count; i++)
            {
                float gap = held[i + 1].Along - held[i].Along;
                int more = (int)math.round(gap / spacing) - 1;
                for (int k = 1; k <= more && row.Count < MaxStops; k++) Fill(row, path, held[i].Along + gap * k / (more + 1), near, spacing, stands, edits?.Dropped);
            }

            row.Sort(ByAlong);
            return row;
        }

        /// <summary>The stops of the way back: across the street from those of the way out, and more where it takes a longer way round.</summary>
        static List<WizardStop> BackRow(WayMeasure back, WayMeasure path, List<WizardStop> row, IReadOnlyList<WizardPlace> places, float spacing, bool leftHand, StandsAt stands, WizardEdits edits)
        {
            float closest = spacing * ClosestShare;
            var result = new List<WizardStop>();
            Pins(result, back, edits?.Back);
            var on = new List<WizardStop>();
            foreach (WizardPlace place in places)
            {
                if (IsDropped(edits?.DroppedBack, place.At.xz)) continue;
                float along = back.Project(place.At.xz, out float away, out float side);
                if (away <= OnWayMetres && (place.EitherSide || RightSide(side, leftHand != place.OtherSide))) on.Add(new WizardStop { Key = place.Key, At = place.At, Cursor = place.At, Along = along });
            }

            on.Sort(ByAlong);
            var bothWays = new HashSet<long>();
            foreach (WizardPlace place in places) if (place.EitherSide) bothWays.Add(place.Key);
            var none = new List<(WizardStop stop, float away)>();
            for (int i = row.Count - 1; i >= 0 && result.Count < MaxStops; i--)
            {
                WizardStop pair = row[i];
                float along = back.Project(pair.At.xz, out float away, out _), beside = along;
                // Vehicles that go on past the last stop to turn round start back along its own kerb: its pair is across the street, where they come by again.
                float2 outwards = path.Direction(pair.Along);
                bool turned = !bothWays.Contains(pair.Key) && math.dot(back.Direction(along), outwards) > OneWay &&
                              back.ProjectAgainst(pair.At.xz, outwards, OnWayMetres, out along);
                // Then only where they come back by, not on the stretch before they turn round.
                bool ComesBy(float2 direction) => math.dot(direction, outwards) < 0f;
                bool Across(float3 onWay, float2 direction, out float3 at, out float3 cursor)
                {
                    at = cursor = onWay;
                    return ComesBy(direction) && stands(onWay, direction, out at, out cursor);
                }

                if (away > OnWayMetres * 2f || result.Exists(s => math.abs(s.Along - along) < closest)) continue;
                int own = turned ? -1 : on.FindIndex(s => s.Key == pair.Key && pair.Key > 0);
                int best = own;
                for (int k = 0; k < on.Count && own < 0; k++)
                {
                    if (turned && !ComesBy(back.Direction(on[k].Along))) continue;
                    float metres = math.abs(on[k].Along - along);
                    if (metres <= PairMetres && !Has(result, on[k]) && (best < 0 || metres < math.abs(on[best].Along - along))) best = k;
                }

                if (best >= 0) Offer(result, on[best], closest * 0.5f);
                else
                {
                    int had = result.Count;
                    Fill(result, back, along, none, spacing, turned && stands != null ? Across : stands, edits?.DroppedBack);
                    // No room across the street: the one stop serves both ways, unless the player took the way back's away.
                    if (turned && result.Count == had && !(edits?.DroppedBack.Exists(d => math.distance(d, back.At(along).xz) < spacing * 0.5f) ?? false))
                    {
                        pair.Along = beside;
                        pair.Pinned = false;
                        Offer(result, pair, closest * 0.5f);
                    }
                }
            }

            // Where the way back is longer (one-way streets), stops of its own.
            result.Sort(ByAlong);
            var held = new List<WizardStop>(result);
            for (int i = 0; i + 1 < held.Count; i++)
            {
                float gap = held[i + 1].Along - held[i].Along;
                float a = path.Project(held[i].At.xz, out _, out _), b = path.Project(held[i + 1].At.xz, out _, out _);
                if (gap < math.abs(a - b) + spacing) continue;
                int more = (int)math.round(gap / spacing) - 1;
                for (int k = 1; k <= more && result.Count < MaxStops; k++)
                {
                    float along = held[i].Along + gap * k / (more + 1);
                    WizardStop there = Nearest(on, along, SlideMetres);
                    if (there.Key > 0 && !Has(result, there)) Offer(result, there, closest);
                    else Fill(result, back, along, none, spacing, stands, edits?.DroppedBack);
                }
            }

            result.Sort(ByAlong);
            return result;
        }

        /// <summary>Puts a stop about <paramref name="along"/> the way: one standing near by, else a new one where it may stand; none when neither.</summary>
        static void Fill(List<WizardStop> row, WayMeasure path, float along, List<(WizardStop stop, float away)> near, float spacing, StandsAt stands, List<float2> dropped)
        {
            float closest = spacing * ClosestShare;
            // The player took the stop due here away: no other takes its place.
            if (dropped != null && dropped.Exists(d => math.distance(d, path.At(along).xz) < spacing * 0.5f)) return;
            foreach ((WizardStop stop, float _) in near)
            {
                if (math.abs(stop.Along - along) > SlideMetres || Has(row, stop) || row.Exists(s => math.abs(s.Along - stop.Along) < closest)) continue;
                row.Add(stop);
                return;
            }

            if (stands == null) return;
            float slide = math.min(SlideMetres, closest);
            for (float d = 0f; d <= slide + 0.01f; d += SlideStep)
            {
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    float at = along + d * sign;
                    if (at < 0f || at > path.Length || (d == 0f && sign < 0)) continue;
                    if (IsDropped(dropped, path.At(at).xz)) continue;
                    if (!stands(path.At(at), path.Direction(at), out float3 place, out float3 cursor)) continue;
                    // Never doubled up with one of the row, nor right beside a stop that stands.
                    if (IsDropped(dropped, place.xz) || row.Exists(s => math.distance(s.At.xz, place.xz) < 10f)) continue;
                    row.Add(new WizardStop { At = place, Cursor = cursor, Along = at });
                    return;
                }
            }
        }

        static void Pins(List<WizardStop> row, WayMeasure path, List<WizardStop> pins)
        {
            if (pins == null) return;
            foreach (WizardStop pin in pins)
            {
                WizardStop p = pin;
                p.Along = path.Project(p.At.xz, out _, out _);
                p.Pinned = true;
                if (!Has(row, p)) row.Add(p);
            }
        }

        static void Offer(List<WizardStop> row, WizardStop? stop, float closest)
        {
            if (!(stop is WizardStop s) || Has(row, s)) return;
            foreach (WizardStop o in row) if (math.abs(o.Along - s.Along) < closest) return;
            if (row.Count < MaxStops) row.Add(s);
        }

        static bool Has(List<WizardStop> row, WizardStop stop) => row.Exists(s => Same(s, stop));

        static WizardStop Nearest(List<WizardStop> on, float along, float reach)
        {
            WizardStop best = default;
            float most = reach;
            foreach (WizardStop s in on)
            {
                float metres = math.abs(s.Along - along);
                if (metres > most) continue;
                most = metres;
                best = s;
            }

            return best;
        }

        static WizardStop? First(List<WizardStop> list, Predicate<WizardStop> accept)
        {
            int i = list.FindIndex(accept);
            return i >= 0 ? list[i] : (WizardStop?)null;
        }

        static WizardStop? Last(List<WizardStop> list, Predicate<WizardStop> accept)
        {
            int i = list.FindLastIndex(accept);
            return i >= 0 ? list[i] : (WizardStop?)null;
        }

        static int ByAlong(WizardStop a, WizardStop b) => a.Along != b.Along ? a.Along.CompareTo(b.Along) : a.Key.CompareTo(b.Key);

        static bool IsDropped(List<float2> dropped, float2 at)
        {
            if (dropped == null) return false;
            foreach (float2 d in dropped) if (math.distance(d, at) < DropMetres) return true;
            return false;
        }

        /// <summary>Whether a stop <paramref name="side"/> metres right of the way is where the doors open; a stop in the middle always is.</summary>
        public static bool RightSide(float side, bool leftHand) => leftHand ? side < 1f : side > -1f;
    }

    /// <summary>A way measured from its start: places along it by metres, and points projected on it (x, z).</summary>
    public sealed class WayMeasure
    {
        readonly IReadOnlyList<float3> m_Points;
        readonly float[] m_Along;

        public float Length => m_Along.Length == 0 ? 0f : m_Along[m_Along.Length - 1];

        public WayMeasure(IReadOnlyList<float3> points)
        {
            m_Points = points;
            m_Along = new float[points.Count];
            for (int i = 1; i < points.Count; i++) m_Along[i] = m_Along[i - 1] + math.distance(points[i - 1].xz, points[i].xz);
        }

        int PieceAt(float along)
        {
            int i = Array.BinarySearch(m_Along, along);
            if (i < 0) i = ~i - 1;
            i = math.clamp(i, 0, m_Points.Count - 2);
            // Past pieces of no length.
            while (i < m_Points.Count - 2 && m_Along[i + 1] <= m_Along[i]) i++;
            while (i > 0 && m_Along[i + 1] <= m_Along[i]) i--;
            return i;
        }

        public float3 At(float along)
        {
            along = math.clamp(along, 0f, Length);
            int i = PieceAt(along);
            float piece = m_Along[i + 1] - m_Along[i];
            return piece > 0f ? math.lerp(m_Points[i], m_Points[i + 1], (along - m_Along[i]) / piece) : m_Points[i];
        }

        /// <summary>The way travelled at a place, a unit vector (x, z).</summary>
        public float2 Direction(float along)
        {
            int i = PieceAt(math.clamp(along, 0f, Length));
            return math.normalizesafe(m_Points[i + 1].xz - m_Points[i].xz, new float2(0f, 1f));
        }

        /// <summary>Metres along the way of its nearest point to <paramref name="p"/>, with how far it is and how far to the right of travel (left below 0).</summary>
        public float Project(float2 p, out float away, out float side)
        {
            away = float.MaxValue;
            side = 0f;
            float along = 0f;
            for (int i = 0; i + 1 < m_Points.Count; i++)
            {
                float2 a = m_Points[i].xz, d = m_Points[i + 1].xz - a;
                float square = math.lengthsq(d);
                if (square <= 0f) continue;
                float t = math.saturate(math.dot(p - a, d) / square);
                float2 off = p - (a + d * t);
                float metres = math.length(off);
                if (metres >= away) continue;
                away = metres;
                along = m_Along[i] + t * (m_Along[i + 1] - m_Along[i]);
                float2 along2 = math.normalizesafe(d);
                side = math.dot(off, new float2(along2.y, -along2.x));
            }

            return along;
        }

        /// <summary>
        /// As <see cref="Project"/>, of the parts travelled against <paramref name="heading"/> (x, z) only: false, and
        /// <paramref name="along"/> the nearest place of any, when none is within <paramref name="reach"/> metres.
        /// </summary>
        public bool ProjectAgainst(float2 p, float2 heading, float reach, out float along)
        {
            along = Project(p, out _, out _);
            bool found = false;
            for (int i = 0; i + 1 < m_Points.Count; i++)
            {
                float2 a = m_Points[i].xz, d = m_Points[i + 1].xz - a;
                float square = math.lengthsq(d);
                if (square <= 0f || math.dot(math.normalizesafe(d), heading) >= -0.7f) continue;
                float t = math.saturate(math.dot(p - a, d) / square);
                float metres = math.distance(p, a + d * t);
                if (metres > reach) continue;
                reach = metres;
                along = m_Along[i] + t * (m_Along[i + 1] - m_Along[i]);
                found = true;
            }

            return found;
        }
    }

    /// <summary>What a proposed line takes and costs (issue #715), from its way and stops before it is built.</summary>
    public sealed class WizardFigures
    {
        public double RoundKm;
        public double RoundSeconds;
        public int Vehicles;
        public long StopsCents;
        public long VehiclesCents;

        /// <summary>Riders a weekday whose fares would cover it; -1 with free travel.</summary>
        public long BreakEvenRiders;

        public FleetEstimate Estimate;

        public long TotalCents => StopsCents + VehiclesCents;

        /// <summary>
        /// The figures of a round of <paramref name="metres"/> driven in <paramref name="seconds"/> with <paramref name="calls"/>
        /// stops. As many vehicles as the timetable's busiest hours take, no more than <paramref name="freeBays"/>
        /// (<paramref name="vehicles"/> above 0: the player's number); those idle in the fleet need not be bought.
        /// </summary>
        public static WizardFigures Of(TransitVehicleType type, double metres, double seconds, int calls, Timetable timetable, int freeBays, int vehicles, int idle, long stopsCents, long fareCents)
        {
            var geometry = new LineGeometry { Mode = type.Mode, RoundKm = metres / 1000.0, DrivingSeconds = seconds, Calls = calls, Termini = 2 };
            FleetEstimate estimate = FleetEstimate.For(type, geometry, timetable ?? Timetable.UrbanDefault());
            int run = vehicles > 0 ? vehicles : Math.Max(1, estimate.Vehicles);
            run = Math.Max(1, Math.Min(run, freeBays));
            return new WizardFigures
            {
                RoundKm = geometry.RoundKm, RoundSeconds = estimate.CycleSeconds, Vehicles = run, StopsCents = stopsCents,
                VehiclesCents = type.PurchaseCents * Math.Max(0, run - idle), Estimate = estimate,
                BreakEvenRiders = LineDayReport.BreakEvenRidersPerWeekday(estimate, fareCents),
            };
        }
    }
}
