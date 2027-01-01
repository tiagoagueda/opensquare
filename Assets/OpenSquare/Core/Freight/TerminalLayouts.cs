using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// One part of a freight yard as its type declares it (<c>parts</c>, <c>preset</c> in facilities.toml, #1363): a track,
    /// a loading place, a store, the gate or the connection. Measured from the yard's middle: +Z to the railway, -Z to the road.
    /// </summary>
    public struct DeclaredPart
    {
        /// <summary><see cref="TerminalLayouts.TrackKind"/>, a key of a place or store, <see cref="TerminalLayouts.GateKind"/>, or how the tracks join the line.</summary>
        public string Kind;

        /// <summary>A track's use.</summary>
        public FreightTrackRole Role;

        /// <summary>Its middle, metres; its turn, degrees clockwise; its length along X and its width along Z before the turn.</summary>
        public float X, Z, Yaw, Length, Width;

        /// <summary>Positions, doors or lanes; 0: from the size.</summary>
        public int Count;

        /// <summary>What a store holds, tonnes; 0: from its size.</summary>
        public int CapTonnes;

        /// <summary>The tonnes of a silo or cubic metres of a tank (<see cref="StorageRule.Steps"/>).</summary>
        public int Size;
        public TankProduct Product;

        /// <summary>A place beside a track: which of the list's tracks, from 1.</summary>
        public int Track;

        public readonly LoadingPlaceKind Place => LoadingPlaceKinds.Parse(Kind);
        public readonly FreightStorageKind Store => FreightStorageKinds.Parse(Kind);
        public readonly bool IsTrack => Kind == TerminalLayouts.TrackKind;
        public readonly bool IsGate => Kind == TerminalLayouts.GateKind;
        public readonly YardConnection Connection => Kind == TerminalLayouts.GroundFrameKind ? YardConnection.GroundFrame
            : Kind == TerminalLayouts.SignalledKind ? YardConnection.Signalled : YardConnection.None;

        /// <summary>Half of what it covers along X and Z, turned as it is.</summary>
        public readonly (float x, float z) HalfExtent
        {
            get
            {
                double a = Yaw * Math.PI / 180;
                float c = (float)Math.Abs(Math.Cos(a)), s = (float)Math.Abs(Math.Sin(a));
                return ((Length * c + Width * s) / 2f, (Length * s + Width * c) / 2f);
            }
        }
    }

    /// <summary>
    /// The parts of the game's freight yards as data (#1363): what an old yard becomes when it is converted, squeezed into
    /// its ground, and the same yard at its true size as a ready-made terminal.
    /// </summary>
    public static class TerminalLayouts
    {
        public const string TrackKind = "track", GateKind = "gate", GroundFrameKind = "ground_frame", SignalledKind = "signalled";

        /// <summary>The most parts a list may have.</summary>
        public const int MaxParts = 256;

        /// <summary>An old yard's parts, inside its footprint; empty for other types.</summary>
        public static IReadOnlyList<DeclaredPart> Of(TransportFacilityType type) => type?.Parts ?? Array.Empty<DeclaredPart>();

        /// <summary>The yard at its true size, checked like any drawing; empty for a type without one.</summary>
        public static IReadOnlyList<DeclaredPart> Preset(TransportFacilityType type) => type?.Preset ?? Array.Empty<DeclaredPart>();

        /// <summary>A converted yard of a type as a terminal, its trains still coming in where the old yard's did.</summary>
        /// <param name="goods">The game's goods, for the dangerous classes its stores can hold; null: left out.</param>
        public static TerminalModel Model(TransportFacilityType type, MapPoint gate, long key, IReadOnlyList<GoodDef> goods = null) => Model(Of(type), gate, key, goods);

        /// <summary>The same for a list of parts.</summary>
        public static TerminalModel Model(IReadOnlyList<DeclaredPart> parts, MapPoint gate, long key, IReadOnlyList<GoodDef> goods = null)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            var m = new TerminalModel { Key = key, Gate = gate, Facility = key, LegacyAccess = true, Connected = true, RampConnected = true };
            LoadingPlaceKind boxes = BoxesOf(parts);
            foreach (DeclaredPart p in parts)
            {
                if (p.IsTrack) m.Tracks.Add(new TerminalTrack { Role = p.Role, Length = p.Length });
            }

            for (int i = 0; i < parts.Count; i++)
            {
                DeclaredPart p = parts[i];
                if (p.Connection != YardConnection.None) m.Connection = p.Connection;
                if (p.IsGate) m.GateLanes += Math.Max(1, p.Count);
                if (p.Place != LoadingPlaceKind.None)
                {
                    m.Places.Add(new TerminalPlace
                    {
                        Id = i + 1, Kind = p.Place, Flags = rules.FlagsOf(p.Place), Product = p.Product, Positions = PositionsOf(p, rules), X = gate.X, Z = gate.Z,
                    });
                    if (p.Track > 0 && p.Track <= m.Tracks.Count)
                    {
                        TerminalTrack t = m.Tracks[p.Track - 1];
                        t.HasPlace |= LoadingPlaceKinds.WorksTrains(p.Place);
                        if (p.Place == LoadingPlaceKind.RollingRoadRamp)
                        {
                            t.HasRamp = true;
                            t.RampMetres = Math.Max(t.RampMetres, p.Length);
                        }

                        for (int s = 1; s < StockClasses.Count; s++)
                        {
                            if (LoadingPlaceKinds.WorksTrains(p.Place) && rules.Of(p.Place)?.Works((StockClass)s, p.Product) == true) t.Classes |= 1u << s;
                        }

                        m.Tracks[p.Track - 1] = t;
                    }
                }
                else if (p.Store != FreightStorageKind.None)
                {
                    PlaceFlags flags = rules.FlagsOf(p.Store);
                    m.Stores.Add(new TerminalStore
                    {
                        Id = i + 1, Kind = p.Store, Flags = flags, Product = p.Product, CapKg = CapKgOf(p, rules, boxes),
                        Bays = p.Store == FreightStorageKind.LorryPark ? rules.LorryBays(p.Length * p.Width) : 0,
                        Classes = rules.ClassesOf(p.Store, flags, p.Product, goods),
                    });
                }
            }

            return m;
        }

        /// <summary>The kind of place a list's containers are worked at; None for none.</summary>
        public static LoadingPlaceKind BoxesOf(IReadOnlyList<DeclaredPart> parts)
        {
            foreach (DeclaredPart p in parts)
            {
                if (LoadingPlaceKinds.IsContainer(p.Place)) return p.Place;
            }

            return LoadingPlaceKind.None;
        }

        /// <summary>A place's positions: as declared, else as many as its length has room for.</summary>
        public static int PositionsOf(in DeclaredPart p, FreightPlaceRules rules) => p.Count > 0 ? p.Count : rules.Of(p.Place)?.Positions(p.Length) ?? 1;

        /// <summary>What a store holds, kilograms: as declared, else by its size.</summary>
        public static long CapKgOf(in DeclaredPart p, FreightPlaceRules rules, LoadingPlaceKind boxes = LoadingPlaceKind.None) =>
            p.CapTonnes > 0 ? p.CapTonnes * 1_000L : rules.StorageKg(p.Store, p.Length * p.Width, p.Size, boxes, p.Product);

        /// <summary>
        /// The stretch of its track a place stands beside: metres from the track's -X end, and the side of it, 1 for its
        /// right going to +X (the road's side), -1 for its left.
        /// </summary>
        public static (float from, float to, sbyte side) Stretch(in DeclaredPart place, in DeclaredPart track)
        {
            float start = track.X - track.Length / 2f, half = place.HalfExtent.x;
            sbyte side = LoadingPlaceKinds.BothSides(place.Place) ? (sbyte)0 : place.Z < track.Z ? (sbyte)1 : (sbyte)-1;
            return (Math.Max(0f, place.X - half - start), Math.Min(track.Length, place.X + half - start), side);
        }

        /// <summary>
        /// What a part is worth, cents, without markup: a place with its declared positions, a store that says what it holds
        /// at the price of a store that size, not of the ground it has.
        /// </summary>
        public static long ValueCents(in DeclaredPart p, FreightPlaceRules rules, FreightPartCosts costs)
        {
            if (p.IsTrack) return costs.TrackCents(p.Role, p.Length);
            if (p.IsGate) return costs.GateCents(p.Count);
            if (p.Place != LoadingPlaceKind.None) return costs.PlaceCents(p.Place, p.Length, p.Width, PositionsOf(p, rules));
            return p.Store == FreightStorageKind.None ? 0 : costs.StorageCents(p.Store, WorthArea(p, rules), p.Size, p.Product);
        }

        /// <summary>Its upkeep a year, cents: the shares of the same value.</summary>
        public static long UpkeepCents(in DeclaredPart p, FreightPlaceRules rules, FreightPartCosts costs)
        {
            if (p.IsTrack) return costs.TrackUpkeepCents(p.Role, p.Length);
            if (p.IsGate) return costs.Part(FreightPartKeys.GateLane).UpkeepCentsPerYear(ValueCents(p, rules, costs));
            if (p.Place != LoadingPlaceKind.None) return costs.PlaceUpkeepCents(p.Place, p.Length, p.Width, PositionsOf(p, rules));
            return p.Store == FreightStorageKind.None ? 0 : costs.StorageUpkeepCents(p.Store, WorthArea(p, rules), p.Size, p.Product);
        }

        /// <summary>
        /// The upkeep a year of a yard's parts once they are built, cents, with the sums a terminal is charged by
        /// (<see cref="TerminalBudget"/>): a place beside a track by the stretch it gets there. Its tracks are kept with the
        /// railways, but for what sorts on them.
        /// </summary>
        public static long BuiltUpkeepCents(IReadOnlyList<DeclaredPart> parts, FreightPlaceRules rules, FreightPartCosts costs)
        {
            var tracks = new List<DeclaredPart>();
            var sorting = new TerminalModel();
            foreach (DeclaredPart p in parts)
            {
                if (!p.IsTrack) continue;
                tracks.Add(p);
                sorting.Tracks.Add(new TerminalTrack { Role = p.Role, Length = p.Length });
            }

            long cents = TerminalBudget.SortingUpkeepCents(sorting, costs);
            foreach (DeclaredPart p in parts)
            {
                if (p.IsTrack) continue;
                long value = ValueCents(p, rules, costs);
                if (p.IsGate)
                {
                    cents += TerminalBudget.GateUpkeepCents(value, costs);
                }
                else if (p.Place != LoadingPlaceKind.None)
                {
                    float length = p.Length;
                    if (p.Track > 0 && p.Track <= tracks.Count)
                    {
                        (float from, float to, sbyte _) = Stretch(p, tracks[p.Track - 1]);
                        length = to - from;
                    }

                    cents += TerminalBudget.PlaceUpkeepCents(p.Place, length, p.Width, PositionsOf(p, rules), value, costs);
                }
                else if (p.Store != FreightStorageKind.None)
                {
                    cents += TerminalBudget.StorageUpkeepCents(p.Store, p.Length * p.Width, p.Size, p.Product, value, costs);
                }
            }

            return cents;
        }

        // The ground a store of its capacity takes; its own where it does not say one, or is sold by size.
        static float WorthArea(in DeclaredPart p, FreightPlaceRules rules)
        {
            StorageRule r = rules.Of(p.Store);
            float perM2 = r == null ? 0f : p.Store == FreightStorageKind.ContainerStack ? r.KgPerSquareMetrePad : r.KgPerSquareMetre;
            return p.CapTonnes > 0 && perM2 > 0f ? p.CapTonnes * 1_000f / perM2 : p.Length * p.Width;
        }

        // ---- content -------------------------------------------------------------------

        /// <summary>Reads a list of inline tables, <c>{ kind = "track", role = "loading", x = 0, z = 7.2, length = 120 }</c>; false with what it must be.</summary>
        public static bool TryRead(object raw, out DeclaredPart[] parts, out string problem)
        {
            parts = null;
            problem = "a list of parts, { kind = \"...\", x = 0, z = 0, length = 10, width = 5 }";
            if (!(raw is IList<object> list) || list.Count > MaxParts) return false;
            var read = new DeclaredPart[list.Count];
            for (int i = 0; i < read.Length; i++)
            {
                if (!(list[i] is IDictionary<string, object> table)) return false;
                foreach (KeyValuePair<string, object> pair in table)
                {
                    if (TrySet(ref read[i], pair.Key, pair.Value)) continue;
                    problem = $"a list of parts; part {i + 1} has a wrong '{pair.Key}'";
                    return false;
                }

                if (string.IsNullOrEmpty(read[i].Kind))
                {
                    problem = $"a list of parts; part {i + 1} has no 'kind'";
                    return false;
                }
            }

            parts = read;
            return true;
        }

        static readonly TankProduct[] s_Products = { TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food, TankProduct.Gas };

        static bool TrySet(ref DeclaredPart p, string key, object value)
        {
            double number = value is long l ? l : value is double d ? d : double.NaN;
            bool isNumber = Math.Abs(number) <= 1e6, isSize = isNumber && number >= 0, isCount = isSize && number == Math.Floor(number);
            switch (key)
            {
                case "kind":
                    p.Kind = value as string;
                    return p.Kind == TrackKind || p.Kind == GateKind || p.Connection != YardConnection.None || p.Place != LoadingPlaceKind.None || p.Store != FreightStorageKind.None;
                case "role":
                    foreach (FreightTrackRole role in FreightTrackRoles.All)
                    {
                        if (!string.Equals(role.ToString(), value as string, StringComparison.OrdinalIgnoreCase)) continue;
                        p.Role = role;
                        return true;
                    }

                    return false;
                case "product":
                    foreach (TankProduct product in s_Products)
                    {
                        if (!string.Equals(product.ToString(), value as string, StringComparison.OrdinalIgnoreCase)) continue;
                        p.Product = product;
                        return true;
                    }

                    return false;
                case "x": p.X = (float)number; return isNumber;
                case "z": p.Z = (float)number; return isNumber;
                case "yaw": p.Yaw = (float)number; return isNumber;
                case "length": p.Length = (float)number; return isSize;
                case "width": p.Width = (float)number; return isSize;
                case "count": p.Count = isCount ? (int)number : 0; return isCount;
                case "cap_tonnes": p.CapTonnes = isCount ? (int)number : 0; return isCount;
                case "size": p.Size = isCount ? (int)number : 0; return isCount;
                case "track": p.Track = isCount ? (int)number : 0; return isCount;
                default: return false;
            }
        }

        /// <summary>What is wrong with a type's parts: only freight yards have them, places name their track, and the old yard's lie inside its ground.</summary>
        public static void Check(TransportFacilityType t, List<string> problems)
        {
            if (t.Parts == null && t.Preset == null) return;
            if (!t.IsFreightYard)
            {
                problems.Add("only a freight yard has 'parts' and a 'preset'");
                return;
            }

            CheckList("parts", t.Parts, t.Width / 2f, t.Depth / 2f, problems);
            CheckList("preset", t.Preset, float.PositiveInfinity, float.PositiveInfinity, problems);
        }

        static void CheckList(string key, DeclaredPart[] parts, float halfWidth, float halfDepth, List<string> problems)
        {
            if (parts == null) return;
            int tracks = 0;
            foreach (DeclaredPart p in parts)
            {
                if (p.IsTrack) tracks++;
            }

            for (int i = 0; i < parts.Length; i++)
            {
                DeclaredPart p = parts[i];
                string part = $"'{key}' {i + 1} ({p.Kind})";
                bool place = p.Place != LoadingPlaceKind.None, beside = place && LoadingPlaceKinds.Host(p.Place) == LoadingHost.Track;
                if (p.IsTrack && !(p.Length > 0f)) problems.Add($"{part} needs a length");
                if ((place || p.Store != FreightStorageKind.None) && !(p.Length > 0f && p.Width > 0f)) problems.Add($"{part} needs a length and a width");
                if (beside ? p.Track < 1 || p.Track > tracks : p.Track != 0) problems.Add(beside ? $"{part} needs 'track', from 1 to {tracks}" : $"{part} stands beside no track");
                if ((p.Place == LoadingPlaceKind.TankRack || p.Store == FreightStorageKind.Tank) && p.Product == TankProduct.None) problems.Add($"{part} needs a product");
                (float x, float z) = p.HalfExtent;
                if (Math.Abs(p.X) + x > halfWidth + 0.01f || Math.Abs(p.Z) + z > halfDepth + 0.01f) problems.Add($"{part} lies outside the yard's ground");
            }
        }
    }
}
