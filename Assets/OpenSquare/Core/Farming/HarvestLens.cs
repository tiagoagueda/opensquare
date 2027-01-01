using System;
using OpenSquare.Core.Fishing;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Farming
{
    /// <summary>The three views of the Food and timber map mode (issue #681).</summary>
    public enum HarvestView : byte
    {
        Fields,
        Woods,
        Fish,
    }

    /// <summary>
    /// What the Food and timber map mode paints and says (issue #681,
    /// docs/design/SEEING_WHY.md "Farms, fisheries and forests visible"):
    /// each field, stand and fishing ground is put in a class for its view,
    /// and a class is a number on the map mode's layer (0 for nothing, so the
    /// ground shows through). Unity-free, read only: the lens only reads
    /// <see cref="FarmFields"/>, <see cref="ForestStands"/> and <see cref="FishingGrounds"/>.
    /// </summary>
    public static class HarvestLens
    {
        /// <summary>The layer's cells, metres: finer than a field's narrowest side (<see cref="FarmFields.MinStripWidth"/>) lets it show.</summary>
        public const float CellMetres = 16f;

        /// <summary>A field whose last harvest gave under this share of prime farmland's yield (thousandths) counts as hit by drought or frost.</summary>
        public const int PoorYieldPermille = 450;

        /// <summary>A ground holding at least this share of its capacity is healthy.</summary>
        public const float HealthyShare = 0.6f;

        /// <summary>A ground holding under this share of its capacity is collapsing (the fleets stop at <see cref="FishingGrounds.ClosedShare"/>).</summary>
        public const float CollapsingShare = 0.3f;

        /// <summary>The classes of the fields view. Values are layer numbers, so they are never renumbered.</summary>
        public enum FieldClass : byte
        {
            None = 0,
            Bare = 1,
            Sown = 2,
            Growing = 3,
            Ripe = 4,
            GrowingWatered = 5,
            RipeWatered = 6,
            SownWatered = 7,
            BareWatered = 8,

            /// <summary>The last harvest was poor: drought, frost or a wet year.</summary>
            Poor = 9,
        }

        /// <summary>The classes of the woods view.</summary>
        public enum WoodClass : byte
        {
            None = 0,

            /// <summary>Managed, its canopy not yet closed.</summary>
            Young = 1,
            Growing = 2,

            /// <summary>Managed and old enough to fell.</summary>
            Ready = 3,

            /// <summary>A reserve: it grows and is never felled.</summary>
            Reserve = 4,

            /// <summary>No timber standing: felled, cleared or burnt, and regrowing.</summary>
            Cleared = 5,
        }

        /// <summary>The classes of the fish view.</summary>
        public enum FishClass : byte
        {
            None = 0,
            Healthy = 1,
            FishedHard = 2,
            Collapsing = 3,

            /// <summary>A marine reserve: nobody fishes it.</summary>
            Reserve = 4,
        }

        public static FieldClass ClassOf(in FarmField f)
        {
            if (f.Harvests > 0 && f.LastYieldPermille < PoorYieldPermille && f.CropDef.CashCrop) return FieldClass.Poor;
            bool water = f.Irrigated;
            switch (f.Stage)
            {
                case FieldStage.Sown: return water ? FieldClass.SownWatered : FieldClass.Sown;
                case FieldStage.Growing: return water ? FieldClass.GrowingWatered : FieldClass.Growing;
                case FieldStage.Ripe: return water ? FieldClass.RipeWatered : FieldClass.Ripe;
                default: return water ? FieldClass.BareWatered : FieldClass.Bare;
            }
        }

        public static WoodClass ClassOf(in Stand s)
        {
            if (s.Use == StandUse.None) return WoodClass.None;
            if (s.VolumePerHa <= 0f) return WoodClass.Cleared;
            if (s.Use == StandUse.Reserve) return WoodClass.Reserve;
            if (ForestStands.IsMature(s) && s.Use != StandUse.Planned) return WoodClass.Ready; // yards leave the wood on land planned for something else (#1823)
            return s.AgeYears < TreeKinds.CanopyCloseYears(s.Kind) ? WoodClass.Young : WoodClass.Growing;
        }

        /// <summary>Stock over capacity, 0 to 1 (0 for a ground that holds nothing).</summary>
        public static float StockShare(in Ground g) => g.CapacityTonnes > 0f ? Math.Max(0f, Math.Min(1f, g.StockTonnes / g.CapacityTonnes)) : 0f;

        public static FishClass ClassOf(in Ground g)
        {
            if (g.Kind == GroundKind.None) return FishClass.None;
            if (g.Reserve) return FishClass.Reserve;
            float share = StockShare(g);
            return share >= HealthyShare ? FishClass.Healthy : share >= CollapsingShare ? FishClass.FishedHard : FishClass.Collapsing;
        }

        /// <summary>Whether the field is a poor one or dry (for the red hatching the note describes).</summary>
        public static bool IsPoor(in FarmField f) => ClassOf(f) == FieldClass.Poor;

        /// <summary>Paints the fields view: every field's rectangle in its class, the rest of the layer empty.</summary>
        public static void PaintFields(FarmFields fields, NumberLayer layer)
        {
            layer.Clear();
            if (fields == null) return;
            foreach (FarmField f in fields.Fields)
            {
                float value = (float)ClassOf(f);
                LayerArea box = f.Bounds;
                float fl = (float)Math.Sqrt(f.ForwardX * f.ForwardX + f.ForwardZ * f.ForwardZ);
                float fx = fl > 0f ? f.ForwardX / fl : 0f, fz = fl > 0f ? f.ForwardZ / fl : 1f;
                layer.CellOf(box.MinX, box.MinZ, out int i0, out int j0);
                layer.CellOf(box.MaxX, box.MaxZ, out int i1, out int j1);
                for (int j = j0; j <= j1; j++)
                {
                    for (int i = i0; i <= i1; i++)
                    {
                        float dx = layer.CellX(i) - f.X, dz = layer.CellZ(j) - f.Z; // a layer's cell is its sample point
                        float along = dx * fx + dz * fz, across = -dx * fz + dz * fx;
                        if (Math.Abs(along) > f.HalfDepth || Math.Abs(across) > f.HalfWidth) continue;
                        layer.Set(i, j, value);
                    }
                }
            }
        }

        /// <summary>Paints the woods view: each stand's class over its cell.</summary>
        public static void PaintWoods(ForestStands stands, NumberLayer layer)
        {
            layer.Clear();
            if (stands == null) return;
            layer.Fill((x, z) => stands.TryGetAt(x, z, out Stand s) ? (float)ClassOf(s) : 0f);
        }

        /// <summary>Paints the fish view: each ground's class over its cell.</summary>
        public static void PaintFish(FishingGrounds grounds, NumberLayer layer)
        {
            layer.Clear();
            if (grounds == null) return;
            layer.Fill((x, z) => grounds.TryGetAt(x, z, out Ground g) ? (float)ClassOf(g) : 0f);
        }

        /// <summary>The colour ramp of a view: one flat colour (0xRRGGBB) for each class, nothing for 0.</summary>
        public static NumberRamp RampOf(HarvestView view)
        {
            var stops = new System.Collections.Generic.List<(float value, int rgb)>();
            foreach ((int cls, int rgb) in Colours(view))
            {
                stops.Add((cls - 0.45f, rgb));
                stops.Add((cls + 0.45f, rgb));
            }

            return NumberRamp.Of(0.5f, stops.ToArray());
        }

        /// <summary>The class numbers and the colour each is drawn in, for a view; the legend uses the same.</summary>
        public static (int cls, int rgb)[] Colours(HarvestView view)
        {
            switch (view)
            {
                case HarvestView.Woods:
                    return new[]
                    {
                        ((int)WoodClass.Young, 0xB5D98A), ((int)WoodClass.Growing, 0x4E9A5A), ((int)WoodClass.Ready, 0x1F5E3A),
                        ((int)WoodClass.Reserve, 0x3F8FA8), ((int)WoodClass.Cleared, 0xB08A5A),
                    };
                case HarvestView.Fish:
                    return new[]
                    {
                        ((int)FishClass.Healthy, 0x2E8B7A), ((int)FishClass.FishedHard, 0xE8C547), ((int)FishClass.Collapsing, 0xC94F4F),
                        ((int)FishClass.Reserve, 0x6A6AC0),
                    };
                default:
                    return new[]
                    {
                        ((int)FieldClass.Bare, 0xC9B38A), ((int)FieldClass.Sown, 0x9A7B3F), ((int)FieldClass.Growing, 0x7BC77A),
                        ((int)FieldClass.Ripe, 0xE8C547), ((int)FieldClass.GrowingWatered, 0x1B8A4A), ((int)FieldClass.RipeWatered, 0xD9A021),
                        ((int)FieldClass.SownWatered, 0x6B5528), ((int)FieldClass.BareWatered, 0x8F7C58), ((int)FieldClass.Poor, 0xC94F4F),
                    };
            }
        }

        /// <summary>Whether a yard with premises of <paramref name="floorAreaM2"/> at (<paramref name="yardX"/>, <paramref name="yardZ"/>) can fell the stand centred at (<paramref name="standX"/>, <paramref name="standZ"/>).</summary>
        public static bool YardReaches(float yardX, float yardZ, int floorAreaM2, float standX, float standZ) =>
            Distance(yardX, yardZ, standX, standZ) <= ForestStands.Reach(floorAreaM2);

        /// <summary>Whether a fleet landing its catch at (<paramref name="fleetX"/>, <paramref name="fleetZ"/>) fishes the ground centred at (<paramref name="groundX"/>, <paramref name="groundZ"/>): within a day boat's reach.</summary>
        public static bool FleetReaches(float fleetX, float fleetZ, float groundX, float groundZ) =>
            Distance(fleetX, fleetZ, groundX, groundZ) <= FishingGrounds.ReachMetres;

        static double Distance(float ax, float az, float bx, float bz)
        {
            double dx = (double)ax - bx, dz = (double)az - bz;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The share of a stand's rotation age, 0 to 1 and over: how near it is to being felled.</summary>
        public static float RotationShare(in Stand s) => s.AgeYears / TreeKinds.RotationYears(s.Kind);

        /// <summary>The standing timber in a stand, tonnes (the cell, not a hectare).</summary>
        public static double StandTonnes(in Stand s) => s.CubicMetres * ForestStands.TonnesPerCubicMetre;
    }
}
