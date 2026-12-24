using System.Collections.Generic;
using OpenSquare.Core.Assets;
using Unity.Mathematics;

namespace OpenSquare.Core.Zoning
{
    /// <summary>
    /// Grows buildings from package models (<see cref="AssetCatalog.Growables"/>)
    /// instead of generated ones. A model fits a plot when the zone's group is
    /// one of the model's zones, its type is a use the zone allows, it stands
    /// inside the setbacks, under the height limit, the site coverage and the
    /// floor area ratio, its mix of uses is within the zone's shares, and its
    /// parking can be provided; and it uses at least a quarter of the floor
    /// area the zone allows on the plot, so a lone house does not take a plot
    /// zoned for a block. Models are drawn at their real size, never scaled.
    /// Among the models that fit one is picked from the random stream, so the
    /// same plot, seed and packages give the same building on every machine.
    /// </summary>
    public static class PackBuildings
    {
        /// <summary>Smallest share of the floor area the zone allows on a plot that a model must use.</summary>
        public const float MinUseOfAllowedArea = 0.25f;

        /// <summary>
        /// A model is dense enough for its zone when it uses this share of the floor area the zone allows
        /// on its plot (issue #1170). Where such models exist the others are not picked, so a zone made
        /// for blocks does not grow one-home terraces; where none does (a zone for houses) every model that fits still grows.
        /// </summary>
        public const float DenseUseOfAllowedArea = 0.65f;

        /// <summary>A plot cut to a model may be this many times the zone's widest frontage, so a block of flats wider than its usual plots can grow.</summary>
        public const float WideModelFactor = 2f;

        /// <summary>The floor area of a model of this footprint and storeys, and what the zone allows on a plot of this area.</summary>
        public static bool IsDense(float floorArea, float allowedArea) =>
            allowedArea > 0f && floorArea >= allowedArea * DenseUseOfAllowedArea - 0.01f && floorArea <= allowedArea + 0.01f;

        /// <summary>
        /// The widths of the models that can grow in a zone, by where they go in a row, so plots are cut to fit them
        /// (see <see cref="PlotWidths"/>): models of the zone's group, no taller than it allows and shallow enough for its
        /// deepest plot. Of the models for anywhere (and the middle of a row) only the dense ones (<see cref="IsDense"/>,
        /// on a plot of the zone's middle depth) count when there are any.
        /// </summary>
        public static PlotWidths WidthsFor(ZoneRules zone, IReadOnlyList<CatalogAsset> growables)
        {
            var any = new SortedSet<float>();
            var anyDense = new SortedSet<float>();
            var endLeft = new SortedSet<float>();
            var endRight = new SortedSet<float>();
            var cornerLeft = new SortedSet<float>();
            var cornerRight = new SortedSet<float>();
            bool attached = zone.SideSetback < 0.5f;
            float gaps = 2f * zone.SideSetback;
            float typicalDepth = (zone.MinDepth + zone.MaxDepth) * 0.5f;
            if (growables != null)
            {
                // Only the game's world regions' models, and their own first where they have any (#962).
                var models = new List<AssetDefinition>();
                foreach (CatalogAsset a in growables)
                {
                    AssetDefinition d = a.Definition;
                    if (!d.Zones.Contains(zone.Group) || d.HeightMetres > zone.MaxHeight + 0.01 ||
                        d.DepthMetres > zone.MaxDepth - zone.FrontSetback - zone.RearSetback + 0.01 || d.WidthMetres <= 0 ||
                        !Regions.ActiveRegions.Shows(d))
                    {
                        continue;
                    }

                    models.Add(d);
                }

                Regions.ActiveRegions.KeepOwnFirst(models, m => m);
                foreach (AssetDefinition d in models)
                {
                    float w = (float)System.Math.Round(d.WidthMetres, 2);
                    float floor = w * (float)d.DepthMetres * System.Math.Max(1, d.Storeys);
                    bool dense = IsDense(floor, zone.MaxFloorAreaRatio * (w + gaps) * typicalDepth);
                    switch (d.Placement)
                    {
                        case "": any.Add(w); if (dense) anyDense.Add(w); break;
                        case "middle": if (attached) { any.Add(w); if (dense) anyDense.Add(w); } break;
                        case "end-left": if (attached) endLeft.Add(w); break;
                        case "end-right": if (attached) endRight.Add(w); break;
                        case "corner-left": if (attached) cornerLeft.Add(w); break;
                        case "corner-right": if (attached) cornerRight.Add(w); break;
                    }
                }
            }

            return new PlotWidths
            {
                Any = new List<float>(anyDense.Count > 0 ? anyDense : any).ToArray(),
                EndLeft = new List<float>(endLeft).ToArray(),
                EndRight = new List<float>(endRight).ToArray(),
                CornerLeft = new List<float>(cornerLeft).ToArray(),
                CornerRight = new List<float>(cornerRight).ToArray(),
            };
        }

        /// <summary>The use a growable type puts its floor area into.</summary>
        public static BuildingUse UseOf(BuildingType type) => type switch
        {
            BuildingType.Commercial => BuildingUse.Shops,
            BuildingType.Office => BuildingUse.Offices,
            BuildingType.Industrial => BuildingUse.Industry,
            BuildingType.Agricultural => BuildingUse.Farming,
            _ => BuildingUse.Housing,
        };

        /// <summary>The models of <paramref name="growables"/> that fit the plot, as buildings ready to place (without ground level and style).</summary>
        public static void Candidates(in Plot plot, ZoneRules zone, ConstructionRules construction,
            IReadOnlyList<CatalogAsset> growables, List<(CatalogAsset asset, Building building)> result)
        {
            result.Clear();
            if (zone == null || !zone.AllowsBuildings || growables == null) return;
            foreach (CatalogAsset asset in growables)
            {
                if (TryFit(plot, zone, construction, asset, 0f, out Building b))
                {
                    result.Add((asset, b));
                }
            }

            // Region first (#962): where the game's regions have a model of their own that fits, the base's do not grow.
            Regions.ActiveRegions.KeepOwnFirst(result, c => c.asset.Definition);
        }

        /// <summary>
        /// Picks a model that fits the plot. False when none does: the caller
        /// then generates a building instead. In a zone of attached buildings
        /// the plot's ends decide: a corner plot takes a corner model, the end
        /// of a row an end model with its gable on the open side, and a plot
        /// between neighbours a model for the middle of a row; models for
        /// anywhere come next, and a middle-of-row model at an open end (its
        /// party wall showing) only when nothing else fits. Detached zones take
        /// only models for anywhere. Among equals, models that fill the plot's
        /// width are preferred, so buildings stand close.
        /// </summary>
        public static bool TryPick(in Plot plot, ZoneRules zone, ConstructionRules construction,
            IReadOnlyList<CatalogAsset> growables, ref Random random, out Building building)
        {
            building = default;
            var fits = new List<(CatalogAsset, Building)>();
            Candidates(plot, zone, construction, growables, fits);
            if (fits.Count == 0) return false;

            bool attached = zone.SideSetback < 0.5f;
            float buildable = plot.Frontage - 2f * zone.SideSetback;

            // Dense zones grow dense models: where one that suits this plot uses most of the floor area allowed, the rest wait (#1170).
            float allowed = zone.MaxFloorAreaRatio * plot.Area.Area;
            bool anyDense = false;
            foreach ((CatalogAsset asset, Building b) in fits)
            {
                if (Rank(asset.Definition.Placement, plot.Ends, attached) >= 0 && IsDense(b.FloorArea, allowed)) anyDense = true;
            }

            int best = int.MaxValue;
            bool bestFills = false;
            var chosenFrom = new List<(CatalogAsset, Building)>();
            foreach ((CatalogAsset asset, Building b) in fits)
            {
                int rank = Rank(asset.Definition.Placement, plot.Ends, attached);
                if (rank < 0) continue;
                if (anyDense && !IsDense(b.FloorArea, allowed)) continue;
                float width = (float)asset.Definition.WidthMetres;
                bool fills = attached ? width >= buildable - 0.3f : width >= buildable * 0.75f;
                if (rank < best || (rank == best && fills && !bestFills))
                {
                    best = rank;
                    bestFills = fills;
                    chosenFrom.Clear();
                }

                if (rank == best && fills == bestFills) chosenFrom.Add((asset, b));
            }

            if (chosenFrom.Count == 0) return false;
            (CatalogAsset picked, Building chosen) = chosenFrom[random.NextInt(chosenFrom.Count)];
            Settle(plot, zone, picked, attached, ref random, ref chosen);
            building = chosen;
            return true;
        }

        /// <summary>
        /// How well a model's <see cref="AssetDefinition.Placement"/> suits a
        /// plot: 0 made for it (corner, end, middle of a row), 1 fine (anywhere),
        /// 2 only if nothing better (a middle-of-row model at an open end), -1 not
        /// at all. Left and right are as seen from the street.
        /// </summary>
        public static int Rank(string placement, PlotEnds ends, bool attached)
        {
            if (string.IsNullOrEmpty(placement)) return 1;
            if (!attached) return -1;
            bool openLeft = (ends & PlotEnds.OpenLeft) != 0, openRight = (ends & PlotEnds.OpenRight) != 0;
            switch (placement)
            {
                case "middle": return openLeft || openRight ? 2 : 0;
                case "end-left": return openLeft ? 0 : -1;
                case "end-right": return openRight ? 0 : -1;
                case "corner-left": return (ends & PlotEnds.CornerLeft) != 0 ? 0 : -1;
                case "corner-right": return (ends & PlotEnds.CornerRight) != 0 ? 0 : -1;
                default: return -1;
            }
        }

        /// <summary>
        /// The building a player chose for the plot (issue #707), under the rules a model that grows there keeps: the same
        /// fit, the same place in a row, the same place across the plot. Only the preference for dense models and for the
        /// region's own does not apply, as the player did the choosing. <see cref="GrowableRefusal.None"/> when it goes there.
        /// </summary>
        public static GrowableRefusal Choose(in Plot plot, ZoneRules zone, ConstructionRules construction, CatalogAsset asset,
            ref Random random, out Building building)
        {
            building = default;
            if (asset == null || zone == null || !zone.AllowsBuildings) return GrowableRefusal.NotGrowable;
            GrowableRefusal refusal = Fit(plot, zone, construction, asset, 0f, out Building b);
            if (refusal != GrowableRefusal.None) return refusal;
            bool attached = zone.SideSetback < 0.5f;
            if (Rank(asset.Definition.Placement, plot.Ends, attached) < 0) return GrowableRefusal.WrongPlaceInRow;
            Settle(plot, zone, asset, attached, ref random, ref b);
            building = b;
            return GrowableRefusal.None;
        }

        // Where across the plot a chosen model stands, and its style.
        static void Settle(in Plot plot, ZoneRules zone, CatalogAsset picked, bool attached, ref Random random, ref Building chosen)
        {
            float buildable = plot.Frontage - 2f * zone.SideSetback;
            float slack = math.max(0f, (buildable - (float)picked.Definition.WidthMetres) * 0.5f);
            if (!attached)
            {
                // A detached building sits anywhere across what the setbacks leave free.
                chosen.Footprint.Centre += plot.Area.Right * random.NextFloat(-slack, slack);
            }
            else if (slack > 0f)
            {
                // Narrower than its plot: against the neighbour, so the row stays closed.
                bool openLeft = (plot.Ends & PlotEnds.OpenLeft) != 0, openRight = (plot.Ends & PlotEnds.OpenRight) != 0;
                if (openLeft != openRight) chosen.Footprint.Centre += plot.Area.Right * (openLeft ? -slack : slack);
            }

            chosen.StyleSeed = random.NextUInt();
        }

        /// <summary>Whether one model fits the plot under the zone's rules, and the building it makes there.</summary>
        public static bool TryFit(in Plot plot, ZoneRules zone, ConstructionRules construction, CatalogAsset asset, float lateralOffset, out Building b) =>
            Fit(plot, zone, construction, asset, lateralOffset, out b) == GrowableRefusal.None;

        /// <summary><see cref="TryFit"/>, saying why not (<see cref="GrowableFit"/>).</summary>
        public static GrowableRefusal Fit(in Plot plot, ZoneRules zone, ConstructionRules construction, CatalogAsset asset, float lateralOffset, out Building b)
        {
            b = default;
            AssetDefinition d = asset.Definition;
            if (!AssetDefinition.IsGrowable(d.Type)) return GrowableRefusal.NotGrowable;
            if (!d.Zones.Contains(zone.Group)) return GrowableRefusal.WrongZone;

            float width = (float)d.WidthMetres, depth = (float)d.DepthMetres, height = (float)d.HeightMetres;
            int storeys = math.max(1, d.Storeys);
            float plotArea = plot.Area.Area;
            var room = new GrowableFit.Room(plot.Frontage - 2f * zone.SideSetback, plot.Depth - zone.FrontSetback - zone.RearSetback,
                zone.MaxHeight, plotArea, zone.MaxSiteCoverage, zone.MaxFloorAreaRatio);
            GrowableRefusal size = GrowableFit.Size(width, depth, height, storeys, room, MinUseOfAllowedArea);
            if (size != GrowableRefusal.None) return size;
            float footprintArea = width * depth;
            float floorArea = footprintArea * storeys;

            // How the floor area divides: homes in flats of the usual size, the rest to the model's type.
            BuildingUse main = UseOf(d.Type);
            float housing, other;
            if (main == BuildingUse.Housing)
            {
                other = d.Jobs > 0 ? math.min(footprintArea, floorArea * 0.5f) : 0f;
                housing = floorArea - other;
                if (d.Households <= 0) return GrowableRefusal.WrongUses;
            }
            else
            {
                housing = d.Households > 0 ? math.min(floorArea * 0.9f, d.Households * BuildingGenerator.FlatArea) : 0f;
                other = floorArea - housing;
            }

            // Business floor in a housing model is shops when the zone allows them, else offices.
            BuildingUse otherUse = main != BuildingUse.Housing ? main
                : zone.Share(BuildingUse.Shops).HasValue ? BuildingUse.Shops : BuildingUse.Offices;
            var area = new float[ZoneRules.UseCount];
            area[(int)BuildingUse.Housing] += housing;
            area[(int)otherUse] += other;
            var least = new float[ZoneRules.UseCount];
            var most = new float[ZoneRules.UseCount];
            for (int u = 0; u < ZoneRules.UseCount; u++)
            {
                UseShare? rule = zone.Share((BuildingUse)u);
                least[u] = rule.HasValue ? rule.Value.MinMilli / 1000f : 0f;
                most[u] = rule.HasValue ? rule.Value.MaxMilli / 1000f : 0f;
            }

            GrowableRefusal uses = GrowableFit.Uses(area, floorArea, least, most);
            if (uses != GrowableRefusal.None) return uses;

            var footprint = new Rect2(
                plot.FrontMiddle - plot.Area.Forward * (zone.FrontSetback + depth * 0.5f) + plot.Area.Right * lateralOffset,
                plot.Area.Forward,
                new float2(width * 0.5f, depth * 0.5f));
            float floorHeight = height / storeys;
            b = new Building
            {
                Plot = plot.Area,
                PlotKey = plot.Key,
                Footprint = footprint,
                Zone = plot.Zone,
                Floors = (byte)math.min(storeys, 255),
                GroundFloorHeight = floorHeight,
                UpperFloorHeight = floorHeight,
                BasementLevelHeight = BuildingGenerator.BasementLevelHeight,
                Roof = RoofKind.Flat,
                RoofHeight = 0f,
                HousingArea = area[(int)BuildingUse.Housing],
                ShopsArea = area[(int)BuildingUse.Shops],
                OfficesArea = area[(int)BuildingUse.Offices],
                IndustryArea = area[(int)BuildingUse.Industry],
                FarmingArea = area[(int)BuildingUse.Farming],
                Homes = d.Households,
                Jobs = d.Jobs,
                AssetKey = asset.Key,
            };

            BuildingGenerator.Parking(ref b, plot, zone, construction, plotArea, math.max(1, d.BasementLevels));
            return b.ParkingSurface + b.ParkingUnderground >= b.ParkingRequired ? GrowableRefusal.None : GrowableRefusal.NoParking;
        }
    }
}
