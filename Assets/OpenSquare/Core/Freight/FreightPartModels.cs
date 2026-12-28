using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// The models a loading place or store is drawn with (#1363), from the generator <c>Tools/assets/freight_parts.py</c>
    /// in <c>core.freight-parts</c>, and where each stands (<see cref="Pieces(LoadingPlaceKind, float, float, int, PlaceFlags, float, List{PartPiece})"/>).
    /// A place's own axes: across +X, along +Z, the origin the ground in the middle of its footprint. Its track is on +X
    /// (<c>PlatformGeometry.TrackToEdge</c> from its edge), as the station parts' edge is; the view turns it half round when
    /// the track is on its other side. Lorry docks have the road on +X. A place on both sides of its track is centred on
    /// it. A ramp rises towards +Z. Every piece stays on the footprint but for what works over the track, which reaches at
    /// most <see cref="MaxReach"/> past the edge. Unity-free.
    /// </summary>
    public static class FreightPartModels
    {
        // The sizes (along, across, height) are the generator's DESIGN table, each model's bounding box;
        // FreightPartModelsTests checks them against its asset.toml. Every id is written in full, never put together.
        public static readonly PartModel Runway = new PartModel("core.freight-parts/freight-rmg-runway", 10f, 0.9f, 0.2f, PartModelFit.Sections);
        public static readonly PartModel Portal = new PartModel("core.freight-parts/freight-rmg-portal", 16f, 33.4f, 18f, PartModelFit.Footprint);
        public static readonly PartModel TyredPortal = new PartModel("core.freight-parts/freight-rtg-portal", 12f, 23.5f, 18f, PartModelFit.Footprint);
        public static readonly PartModel ReachStacker = new PartModel("core.freight-parts/freight-reach-stacker", 4.2f, 11.5f, 4.7f, PartModelFit.Footprint);
        public static readonly PartModel Container = new PartModel("core.freight-parts/freight-container", 12.19f, 2.44f, 2.59f, PartModelFit.Footprint);
        public static readonly PartModel ContainerRed = new PartModel("core.freight-parts/freight-container-red", 12.19f, 2.44f, 2.59f, PartModelFit.Footprint);
        public static readonly PartModel ContainerGreen = new PartModel("core.freight-parts/freight-container-green", 12.19f, 2.44f, 2.59f, PartModelFit.Footprint);
        public static readonly PartModel ContainerGrey = new PartModel("core.freight-parts/freight-container-grey", 12.19f, 2.44f, 2.59f, PartModelFit.Footprint);
        public static readonly PartModel ContainerReefer = new PartModel("core.freight-parts/freight-container-reefer", 12.19f, 2.44f, 2.59f, PartModelFit.Footprint);
        public static readonly PartModel DockDoor = new PartModel("core.freight-parts/freight-dock-door", 4f, 2f, 5.2f, PartModelFit.Sections);
        public static readonly PartModel DockShed = new PartModel("core.freight-parts/freight-dock-shed", 10f, 20f, 7.2f, PartModelFit.Sections);
        public static readonly PartModel OpenDock = new PartModel("core.freight-parts/freight-open-dock", 10f, 6f, 1.1f, PartModelFit.Sections);
        public static readonly PartModel CarRamp = new PartModel("core.freight-parts/freight-car-ramp", 12f, 4f, 2.3f, PartModelFit.Footprint);
        public static readonly PartModel BulkLoader = new PartModel("core.freight-parts/freight-bulk-loader", 8f, 13.4f, 17f, PartModelFit.Footprint);
        public static readonly PartModel Conveyor = new PartModel("core.freight-parts/freight-conveyor", 1.8f, 15f, 9f, PartModelFit.Rise);
        public static readonly PartModel UnloadingPit = new PartModel("core.freight-parts/freight-unloading-pit", 12f, 8f, 5.5f, PartModelFit.Footprint);
        public static readonly PartModel RotaryDumper = new PartModel("core.freight-parts/freight-rotary-dumper", 24f, 14.2f, 10f, PartModelFit.Footprint);
        public static readonly PartModel GrabCrane = new PartModel("core.freight-parts/freight-grab-crane", 10f, 15.4f, 17f, PartModelFit.Footprint);
        public static readonly PartModel TankRack = new PartModel("core.freight-parts/freight-tank-rack", 18.5f, 5.7f, 7f, PartModelFit.Sections);
        public static readonly PartModel GasRack = new PartModel("core.freight-parts/freight-gas-rack", 18.5f, 5.7f, 7f, PartModelFit.Sections);
        public static readonly PartModel Tank = new PartModel("core.freight-parts/freight-tank", 14f, 14f, 10.4f, PartModelFit.Rise);
        public static readonly PartModel TankFood = new PartModel("core.freight-parts/freight-tank-food", 14f, 14f, 12f, PartModelFit.Rise);
        public static readonly PartModel GasTank = new PartModel("core.freight-parts/freight-gas-tank", 14f, 14f, 13f, PartModelFit.Rise);
        public static readonly PartModel Silo = new PartModel("core.freight-parts/freight-silo", 8f, 8f, 20f, PartModelFit.Rise);
        public static readonly PartModel Stockpile = new PartModel("core.freight-parts/freight-stockpile", 10f, 10f, 3.5f, PartModelFit.Rise);
        public static readonly PartModel LogStack = new PartModel("core.freight-parts/freight-log-stack", 6f, 3f, 3f, PartModelFit.Footprint);
        public static readonly PartModel SteelHall = new PartModel("core.freight-parts/freight-steel-hall", 10f, 33.4f, 14f, PartModelFit.Sections);
        public static readonly PartModel HallCrane = new PartModel("core.freight-parts/freight-hall-crane", 4.8f, 31f, 4.65f, PartModelFit.Footprint);
        public static readonly PartModel Forklift = new PartModel("core.freight-parts/freight-forklift", 1.2f, 3.6f, 2.2f, PartModelFit.Footprint);
        public static readonly PartModel TrailerModule = new PartModel("core.freight-parts/freight-trailer-module", 16.4f, 14f, 1.2f, PartModelFit.Footprint);
        public static readonly PartModel Trailer = new PartModel("core.freight-parts/freight-trailer", 13.7f, 2.55f, 4f, PartModelFit.Footprint);
        public static readonly PartModel RollingRamp = new PartModel("core.freight-parts/freight-rolling-ramp", 30f, 6f, 1.6f, PartModelFit.Footprint);
        public static readonly PartModel RollCage = new PartModel("core.freight-parts/freight-roll-cage", 0.8f, 0.72f, 1.8f, PartModelFit.Footprint);
        public static readonly PartModel ParcelLift = new PartModel("core.freight-parts/freight-parcel-lift", 2.6f, 2.4f, 3.3f, PartModelFit.Footprint);
        public static readonly PartModel ParcelBelt = new PartModel("core.freight-parts/freight-parcel-belt", 5f, 1.2f, 1.1f, PartModelFit.Sections);
        public static readonly PartModel Car = new PartModel("core.freight-parts/freight-car", 4.4f, 1.8f, 1.5f, PartModelFit.Footprint);
        public static readonly PartModel CarBlue = new PartModel("core.freight-parts/freight-car-blue", 4.4f, 1.8f, 1.5f, PartModelFit.Footprint);
        public static readonly PartModel CarGrey = new PartModel("core.freight-parts/freight-car-grey", 4.4f, 1.8f, 1.5f, PartModelFit.Footprint);
        public static readonly PartModel LorryBay = new PartModel("core.freight-parts/freight-lorry-bay", 18f, 4f, 0.06f, PartModelFit.Footprint);

        /// <summary>The ramp animals walk up: along the track at its landing, its slope across, from the back.</summary>
        public static readonly PartModel LivestockRamp = new PartModel("core.freight-parts/freight-livestock-ramp", 10f, 6f, 2.6f, PartModelFit.Footprint);
        /// <summary>A pen for 25 head, empty; pens stand edge to edge.</summary>
        public static readonly PartModel LivestockPen = new PartModel("core.freight-parts/freight-livestock-pen", 8f, 5f, 1.6f, PartModelFit.Footprint);
        /// <summary>Eight standing cattle; two such groups fill a pen (<see cref="Pens"/>).</summary>
        public static readonly PartModel Cattle = new PartModel("core.freight-parts/freight-cattle", 3.6f, 4.38f, 1.46f, PartModelFit.Footprint);

        /// <summary>The diamond sign at a place or store marked for dangerous goods (<see cref="Sign"/>).</summary>
        public static readonly PartModel HazardSign = new PartModel("core.freight-parts/freight-hazard-sign", 0.8f, 0.12f, 2.4f, PartModelFit.Footprint);
        /// <summary>The bar up a tank's side, as high as its liquid stands.</summary>
        public static readonly PartModel TankLevel = new PartModel("core.freight-parts/freight-tank-level", 0.5f, 0.1f, 2f, PartModelFit.Rise);

        /// <summary>A terminal's gate: two lanes along Z, 11 m across.</summary>
        public static readonly PartModel Gate = new PartModel("core.freight-parts/freight-gate", 6f, 11f, 5.6f, PartModelFit.Footprint);
        /// <summary>The mast that lights a yard.</summary>
        public static readonly PartModel Floodlight = new PartModel("core.freight-parts/freight-floodlight", 1f, 2.6f, 25f, PartModelFit.Footprint);
        /// <summary>At the end of a track; the train comes from its -Z.</summary>
        public static readonly PartModel BufferStop = new PartModel("core.freight-parts/freight-buffer-stop", 2.4f, 2.9f, 1.5f, PartModelFit.Footprint);
        /// <summary>The control tower beside a hump.</summary>
        public static readonly PartModel HumpTower = new PartModel("core.freight-parts/freight-hump-tower", 8f, 8f, 15f, PartModelFit.Footprint);

        /// <summary>Every model of the pack but its vehicles.</summary>
        public static readonly IReadOnlyList<PartModel> All = new[]
        {
            Runway, Portal, TyredPortal, ReachStacker, Container, ContainerRed, ContainerGreen, ContainerGrey, ContainerReefer, DockDoor, DockShed, OpenDock,
            CarRamp, BulkLoader, Conveyor, UnloadingPit, RotaryDumper, GrabCrane, TankRack, GasRack, Tank, TankFood, GasTank, Silo, Stockpile, LogStack,
            SteelHall, HallCrane, Forklift, TrailerModule, Trailer, RollingRamp, RollCage, ParcelLift, ParcelBelt, Car, CarBlue, CarGrey, LorryBay,
            Gate, Floodlight, BufferStop, HumpTower, HazardSign, TankLevel, LivestockRamp, LivestockPen, Cattle,
        };

        /// <summary>The furthest any piece reaches past its place's edge over the track, metres: a gantry over a place 46 m wide.</summary>
        public const float MaxReach = 5.3f;

        /// <summary>A dock's floor over the ground, metres.</summary>
        public const float DockHeight = 1.1f;

        // How far the models that work over the track reach past the edge as built (the generator's REACH).
        const float CraneReach = 3.4f, DumperReach = 4.2f, RackReach = 1.7f, HallCraneReach = 2.4f;

        // The underside of the hall crane's magnet beam, so that its trucks hang on the hall's runways.
        const float HallCraneUp = 6.2f;

        // The gantry's and the steel hall's own footprint across, and the rails' distance in from its edges.
        const float SpanBuilt = 30f, RunwayInset = 0.5f;

        // Containers stand this far apart across and along; bays of cars, trailers and logs likewise, with their aisles.
        const float RowPitch = 2.85f, BayPitch = 12.7f;

        // Under this share of its size a machine is left out rather than drawn as a toy (the parts of converted yards are tiny).
        const float SmallestMachine = 0.6f;

        static void Add(List<PartPiece> into, in PartModel m, float across, float up, float along, float sx = 1f, float sy = 1f, float sz = 1f, bool turn = false) =>
            into.Add(new PartPiece { Id = m.Id, Across = across, Up = up, Along = along, Turn = turn, ScaleX = sx, ScaleY = sy, ScaleZ = sz });

        /// <summary>One model repeated along <paramref name="length"/>, each stretched a little so that a whole number fit.</summary>
        static void Sections(List<PartPiece> into, in PartModel m, float length, float across, float up, float sx, float sy = 1f, bool turn = false)
        {
            int n = StationPartModels.SectionCount(length, m.Length);
            float each = length / n;
            for (int i = 0; i < n; i++) Add(into, m, across, up, -length * 0.5f + (i + 0.5f) * each, sx, sy, each / m.Length, turn);
        }

        /// <summary>A machine at the track's edge, one in the middle of each position, made smaller where the place is; none where it would be a toy.</summary>
        static bool AtEdge(List<PartPiece> into, in PartModel m, float reach, float length, float width, int positions)
        {
            float pitch = length / positions;
            float s = Math.Min(1f, width / (m.Width - reach));
            float sz = Math.Min(1f, pitch / m.Length);
            if (Math.Min(s, sz) < SmallestMachine) return false;
            float across = width * 0.5f + reach * s - m.Width * s * 0.5f;
            for (int i = 0; i < positions; i++) Add(into, m, across, 0f, -length * 0.5f + (i + 0.5f) * pitch, s, 1f, sz);
            return true;
        }

        /// <summary>A number from 0 to 1 that is always the same for the same stack, bay or car.</summary>
        static float Scatter(int a, int b)
        {
            uint h = (uint)a * 0x9E3779B1u ^ ((uint)b + 1u) * 0x85EBCA6Bu;
            h ^= h >> 15;
            h *= 0xC2B2AE35u;
            h ^= h >> 13;
            return (h & 0xFFFFu) / 65536f;
        }

        static PartModel Box(int row, int bay, int tier, bool reefer)
        {
            // Chilled containers stand together, by their sockets.
            if (reefer && row % 3 == 0) return ContainerReefer;
            float f = Scatter(row * 7 + tier, bay * 3 + tier);
            return f < 0.35f ? Container : f < 0.6f ? ContainerRed : f < 0.8f ? ContainerGreen : ContainerGrey;
        }

        /// <summary>Containers in rows from <paramref name="x0"/> across and in bays along, each stack as high as the fill says, some a tier more than others.</summary>
        static void Boxes(List<PartPiece> into, float x0, float width, float length, int tiers, float up, float fill, bool reefer)
        {
            int rows = Math.Max(1, (int)((width + RowPitch - Container.Width + 0.001f) / RowPitch));
            int bays = Math.Max(1, (int)((length + BayPitch - Container.Length + 0.001f) / BayPitch));
            float sx = Math.Min(1f, width / Container.Width), sz = Math.Min(1f, length / bays / Container.Length);
            float across = Container.Width * sx * 0.5f, pitch = length / bays;
            for (int r = 0; r < rows; r++)
            {
                for (int b = 0; b < bays; b++)
                {
                    int high = Math.Min(tiers, (int)(fill * tiers + Scatter(r, b)));
                    if (fill >= 1f) high = tiers;
                    for (int t = 0; t < high; t++)
                    {
                        Add(into, Box(r, b, t, reefer), x0 + across + r * RowPitch, up + t * Container.Rise, -length * 0.5f + (b + 0.5f) * pitch, sx, 1f, sz, ((r + b + t) & 1) != 0);
                    }
                }
            }
        }

        /// <summary>One thing in each of a grid of bays, the first ones filled first; how many bays there are.</summary>
        static void Bays(List<PartPiece> into, in PartModel m, float x0, float width, float length, float across, float along, float fill, bool turnAlternate = false)
        {
            int nx = Math.Max(1, (int)((width + 0.001f) / across)), nz = Math.Max(1, (int)((length + 0.001f) / along));
            float px = width / nx, pz = length / nz;
            float sx = Math.Min(1f, px / m.Width), sz = Math.Min(1f, pz / m.Length);
            int count = Filled(nx * nz, fill);
            for (int i = 0; i < count; i++)
            {
                int ix = i % nx, iz = i / nx;
                Add(into, m, x0 + (ix + 0.5f) * px, 0f, -length * 0.5f + (iz + 0.5f) * pz, sx, 1f, sz, turnAlternate && (iz & 1) != 0);
            }
        }

        /// <summary>How many of <paramref name="places"/> are taken: at least one as soon as there is anything.</summary>
        static int Filled(int places, float fill) => fill <= 0f ? 0 : Math.Max(1, Math.Min(places, (int)Math.Round(places * fill)));

        /// <summary>New cars, two rows nose to tail between aisles.</summary>
        static void Cars(List<PartPiece> into, float x0, float width, float length, float fill)
        {
            const float across = 2.5f, bay = 5f, aisle = 6f;
            int nx = Math.Max(1, (int)((width + 0.001f) / across));
            float px = width / nx, sx = Math.Min(1f, px / 2f);
            // The rows along: a pair of bays, an aisle, a pair of bays...
            var rows = new List<float>();
            for (float z = 0f; z + bay <= length + 0.001f; z += rows.Count % 2 == 0 ? bay + aisle : bay) rows.Add(z + bay * 0.5f - length * 0.5f);
            float sz = 1f;
            if (rows.Count == 0)
            {
                rows.Add(0f);
                sz = Math.Min(1f, length / bay);
            }

            int count = Filled(nx * rows.Count, fill);
            for (int i = 0; i < count; i++)
            {
                int ix = i % nx, iz = i / nx;
                float f = Scatter(ix, iz);
                Add(into, f < 0.5f ? Car : f < 0.75f ? CarGrey : CarBlue, x0 + (ix + 0.5f) * px, 0f, rows[iz], sx, 1f, sz, (iz & 1) != 0);
            }
        }

        /// <summary>Animal pens edge to edge, a little stretched to fill their ground, and the cattle in them, two groups a pen.</summary>
        static void Pens(List<PartPiece> into, float x0, float width, float length, float fill)
        {
            const float most = 1.25f, group = 1.95f;
            int nx = Math.Max(1, (int)((width + 0.001f) / LivestockPen.Width)), nz = Math.Max(1, (int)((length + 0.001f) / LivestockPen.Length));
            float sx = Math.Min(most, width / nx / LivestockPen.Width), sz = Math.Min(most, length / nz / LivestockPen.Length);
            float px = LivestockPen.Width * sx, pz = LivestockPen.Length * sz, left = x0 + (width - nx * px) * 0.5f;
            // Animals are not stretched, only made smaller where the pen is.
            float s = Math.Min(1f, Math.Min(sx, sz));
            int groups = Filled(2 * nx * nz, fill);
            for (int i = 0; i < nx * nz; i++)
            {
                float across = left + (i % nx + 0.5f) * px, along = (i / nx + 0.5f - nz * 0.5f) * pz;
                Add(into, LivestockPen, across, 0f, along, sx, 1f, sz);
                for (int g = 0; g < 2 && 2 * i + g < groups; g++) Add(into, Cattle, across, 0f, along + (g == 0 ? -group : group) * sz, s, s, s, Scatter(i, g) < 0.5f);
            }
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        static bool Sized(float length, float width) => length > 0f && width > 0f && !float.IsInfinity(length) && !float.IsInfinity(width);

        /// <summary>
        /// Adds the pieces of a place; <paramref name="fill"/>, 0 to 1, is how full its buffer is. None for a kind without
        /// models: what airports report (#1421).
        /// </summary>
        public static void Pieces(LoadingPlaceKind kind, float length, float width, int positions, PlaceFlags flags, float fill, List<PartPiece> into)
        {
            if (!Sized(length, width)) return;
            int n = Math.Max(1, positions);
            fill = Clamp(fill, 0f, 1f);
            float half = width * 0.5f, pitch = length / n;
            bool reefer = (flags & PlaceFlags.Reefer) != 0;
            switch (kind)
            {
                case LoadingPlaceKind.ContainerGantry:
                {
                    float s = width / SpanBuilt, inset = RunwayInset * s;
                    if (s >= SmallestMachine)
                    {
                        Sections(into, Runway, length, half - inset, 0f, Math.Min(1f, s));
                        Sections(into, Runway, length, inset - half, 0f, Math.Min(1f, s));
                        for (int i = 0; i < n; i++)
                        {
                            Add(into, Portal, CraneReach * 0.5f * s, 0f, -length * 0.5f + (i + 0.5f) * pitch, s, 1f, Math.Min(1f, pitch / Portal.Length));
                        }

                        // Up to six rows between the back rail and the lorries' lane.
                        Boxes(into, -half + 2f, Math.Min(6 * RowPitch, width - 8f), length, 2, 0f, fill, reefer);
                    }
                    else
                    {
                        Boxes(into, -half, width, length, 2, 0f, Math.Max(fill, 0.5f), reefer);
                    }

                    break;
                }
                case LoadingPlaceKind.ContainerPad:
                {
                    if (AtEdge(into, ReachStacker, 0f, length, width, n))
                    {
                        // Behind the machines, with room for them to turn.
                        float room = width - ReachStacker.Width - 1f;
                        if (room >= Container.Width) Boxes(into, -half, room, length, 2, 0f, fill, reefer);
                    }
                    else
                    {
                        Boxes(into, -half, width, length, 2, 0f, Math.Max(fill, 0.5f), reefer);
                    }

                    break;
                }
                case LoadingPlaceKind.ContainerPlatform:
                {
                    Sections(into, OpenDock, length, 0f, 0f, width / OpenDock.Width);
                    // Forklifts for containers are twice a pallet truck's size.
                    const float heavy = 2f;
                    float deep = Forklift.Width * heavy;
                    if (width < deep) break;
                    for (int i = 0; i < n; i++)
                    {
                        Add(into, Forklift, half - 0.4f - deep * 0.5f, DockHeight, -length * 0.5f + (i + 0.5f) * pitch, heavy * (width < deep + 0.8f ? 0.9f : 1f), heavy, heavy);
                    }

                    float behind = width - deep - 1f;
                    if (behind >= Container.Width) Boxes(into, -half, behind, length, 2, DockHeight, fill, reefer);
                    break;
                }
                case LoadingPlaceKind.TrailerTransfer:
                {
                    float sx = Math.Min(1.15f, width / TrailerModule.Width), sz = Math.Min(1f, pitch / TrailerModule.Length);
                    for (int i = 0; i < n; i++) Add(into, TrailerModule, 0f, 0f, -length * 0.5f + (i + 0.5f) * pitch, sx, 1f, sz);
                    // Trailers wait beside the modules only where they are clear of the turning beds.
                    float side = half - 1.4f;
                    if (side - Trailer.Width * 0.5f < 7.2f * sx || pitch < Trailer.Length) break;
                    int waiting = Filled(2 * n, fill);
                    for (int i = 0; i < waiting; i++)
                    {
                        Add(into, Trailer, i % 2 == 0 ? side : -side, 0f, -length * 0.5f + (i / 2 + 0.5f) * pitch, 1f, 1f, 1f, i % 2 != 0);
                    }

                    break;
                }
                case LoadingPlaceKind.RollingRoadRamp:
                {
                    float sx = Math.Min(1f, width / RollingRamp.Width);
                    Add(into, RollingRamp, half - RollingRamp.Width * sx * 0.5f, 0f, 0f, sx, 1f, length / RollingRamp.Length);
                    break;
                }
                case LoadingPlaceKind.GoodsDockRail:
                {
                    bool shed = width >= DockShed.Width * 0.5f;
                    Sections(into, shed ? DockShed : OpenDock, length, 0f, 0f, width / (shed ? DockShed.Width : OpenDock.Width));
                    // The forklifts on the dock between the shed and the train.
                    float deep = shed ? 4f * width / DockShed.Width : width;
                    if (deep < 2.4f) break;
                    float s = Math.Min(1f, (deep - 0.4f) / Forklift.Width);
                    for (int i = 0; i < n; i++) Add(into, Forklift, half - deep * 0.5f, DockHeight, -length * 0.5f + (i + 0.35f) * pitch, s, 1f, 1f, (i & 1) != 0);
                    break;
                }
                case LoadingPlaceKind.GoodsDockRoad:
                {
                    // The shed at the back, its doors towards the road, and the yard the lorries turn in before them.
                    float deep = Clamp(width - 25f, width * 0.35f, 40f), door = Math.Min(DockDoor.Width, width * 0.1f);
                    Sections(into, DockShed, length, -half + (deep - door) * 0.5f, 0f, (deep - door) / DockShed.Width, 1f, true);
                    for (int i = 0; i < n; i++)
                    {
                        Add(into, DockDoor, -half + deep - door * 0.5f, 0f, -length * 0.5f + (i + 0.5f) * pitch, door / DockDoor.Width, 1f, Math.Min(1.5f, pitch / DockDoor.Length));
                    }

                    break;
                }
                case LoadingPlaceKind.VehicleRamp:
                {
                    float sx = Math.Min(1f, width / CarRamp.Width), sz = Math.Min(1f, length / CarRamp.Length);
                    Add(into, CarRamp, half - CarRamp.Width * sx * 0.5f, 0f, length * 0.5f - CarRamp.Length * sz * 0.5f, sx, 1f, sz);
                    float room = width - CarRamp.Width - 1f;
                    if (room >= 2.5f) Cars(into, -half, room, length, fill);
                    break;
                }
                case LoadingPlaceKind.BulkLoader:
                {
                    if (!AtEdge(into, BulkLoader, CraneReach, length, width, n))
                    {
                        Add(into, Silo, 0f, 0f, 0f, Math.Min(1f, width / Silo.Width), Clamp(width / Silo.Width, 0.3f, 1f), Math.Min(1f, length / Silo.Length));
                        break;
                    }

                    // A belt from the back up to each silo's head, which stands 4 m in from the edge.
                    float run = width - 4f;
                    if (run < 12f) break;
                    for (int i = 0; i < n; i++)
                    {
                        float at = -length * 0.5f + (i + 0.5f) * pitch;
                        Add(into, Conveyor, -half + run * 0.5f, 0f, at, run / Conveyor.Width, 1.8f, 1f);
                        if (fill > 0f && pitch >= 24f && width >= 20f)
                        {
                            float f = (float)Math.Pow(fill, 1.0 / 3.0) * 0.9f;
                            Add(into, Stockpile, -half + 5f, 0f, at + 6.5f, f, f, f);
                        }
                    }

                    break;
                }
                case LoadingPlaceKind.BulkPit:
                    if (!AtEdge(into, UnloadingPit, 0f, length, width, n))
                    {
                        Add(into, UnloadingPit, 0f, 0f, 0f, Math.Min(1f, width / UnloadingPit.Width), Clamp(width / UnloadingPit.Width, 0.5f, 1f), Math.Min(1f, length / UnloadingPit.Length));
                    }

                    break;
                case LoadingPlaceKind.RotaryDumper:
                {
                    if (!AtEdge(into, RotaryDumper, DumperReach, length, width, n))
                    {
                        Add(into, UnloadingPit, 0f, 0f, 0f, Math.Min(1f, width / UnloadingPit.Width), 1f, Math.Min(1f, length / UnloadingPit.Length));
                        break;
                    }

                    // The belt away from the hall, rising to the back of the place.
                    float run = width - (RotaryDumper.Width - DumperReach);
                    if (run < 6f) break;
                    for (int i = 0; i < n; i++)
                    {
                        Add(into, Conveyor, -half + run * 0.5f, 0f, -length * 0.5f + (i + 0.5f) * pitch, run / Conveyor.Width, 1f, 1f, true);
                    }

                    break;
                }
                case LoadingPlaceKind.BulkGrab:
                    if (!AtEdge(into, GrabCrane, CraneReach, length, width, n)) Pile(into, 0f, width, length, Math.Max(fill, 0.3f));
                    break;
                case LoadingPlaceKind.TankRack:
                case LoadingPlaceKind.GasRack:
                {
                    PartModel rack = kind == LoadingPlaceKind.GasRack ? GasRack : TankRack;
                    float s = Math.Min(1f, width / (rack.Width - RackReach));
                    for (int i = 0; i < n; i++)
                    {
                        Add(into, rack, half + RackReach * s - rack.Width * s * 0.5f, 0f, -length * 0.5f + (i + 0.5f) * pitch, s, 1f, pitch / rack.Length);
                    }

                    break;
                }
                case LoadingPlaceKind.TimberYard:
                {
                    bool crane = AtEdge(into, GrabCrane, CraneReach, length, width, n);
                    float room = crane ? width - (GrabCrane.Width - CraneReach) : width;
                    if (room >= 2.4f) Bays(into, LogStack, -half, room, length, 3.6f, 7f, crane ? fill : Math.Max(fill, 0.1f));
                    break;
                }
                case LoadingPlaceKind.SteelHall:
                {
                    float s = width / SpanBuilt;
                    Sections(into, SteelHall, length, CraneReach * 0.5f * s, 0f, s);
                    // A crane at each position, a quarter of the way along a section: clear of the columns in its middle.
                    float each = length / StationPartModels.SectionCount(length, SteelHall.Length);
                    for (int i = 0; i < n; i++)
                    {
                        float at = ((int)((i + 0.5f) * pitch / each) + 0.25f) * each;
                        Add(into, HallCrane, half + HallCraneReach * s - HallCrane.Width * s * 0.5f, HallCraneUp, at - length * 0.5f, s, 1f, Math.Min(1f, each / SteelHall.Length));
                    }

                    break;
                }
                case LoadingPlaceKind.LivestockRamp:
                {
                    // One ramp in the middle; on a wide place the pens the animals come from stand behind it.
                    float sx = Math.Min(1f, width / LivestockRamp.Width), sz = Math.Min(1f, length / LivestockRamp.Length);
                    Add(into, LivestockRamp, half - LivestockRamp.Width * sx * 0.5f, 0f, 0f, sx, 1f, sz);
                    float room = width - LivestockRamp.Width;
                    if (room >= LivestockPen.Width) Pens(into, -half, room, length, fill);
                    break;
                }
                case LoadingPlaceKind.ParcelPlatform:
                {
                    // At the back of the platform: the lift at one end, the belt along the rest; the cages between them and the 2 m kept clear at the edge.
                    float deep = Math.Min(ParcelBelt.Width, width * 0.4f);
                    bool lift = length >= 15f && width >= ParcelLift.Width + 1.5f;
                    float belt = lift ? length - ParcelLift.Length - 1f : length;
                    int sections = StationPartModels.SectionCount(belt, ParcelBelt.Length);
                    for (int i = 0; i < sections; i++)
                    {
                        Add(into, ParcelBelt, -half + deep * 0.5f, 0f, length * 0.5f - (i + 0.5f) * belt / sections, deep / ParcelBelt.Width, 1f, belt / sections / ParcelBelt.Length);
                    }

                    if (lift) Add(into, ParcelLift, -half + ParcelLift.Width * 0.5f, 0f, -length * 0.5f + ParcelLift.Length * 0.5f);
                    float room = width - deep - 2.2f;
                    if (room < RollCage.Width) break;
                    // In groups along the belt, at most three rows deep.
                    int rows = Math.Min(3, Math.Max(1, (int)(room / 0.9f))), places = Math.Max(1, (int)(belt / 1.1f));
                    int count = Filled(rows * places, fill);
                    for (int i = 0; i < count; i++)
                    {
                        Add(into, RollCage, -half + deep + 0.1f + RollCage.Width * 0.5f + i % rows * 0.9f, 0f, length * 0.5f - (i / rows + 0.5f) * belt / places);
                    }

                    break;
                }
            }
        }

        /// <summary>
        /// Whether a place or a store has the sign: it is marked for dangerous goods, or it is a rack or a tank for anything
        /// but food, which needs no mark.
        /// </summary>
        public static bool HasSign(PlaceFlags flags, TankProduct product) => (flags & PlaceFlags.DangerousGoods) != 0 || (product != TankProduct.None && product != TankProduct.Food);

        /// <summary>The sign, at the back corner of its ground, away from the track or the road.</summary>
        public static void Sign(float length, float width, List<PartPiece> into)
        {
            if (!Sized(length, width) || width < 1f || length < HazardSign.Length + 0.2f) return;
            Add(into, HazardSign, 0.4f - width * 0.5f, 0f, HazardSign.Length * 0.5f + 0.1f - length * 0.5f);
        }

        /// <summary>A heap that covers its ground and stands at its own slope when full, and shrinks all round as it empties.</summary>
        static void Pile(List<PartPiece> into, float across, float width, float length, float fill)
        {
            if (fill <= 0f) return;
            float f = Math.Max(0.25f, (float)Math.Pow(fill, 1.0 / 3.0));
            float high = Math.Min(14f, 0.35f * Math.Min(width, length));
            Add(into, Stockpile, across, 0f, 0f, f * width / Stockpile.Width, f * high / Stockpile.Rise, f * length / Stockpile.Length);
        }

        /// <summary>A tank on its ground, as high as its size asks for but never a needle.</summary>
        static void Round(List<PartPiece> into, in PartModel m, float length, float width, float size, float builtFor, float fill)
        {
            float side = Math.Min(length, width), s = side / m.Width;
            float tallest = Math.Min(2.2f, 1.6f * side / m.Rise);
            float high = Math.Min(tallest, Math.Max(0.3f, size / builtFor / (s * s)));
            Add(into, m, 0f, 0f, 0f, s, high, s);
            if (fill <= 0f) return;
            // The shell as the generator builds it: how far its back is from the middle, which of the four food tanks, and the liquid's foot and top.
            (float back, float along, float foot, float top) = m.Id == TankFood.Id ? (6.67f, 3.9f, 0.8f, 11f) : m.Id == GasTank.Id ? (6.87f, 0f, 0.1f, 9f) : (5.98f, 0f, 0.1f, 9.3f);
            Add(into, TankLevel, -back * s, foot * high, along * s, s, (top - foot) * high * fill / TankLevel.Rise, s);
        }

        /// <summary>
        /// Adds the pieces of a store; <paramref name="size"/> is a silo's or tank's (<see cref="StorageRule.Steps"/>),
        /// <paramref name="fill"/>, 0 to 1, how full it is: an open store shows it, a tank by the bar up its side, a silo and a shed
        /// not at all.
        /// </summary>
        public static void Pieces(FreightStorageKind kind, float length, float width, int size, TankProduct product, float fill, List<PartPiece> into)
        {
            if (!Sized(length, width)) return;
            fill = Clamp(fill, 0f, 1f);
            float half = width * 0.5f;
            switch (kind)
            {
                case FreightStorageKind.ContainerStack:
                {
                    if (width < TyredPortal.Width || length < 2f * BayPitch)
                    {
                        Boxes(into, -half, width, length, 3, 0f, fill, false);
                        break;
                    }

                    // Blocks of six rows and a lorry lane under rubber-tyred gantries.
                    int blocks = (int)(width / TyredPortal.Width), cranes = Math.Max(1, (int)Math.Round(length / 120f));
                    float block = width / blocks;
                    for (int b = 0; b < blocks; b++)
                    {
                        float middle = -half + (b + 0.5f) * block;
                        for (int i = 0; i < cranes; i++) Add(into, TyredPortal, middle, 0f, -length * 0.5f + (i + 0.5f) * length / cranes);
                        Boxes(into, middle - TyredPortal.Width * 0.5f + 1.4f, 6 * RowPitch, length, 4, 0f, fill, false);
                    }

                    break;
                }
                case FreightStorageKind.Stockpile:
                    Pile(into, 0f, width, length, fill);
                    break;
                case FreightStorageKind.Silo:
                {
                    // As many 500 t silos as the size asks for and the ground takes, each higher where it takes fewer.
                    int nx = Math.Max(1, (int)((width + 0.001f) / Silo.Width)), nz = Math.Max(1, (int)((length + 0.001f) / Silo.Length));
                    int count = Math.Max(1, Math.Min(nx * nz, (int)Math.Ceiling(size / 500f)));
                    float px = width / nx, pz = length / nz, s = Math.Min(1f, Math.Min(px, pz) / Silo.Width);
                    float sy = Clamp(size / 500f / count / (s * s), 0.4f, Math.Min(2f, 4f * s));
                    for (int i = 0; i < count; i++) Add(into, Silo, -half + (i % nx + 0.5f) * px, 0f, -length * 0.5f + (i / nx + 0.5f) * pz, s, sy, s);
                    break;
                }
                case FreightStorageKind.Tank:
                    Round(into, product == TankProduct.Food ? TankFood : product == TankProduct.Gas ? GasTank : Tank, length, width, size, 1_000f, fill);
                    break;
                case FreightStorageKind.GasTank:
                    Round(into, GasTank, length, width, size, 1_000f, fill);
                    break;
                case FreightStorageKind.Shed:
                    Sections(into, DockShed, length, 0f, 0f, width / DockShed.Width, Clamp(width / 8f, 0.5f, 1f));
                    break;
                case FreightStorageKind.CarPark:
                    Cars(into, -half, width, length, fill);
                    break;
                case FreightStorageKind.LogDeck:
                    Bays(into, LogStack, -half, width, length, 3.8f, 7f, fill);
                    break;
                case FreightStorageKind.Pen:
                    Pens(into, -half, width, length, fill);
                    break;
                case FreightStorageKind.TrailerPark:
                    // 125 m2 a trailer with its share of the aisles.
                    Bays(into, LorryBay, -half, width, length, 5.2f, 24f, 1f);
                    Bays(into, Trailer, -half, width, length, 5.2f, 24f, fill);
                    break;
                case FreightStorageKind.LorryPark:
                    Bays(into, LorryBay, -half, width, length, 5.2f, 24f, 1f);
                    break;
            }
        }
    }
}
