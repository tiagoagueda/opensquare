using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;

namespace OpenSquare.Core.Utilities
{
    /// <summary>What a street lays under it of one utility, for the plans below.</summary>
    public readonly struct StreetModule
    {
        public readonly UtilityKind Kind;
        public readonly ushort Rating;

        public StreetModule(UtilityKind kind, ushort rating)
        {
            Kind = kind;
            Rating = rating;
        }
    }

    /// <summary>One street segment as the plans see it: a stable key, where it runs, and what lies under it.</summary>
    public sealed class StreetPiece
    {
        /// <summary>Stable and unique (the road's persistent order key), so a plan comes out the same on every machine.</summary>
        public ulong Key;

        /// <summary>The two junctions it joins, as numbers (stable too).</summary>
        public int NodeA, NodeB;

        public float Length;

        /// <summary>Five points along it (x, z), the ends and the middle among them, for the area test.</summary>
        public float[] Xs = Array.Empty<float>();
        public float[] Zs = Array.Empty<float>();

        /// <summary>A street the plans may lay under: not a railway or tram track, a landmark's deck, or a tunnel.</summary>
        public bool Eligible = true;

        public List<StreetModule> Modules = new List<StreetModule>();

        public bool Has(UtilityKind kind, ushort rating)
        {
            foreach (StreetModule m in Modules)
            {
                if (m.Kind == kind && m.Rating == rating) return true;
            }

            return false;
        }

        /// <summary>Whether it carries the kind at that size, or at any when <paramref name="rating"/> is 0.</summary>
        public bool Carries(UtilityKind kind, ushort rating) => rating == 0 ? HasKind(kind) : Has(kind, rating);

        public bool HasKind(UtilityKind kind)
        {
            foreach (StreetModule m in Modules)
            {
                if (m.Kind == kind) return true;
            }

            return false;
        }
    }

    /// <summary>One utility to lay in an area: its kind and rating, as the tool has it selected.</summary>
    public readonly struct MainsWanted
    {
        public readonly UtilityKind Kind;
        public readonly ushort Rating;

        public MainsWanted(UtilityKind kind, ushort rating)
        {
            Kind = kind;
            Rating = rating;
        }
    }

    /// <summary>A module to lay under (or take from) one street.</summary>
    public readonly struct MainsLay
    {
        public readonly ulong Key;
        public readonly UtilityKind Kind;
        public readonly ushort Rating;

        public MainsLay(ulong key, UtilityKind kind, ushort rating)
        {
            Key = key;
            Kind = kind;
            Rating = rating;
        }
    }

    /// <summary>
    /// Lays power and water along every street of a drawn area in one action (issue #739): which
    /// streets, in which order, and how many at most. A street already carrying the utility (at any
    /// rating: the bigger main stays) is left alone, and so is one the plans may not lay under. Pure,
    /// so it is tested in .NET; the command applies each piece the way the one-street command does.
    /// </summary>
    public static class MainsFill
    {
        /// <summary>The most streets one action lays under (the same bound as an area bulldoze).</summary>
        public const int MaxStreets = AreaSelection.MaxItems;

        /// <summary>Whether every sample point of the street is inside the rectangle: a street half in is left for another drag.</summary>
        public static bool Wholly(in AreaSelection area, StreetPiece piece)
        {
            int n = Math.Min(piece.Xs.Length, piece.Zs.Length);
            if (n == 0) return false;
            for (int i = 0; i < n; i++)
            {
                if (!area.Contains(piece.Xs[i], piece.Zs[i])) return false;
            }

            return true;
        }

        /// <summary>
        /// What to lay, in street-key order, at most <see cref="MaxStreets"/>; <paramref name="leftOut"/> are over that.
        /// With <paramref name="add"/> false, the streets that carry the kind, to take it out.
        /// </summary>
        public static List<MainsLay> Plan(IReadOnlyList<StreetPiece> streets, in AreaSelection area, IReadOnlyList<MainsWanted> wanted, bool add, out int leftOut)
        {
            var inside = new List<StreetPiece>();
            foreach (StreetPiece s in streets)
            {
                if (s.Eligible && Wholly(area, s)) inside.Add(s);
            }

            inside.Sort((a, b) => a.Key.CompareTo(b.Key));
            var plan = new List<MainsLay>();
            leftOut = 0;
            foreach (MainsWanted w in wanted)
            {
                foreach (StreetPiece s in inside)
                {
                    bool has = s.HasKind(w.Kind);
                    if (add == has) continue;
                    if (plan.Count >= MaxStreets)
                    {
                        leftOut++;
                        continue;
                    }

                    plan.Add(new MainsLay(s.Key, w.Kind, w.Rating));
                }
            }

            return plan;
        }
    }

    /// <summary>
    /// Links a building to the nearest network in one click (issue #697): from the street it fronts,
    /// the streets to lay a main or cable under to reach the nearest street that already carries it.
    /// Pure and deterministic (ties go to the lower key), so it is tested in .NET.
    /// </summary>
    public static class ConnectPlan
    {
        /// <summary>The most streets one link lays under, so one click never digs half the map.</summary>
        public const int MaxStreets = 40;

        /// <summary>The utilities that do not reach a building at all, in the order its card lists them: electricity, water, sewers.</summary>
        public static List<UtilityKind> Missing(PowerService power, WaterService water, DrainService sewage)
        {
            var kinds = new List<UtilityKind>();
            if (power == PowerService.NotConnected) kinds.Add(UtilityKind.Power);
            if (water == WaterService.NotConnected) kinds.Add(UtilityKind.Water);
            if (sewage == DrainService.NotConnected) kinds.Add(UtilityKind.Sewage);
            return kinds;
        }

        /// <summary>The longest run one link lays, metres.</summary>
        public const float MaxMetres = 1000f;

        /// <summary>
        /// The streets to lay the utility under, starting with <paramref name="start"/> (the street the building fronts),
        /// to reach a street that carries <paramref name="kind"/> at <paramref name="rating"/> (any size when 0); empty when the start street already
        /// does. Null (with <paramref name="refusal"/>, English marked for translation) when none is reachable within
        /// <see cref="MaxStreets"/> streets and <see cref="MaxMetres"/>.
        /// </summary>
        public static List<ulong> Route(IReadOnlyList<StreetPiece> streets, ulong start, UtilityKind kind, ushort rating, out string refusal)
        {
            refusal = null;
            var byKey = new Dictionary<ulong, StreetPiece>();
            var touching = new Dictionary<int, List<StreetPiece>>();
            foreach (StreetPiece s in streets)
            {
                if (!s.Eligible && !s.Carries(kind, rating)) continue;
                byKey[s.Key] = s;
                foreach (int node in new[] { s.NodeA, s.NodeB })
                {
                    if (!touching.TryGetValue(node, out List<StreetPiece> list)) touching[node] = list = new List<StreetPiece>();
                    list.Add(s);
                }
            }

            if (!byKey.TryGetValue(start, out StreetPiece first))
            {
                refusal = Translations.Mark("No street here to lay it under.");
                return null;
            }

            if (first.Carries(kind, rating))
            {
                return new List<ulong>();
            }

            if (!first.Eligible)
            {
                refusal = Translations.Mark("It cannot be laid under this street.");
                return null;
            }

            // Cheapest way, in metres, from either end of the street to a junction of a street that already carries it.
            var dist = new Dictionary<int, float>();
            var via = new Dictionary<int, StreetPiece>();
            var open = new List<int>();
            foreach (int node in new[] { first.NodeA, first.NodeB })
            {
                dist[node] = 0f;
                open.Add(node);
            }

            var done = new HashSet<int>();
            int goal = int.MinValue;
            while (open.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < open.Count; i++)
                {
                    float di = dist[open[i]], db = dist[open[best]];
                    if (di < db || (di == db && open[i] < open[best])) best = i;
                }

                int node = open[best];
                open.RemoveAt(best);
                if (!done.Add(node)) continue;
                if (!touching.TryGetValue(node, out List<StreetPiece> here)) continue;
                bool carried = false;
                foreach (StreetPiece s in here)
                {
                    if (s.Key != first.Key && s.Carries(kind, rating)) carried = true;
                }

                if (carried)
                {
                    goal = node;
                    break;
                }

                foreach (StreetPiece s in here)
                {
                    if (!s.Eligible || s.Key == first.Key) continue;
                    int other = s.NodeA == node ? s.NodeB : s.NodeA;
                    if (done.Contains(other)) continue;
                    float d = dist[node] + Math.Max(1f, s.Length);
                    if (d > MaxMetres) continue;
                    if (!dist.TryGetValue(other, out float known) || d < known || (d == known && s.Key < via[other].Key))
                    {
                        dist[other] = d;
                        via[other] = s;
                        if (!open.Contains(other)) open.Add(other);
                    }
                }
            }

            if (goal == int.MinValue)
            {
                refusal = Translations.Mark("No street within reach carries it to join.");
                return null;
            }

            var route = new List<ulong>();
            int at = goal;
            while (via.TryGetValue(at, out StreetPiece s))
            {
                route.Add(s.Key);
                at = s.NodeA == at ? s.NodeB : s.NodeA;
            }

            route.Reverse();
            route.Insert(0, first.Key);
            if (route.Count > MaxStreets)
            {
                refusal = Translations.Mark("The nearest one is too far to join in one go.");
                return null;
            }

            return route;
        }
    }
}
