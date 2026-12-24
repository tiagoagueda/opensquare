using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Roads
{
    /// <summary>What one row of "Replace in an area" is about (issue #692). A kind is only ever swapped for its own kind.</summary>
    public enum ReplaceKind : byte
    {
        /// <summary>Roads, tram track and railways of one preset.</summary>
        Roads = 0,

        /// <summary>Placed trees of one species.</summary>
        Trees = 1,

        /// <summary>Placed props of one model.</summary>
        Props = 2,

        /// <summary>Natural woodland, broadleaf or conifer.</summary>
        Woodland = 3,
    }

    /// <summary>
    /// One thing a rectangle holds, as the player picks it to be replaced: a
    /// road preset, a tree or prop's asset, a kind of woodland. Roads whose
    /// strips a player changed by hand are told apart from those built as the
    /// preset is, so swapping a street does not take the ones worked on.
    /// </summary>
    public readonly struct ReplaceKey : IEquatable<ReplaceKey>
    {
        public readonly ReplaceKind Kind;

        /// <summary>The preset's id, the asset's full id, or the woodland's name (<see cref="AreaReplace.WoodlandId"/>).</summary>
        public readonly string Id;

        /// <summary>For roads: the strips are not the preset's any more.</summary>
        public readonly bool Edited;

        public ReplaceKey(ReplaceKind kind, string id, bool edited = false)
        {
            Kind = kind;
            Id = id ?? string.Empty;
            Edited = edited;
        }

        public bool Equals(ReplaceKey other) =>
            Kind == other.Kind && Edited == other.Edited && string.Equals(Id, other.Id, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is ReplaceKey other && Equals(other);

        public override int GetHashCode() => (StringComparer.Ordinal.GetHashCode(Id ?? string.Empty) * 31 + (int)Kind) * 2 + (Edited ? 1 : 0);
    }

    /// <summary>
    /// The rules of "Replace in an area" (issue #692; docs/ROADS.md, "Replacing
    /// in an area"): what counts as the same road, what a thing may be swapped
    /// for, and what a road keeps when its type changes. Unity-free, so it is
    /// tested in .NET; <c>AreaReplaceFinder</c> looks up what a rectangle holds.
    /// </summary>
    public static class AreaReplace
    {
        /// <summary>One row of the panel: a thing and how many of it the rectangle holds.</summary>
        public readonly struct Row
        {
            public readonly ReplaceKey Key;
            public readonly int Count;

            public Row(ReplaceKey key, int count)
            {
                Key = key;
                Count = count;
            }
        }

        /// <summary>
        /// The rows for what a rectangle holds: roads first, then trees, props
        /// and woodland; the most common first in each, then by id, so the row
        /// order is the same whatever order the things were found in.
        /// </summary>
        public static List<Row> Rows(IEnumerable<ReplaceKey> things)
        {
            var counts = new Dictionary<ReplaceKey, int>();
            foreach (ReplaceKey key in things)
            {
                counts.TryGetValue(key, out int n);
                counts[key] = n + 1;
            }

            var rows = new List<Row>(counts.Count);
            foreach (KeyValuePair<ReplaceKey, int> pair in counts) rows.Add(new Row(pair.Key, pair.Value));
            rows.Sort((a, b) =>
            {
                int by = a.Key.Kind.CompareTo(b.Key.Kind);
                if (by == 0) by = b.Count.CompareTo(a.Count);
                if (by == 0) by = string.CompareOrdinal(a.Key.Id, b.Key.Id);
                return by != 0 ? by : a.Key.Edited.CompareTo(b.Key.Edited);
            });
            return rows;
        }

        // ---- Roads ----------------------------------------------------------

        /// <summary>
        /// Whether a road's strips differ from its preset's as laid for the
        /// game's traffic side (<paramref name="preset"/>, null when the preset
        /// is not known any more). A one-way street drawn or turned the other
        /// way is not changed, nor are lamps, noise walls, trolleybus wires, the
        /// tram gauge, speed signs or the lines under the road.
        /// </summary>
        public static bool IsEdited(CrossSection built, CrossSection preset)
        {
            if (built == null) return false;
            if (preset == null) return true;
            return !SameStrips(built, preset) && !SameStrips(built, preset.Reversed());
        }

        static bool SameStrips(CrossSection built, CrossSection preset)
        {
            CrossSection a = Bare(built), b = Bare(preset);
            if (a.Lanes.Count != b.Lanes.Count) return false;
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                if (!a.Lanes[i].SameBuilt(b.Lanes[i])) return false;
                // The strips are compared here, their signs aside; LaneDraft.Same compares the rest.
                a.Lanes[i] = b.Lanes[i];
            }

            return LaneDraft.Same(a, b);
        }

        static CrossSection Bare(CrossSection section)
        {
            CrossSection bare = section.Clone();
            bare.Modules.Clear();
            bare.Overhead &= ~OverheadWires.Trolleybus;
            // Tram track follows its line's gauge; only a central guide rail makes the strips themselves others.
            if (bare.Network != TrackNetwork.Rail && bare.Has(LaneType.LightRail) && !Rail.CentralRail.Is(bare.TrackGaugeMm))
            {
                bare.TrackGaugeMm = Rail.TrackGauges.Unset;
            }

            for (int i = 0; i < bare.Lanes.Count; i++)
            {
                LaneSpec lane = bare.Lanes[i];
                lane.Mapped = false; // where the strip came from, not what it is
                bare.Lanes[i] = lane;
            }

            return bare;
        }

        /// <summary>The key of a road built as <paramref name="built"/>, given its preset for the game's traffic side (null when unknown).</summary>
        public static ReplaceKey KeyOf(CrossSection built, CrossSection preset) =>
            new ReplaceKey(ReplaceKind.Roads, built?.Id, IsEdited(built, preset));

        /// <summary>
        /// Whether a road may take part at all: a roundabout's ring keeps its
        /// own section (the roundabout tool changes that), and a gauge changer
        /// stands where two gauges meet.
        /// </summary>
        public static bool Replaceable(CrossSection built) =>
            built != null && built.Lanes.Count > 0 && !RoundaboutDesign.IsRing(built) && !RailSections.IsGaugeChanger(built);

        /// <summary>
        /// Whether roads of <paramref name="from"/> may become <paramref name="to"/>:
        /// a road for a road, tram track for tram track, a railway for a railway
        /// of its kind (they join only that), and not for itself, unless the strips
        /// were changed by hand and go back to the preset's.
        /// </summary>
        public static bool MayBecome(CrossSection from, bool edited, CrossSection to)
        {
            if (!Replaceable(from) || !Replaceable(to) || from.Network != to.Network) return false;
            // Railways join only their own kind (#433).
            if (from.Network == TrackNetwork.Rail && RailSections.RailOf(from)?.Kind != RailSections.RailOf(to)?.Kind) return false;
            return edited || !string.Equals(from.Id, to.Id, StringComparison.Ordinal);
        }

        /// <summary>
        /// <paramref name="to"/> as it is built in place of <paramref name="old"/>:
        /// the new strips, with what is the place's rather than the type's kept.
        /// That is the lines under the road, lamps turned off, noise walls,
        /// trolleybus wires where buses still run, a slip road's mark, the track
        /// gauge of tram track, and the way a one-way street runs.
        /// </summary>
        public static CrossSection Keeping(CrossSection old, CrossSection to)
        {
            if (to == null || old == null) return to;
            int was = OneWay(old), becomes = OneWay(to);
            CrossSection kept = was != 0 && becomes != 0 && was != becomes ? to.Reversed() : to.Clone();

            if (old.Unlit && !kept.Unlit) kept = kept.WithStreetLights(false);
            if (old.NoiseWalls != NoiseWallSides.None)
            {
                kept.NoiseWalls = old.NoiseWalls;
                kept.NoiseWallHeight = old.NoiseWallHeight;
            }

            if ((old.Overhead & OverheadWires.Trolleybus) != 0 && (kept.Has(LaneType.Driving) || kept.Has(LaneType.Bus)))
            {
                kept.Overhead |= OverheadWires.Trolleybus;
            }

            kept.Link |= old.Link;
            if (kept.Has(LaneType.LightRail) && old.Has(LaneType.LightRail) && Rail.TrackGauges.IsSet(old.TrackGaugeMm) && old.TrackGaugeMm != kept.TrackGaugeMm)
            {
                kept = kept.WithTrackGauge(old.TrackGaugeMm);
            }

            return KeepLines(old, kept);
        }

        // Every line under the road stays, at its place where the new road is wide enough, else at that line's usual place.
        static CrossSection KeepLines(CrossSection old, CrossSection becomes)
        {
            CrossSection kept = becomes;
            var kinds = new HashSet<UtilityKind>();
            foreach (UndergroundModule m in old.Modules)
            {
                if (kinds.Add(m.Kind)) kept.Modules.RemoveAll(other => other.Kind == m.Kind);
            }

            foreach (UndergroundModule m in old.Modules)
            {
                if (Math.Abs(m.Offset) <= kept.HalfWidth - 0.2f) kept.Modules.Add(m);
                else if (!kept.Modules.Exists(other => other.Kind == m.Kind)) kept = kept.WithModule(m.Kind, true, m.Rating);
            }

            return kept;
        }

        /// <summary>1 when everything on the road runs from its Start to its End, -1 the other way, 0 when it runs both ways.</summary>
        static int OneWay(CrossSection section)
        {
            bool forward = false, backward = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus && lane.Type != LaneType.LightRail && lane.Type != LaneType.Rail) continue;
                forward |= lane.Direction != LaneDirection.Backward;
                backward |= lane.Direction != LaneDirection.Forward;
            }

            return forward == backward ? 0 : forward ? 1 : -1;
        }

        // ---- Trees and props ------------------------------------------------

        /// <summary>
        /// The kind of row a placed asset belongs to; false for what the tool
        /// leaves alone: landmarks, bridges and other assets with decks, ports,
        /// those with firms, a helipad or an opening span of their own (which
        /// the city keeps under the asset standing there), and anything that is
        /// not a prop.
        /// </summary>
        public static bool TryKindOf(AssetDefinition asset, out ReplaceKind kind)
        {
            kind = GreenCover.IsTree(asset) ? ReplaceKind.Trees : ReplaceKind.Props;
            return asset != null && asset.Type == BuildingType.Prop && !asset.Unique && asset.Decks.Count == 0 && asset.Port == null
                   && asset.Commerce == null && asset.Helipad == null && asset.Movable == null;
        }

        /// <summary>Whether a placed <paramref name="from"/> may become a <paramref name="to"/>: a tree for a tree, a prop for a prop.</summary>
        public static bool MayBecome(AssetDefinition from, AssetDefinition to) =>
            TryKindOf(from, out ReplaceKind a) && TryKindOf(to, out ReplaceKind b) && a == b && !ReferenceEquals(from, to);

        // ---- Woodland -------------------------------------------------------

        /// <summary>The row id of a kind of natural woodland.</summary>
        public static string WoodlandId(Forestry.TreeKind kind) => kind == Forestry.TreeKind.Broadleaf ? "broadleaf" : "conifer";

        /// <summary>The kind of woodland a row id names.</summary>
        public static Forestry.TreeKind WoodlandOf(string id) => id == "broadleaf" ? Forestry.TreeKind.Broadleaf : Forestry.TreeKind.Conifer;

        /// <summary>What a kind of woodland is swapped for: the other.</summary>
        public static Forestry.TreeKind Other(Forestry.TreeKind kind) =>
            kind == Forestry.TreeKind.Broadleaf ? Forestry.TreeKind.Conifer : Forestry.TreeKind.Broadleaf;
    }
}
