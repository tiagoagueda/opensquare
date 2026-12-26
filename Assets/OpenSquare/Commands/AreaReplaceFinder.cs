using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// What "Replace in an area" (issue #692; docs/ROADS.md, "Replacing in an
    /// area") finds in a rectangle: its roads by preset, its placed trees and
    /// props by asset and its natural woodland by kind, each with how to name
    /// it to the command that replaces it. Nothing here changes the world. The
    /// rules are <see cref="AreaReplace"/>'s; a road counts when all of it is
    /// inside, a tree, a prop or a stand of woodland when its centre is, as
    /// for the area bulldoze (<see cref="AreaBulldoze"/>).
    /// </summary>
    public static class AreaReplaceFinder
    {
        /// <summary>Where along a road to point at it: the middle first, then further along if another road is nearer there.</summary>
        static readonly float[] s_PickAt = { 0.5f, 0.35f, 0.65f, 0.2f, 0.8f };

        public readonly struct Item
        {
            public readonly ReplaceKey Key;

            /// <summary>A road: the point that names it to a command. Else where it stands.</summary>
            public readonly float3 Point;

            /// <summary>What to light up: the road's centre line, or a point (all four control points the same).</summary>
            public readonly Bezier3 Shape;

            /// <summary>Half the width to light up, metres.</summary>
            public readonly float HalfWidth;

            /// <summary>A road's segment and its cross-section as built; none for the rest.</summary>
            public readonly Entity Segment;
            public readonly CrossSection Section;

            /// <summary>A placed asset's id; 0 for the rest.</summary>
            public readonly int PlacedId;

            public Item(ReplaceKey key, float3 point, Bezier3 shape, float halfWidth, Entity segment = default, CrossSection section = null, int placedId = 0)
            {
                Key = key;
                Point = point;
                Shape = shape;
                HalfWidth = halfWidth;
                Segment = segment;
                Section = section;
                PlacedId = placedId;
            }

            public bool IsPoint => Key.Kind != ReplaceKind.Roads;
        }

        public sealed class Found
        {
            public readonly List<Item> Items = new List<Item>();

            /// <summary>The rows of the panel (<see cref="AreaReplace.Rows"/>).</summary>
            public List<AreaReplace.Row> Rows = new List<AreaReplace.Row>();

            /// <summary>Roads no point names apart from another lying on or under them.</summary>
            public int Hidden;

            /// <summary>Stands of natural woodland on protected land, which stay as they are.</summary>
            public int ProtectedWoodland;

            /// <summary>The things of one row.</summary>
            public List<Item> Of(ReplaceKey key)
            {
                var items = new List<Item>();
                foreach (Item item in Items)
                {
                    if (item.Key.Equals(key)) items.Add(item);
                }

                return items;
            }
        }

        public static Found Find(EntityManager em, in AreaSelection area)
        {
            var found = new Found();
            AreaSelection inside = area;
            RoadNetworkEditor.WithSpatialIndex(em, () =>
            {
                AddRoads(em, inside, found);
                return true;
            });
            AddPlacedAssets(em, area, found);
            AddWoodland(area, found);

            var keys = new List<ReplaceKey>(found.Items.Count);
            foreach (Item item in found.Items) keys.Add(item.Key);
            found.Rows = AreaReplace.Rows(keys);
            return found;
        }

        static void AddRoads(EntityManager em, in AreaSelection area, Found found)
        {
            var presets = new Dictionary<string, CrossSection>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                Bezier3 curve = segments[i].Curve;
                bool inside = true;
                for (int k = 0; k <= 4 && inside; k++)
                {
                    float3 p = curve.Position(k / 4f);
                    inside = area.Contains(p.x, p.z);
                }

                if (!inside || RoadNetworkEditor.IsLandmarkDeck(em, entities[i])) continue;
                CrossSection built = SegmentCrossSection.Read(em, entities[i]);
                if (!AreaReplace.Replaceable(built)) continue;

                // The command looks for its road with the snap radius, so the point must find this one that way too.
                bool named = false;
                foreach (float t in s_PickAt)
                {
                    float3 p = curve.Position(t);
                    if (RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _) != entities[i]) continue;
                    string id = built.Id ?? string.Empty;
                    if (!presets.TryGetValue(id, out CrossSection preset))
                    {
                        presets[id] = preset = id.Length == 0 ? null : RoadPresets.Get(id, GameSetup.Current.TrafficSides);
                    }

                    found.Items.Add(new Item(AreaReplace.KeyOf(RoadNetworkEditor.InHand(em, entities[i], built), preset), p, curve, SegmentCrossSection.HalfWidth(em, entities[i]), entities[i], built));
                    named = true;
                    break;
                }

                if (!named) found.Hidden++;
            }
        }

        static void AddPlacedAssets(EntityManager em, in AreaSelection area, Found found)
        {
            foreach (PlacedAsset a in PlacedAssets.All(em))
            {
                if (!area.Contains(a.Position.x, a.Position.y)) continue;
                CatalogAsset asset = AssetCatalog.Current.Find(a.AssetKey);
                if (!AreaReplace.TryKindOf(asset?.Definition, out ReplaceKind kind)) continue;
                var p = new float3(a.Position.x, 0f, a.Position.y);
                found.Items.Add(new Item(new ReplaceKey(kind, asset.FullId), p, new Bezier3(p, p, p, p), 1.5f, placedId: a.Id));
            }
        }

        static void AddWoodland(in AreaSelection area, Found found)
        {
            ForestStands forest = ForestrySession.Current;
            foreach (WoodlandClearing.Cell c in WoodlandClearing.Find(forest, area, out found.ProtectedWoodland))
            {
                if (!forest.TryGet(c.I, c.J, out Stand stand)) continue;
                var p = new float3(c.X, 0f, c.Z);
                found.Items.Add(new Item(new ReplaceKey(ReplaceKind.Woodland, AreaReplace.WoodlandId(stand.Kind)), p,
                    new Bezier3(p, p, p, p), ForestStands.CellMetres * 0.45f));
            }
        }
    }
}
