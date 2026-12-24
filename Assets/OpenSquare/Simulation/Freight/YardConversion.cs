using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Turns an old freight yard into a terminal of parts (#1363), in its place, for nothing and for good: the tracks,
    /// places, stores and gate its type declares (<see cref="TerminalLayouts.Of"/>), squeezed into its ground, so marked
    /// exempt. The facility stays, without its building, for the goods and the lorries that wait know the yard by its key;
    /// so do its gate, its train and its gauge. <see cref="Preview(EntityManager, Entity)"/> and <see cref="Convert"/>
    /// start from the same plan.
    /// </summary>
    public static class YardConversion
    {
        /// <summary>The old yards that are terminals now: they have no building.</summary>
        public static HashSet<Entity> ConvertedFacilities(EntityManager em)
        {
            var converted = new HashSet<Entity>();
            if (!FreightQueries.Any(em)) return converted;
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em))
            {
                Entity facility = em.GetComponentData<FreightTerminal>(e).Facility;
                if (facility != Entity.Null) converted.Add(facility);
            }

            return converted;
        }

        /// <summary>The terminal an old yard was made into; null while it is an old yard.</summary>
        public static Entity TerminalOf(EntityManager em, Entity facility)
        {
            if (facility == Entity.Null) return Entity.Null;
            foreach (Entity e in FreightQueries.All<FreightTerminal>(em))
            {
                if (em.GetComponentData<FreightTerminal>(e).Facility == facility) return e;
            }

            return Entity.Null;
        }

        /// <summary>The transport building at a point, but never an old yard that is a terminal now: it has no building to point at, and its parts have commands of their own.</summary>
        public static Entity FindStanding(EntityManager em, float3 point, float radius, System.Func<TransportFacilityType, bool> accept = null)
        {
            HashSet<Entity> converted = ConvertedFacilities(em);
            return TransportEditor.FindFacility(em, point, radius, (e, type) => !converted.Contains(e) && (accept == null || accept(type)));
        }

        /// <summary>Whether a facility is an old freight yard that can become a terminal. Not one on a vacuum tube: its trains are the tube's own.</summary>
        public static bool CanConvert(EntityManager em, Entity facility)
        {
            if (facility == Entity.Null || !em.Exists(facility) || !em.HasComponent<TransportFacility>(facility)) return false;
            TransportFacilityType type = TransportCatalog.Type(em.GetComponentData<TransportFacility>(facility).Type.ToString());
            return type != null && type.IsFreightYard && TerminalLayouts.Of(type).Count > 0 && !ConvertedFacilities(em).Contains(facility) &&
                   !TransportSystem.TrackOf(em, facility, TrafficSystem.Of(em.World)).OwnTrains;
        }

        /// <summary>The new terminal; <see cref="Entity.Null"/> with the reason when it cannot be converted, and then nothing is changed.</summary>
        public static Entity Convert(EntityManager em, Entity facility, out string reason)
        {
            Plan plan = PlanOf(em, facility, out reason);
            if (plan == null || FreightEditor.LayYard(em, plan.Tracks, TerraformContext.ScenarioEditor, out reason).Count == 0) return Entity.Null;

            Entity terminal = FreightEditor.NewTerminal(em, 0);
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            t.Facility = facility;
            t.LegacyAccess = 1;
            t.GateX = plan.Model.Gate.X;
            t.GateZ = plan.Model.Gate.Z;
            t.Connection = plan.Model.Connection;
            em.SetComponentData(terminal, t);
            if (plan.Choice.loco != null) FreightEditor.SetTrain(em, terminal, plan.Choice.loco, plan.Choice.wagon);
            foreach (DeclaredPart p in plan.Parts) Put(em, terminal, plan, p);

            TransportFacility f = em.GetComponentData<TransportFacility>(facility);
            f.CostCents = 0;
            em.SetComponentData(facility, f);
            // For good: undoing the yard's building would give its price back and leave the tracks.
            if (em.HasComponent<Core.Networks.NetworkBuilt>(facility)) em.RemoveComponent<Core.Networks.NetworkBuilt>(facility);
            TransportEditor.Bump(em);
            FreightQueries.Changed();
            return terminal;
        }

        static void Put(EntityManager em, Entity terminal, Plan plan, in DeclaredPart p)
        {
            const PlaceFlags old = PlaceFlags.Exempt | PlaceFlags.Legacy;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            long value = TerminalLayouts.ValueCents(p, rules, FreightPartCosts.Current);
            float2 centre = plan.Ground.Point(p.X, p.Z), size = new float2(p.Length, p.Width);
            float yaw = plan.Ground.YawOf(p);
            if (p.Place != LoadingPlaceKind.None)
            {
                LoadingPlace place;
                if (p.Track == 0) place = new LoadingPlace { Host = LoadingHost.Ground, Centre = FreightEditor.Round(centre), Size = size, Yaw = yaw };
                else if (!plan.Ground.Beside(em, p, plan.DeclaredTracks[p.Track - 1], out place)) return;
                place.Kind = p.Place;
                place.Flags = rules.FlagsOf(p.Place) | old;
                place.Product = p.Product;
                place.Terminal = terminal;
                place.Positions = (ushort)TerminalLayouts.PositionsOf(p, rules);
                place.ValueCents = value;
                FreightEditor.PutPlace(em, place);
            }
            else if (p.Store != FreightStorageKind.None)
            {
                FreightEditor.AddStorage(em, new FreightStorage
                {
                    Kind = p.Store, Flags = rules.FlagsOf(p.Store) | old, Product = p.Product, Terminal = terminal, Centre = centre, Size = size, Yaw = yaw, Step = p.Size,
                    CapTonnes = p.CapTonnes > 0 || FreightStorageKinds.IsStepped(p.Store) ? p.CapTonnes : (int)(TerminalLayouts.CapKgOf(p, rules, TerminalLayouts.BoxesOf(plan.Parts)) / 1_000),
                    ValueCents = value,
                });
            }
            else if (p.IsGate)
            {
                FreightEditor.AddPart(em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = terminal, Centre = centre, Yaw = yaw, Lanes = (byte)math.max(1, p.Count), ValueCents = value });
            }
        }

        /// <summary>What <see cref="Convert"/> would do; null when it would not.</summary>
        public static ConversionPreview Preview(EntityManager em, Entity facility) => Preview(em, facility, out _);

        /// <summary>The same, with the reason it would not.</summary>
        public static ConversionPreview Preview(EntityManager em, Entity facility, out string reason)
        {
            Plan plan = PlanOf(em, facility, out reason);
            if (plan == null) return null;
            TerminalModel m = plan.Model;
            var preview = new ConversionPreview
            {
                Trains = FreightRouting.TrainsOf(m, TerminalServiceKind.Goods, FreightTrackRules.Current),
                Wagons = m.Figures(FreightTrackRules.Current, RailFreight.LocoMetres, RailFreight.WagonMetres).Wagons,
                Posts = TerminalBudget.Posts(m, FreightPartCosts.Current),
                YearlyBillAfter = TerminalLayouts.BuiltUpkeepCents(plan.Parts, FreightPlaceRules.Current, FreightPartCosts.Current),
                YearlyBillBefore = TransportRules.Current.MonthlyUpkeepCents(plan.Type, em.GetComponentData<TransportFacility>(facility).Levels) * 12,
            };
            for (int i = 1; i < StockClasses.Count; i++)
            {
                var s = (StockClass)i;
                if (m.HasWagon(s) && (m.KgPerHour(s, true, 0) > 0 || m.KgPerHour(s, false, 0) > 0)) preview.Caps.Add((s, m.CapKg(s, null)));
            }

            if (EconomySession.Catalog == null) return preview;
            foreach (GoodDef g in EconomySession.Catalog.Goods)
            {
                if (!g.IsService && StockClasses.Of(g, false) != StockClass.None && !m.Takes(g, FreightDirection.Export) && !m.Takes(g, FreightDirection.Import)) preview.GoodsThatStop.Add(g.Id);
            }

            return preview;
        }

        // ---------------------------------------------------------------- the plan of both

        sealed class Plan
        {
            public TransportFacilityType Type;
            public IReadOnlyList<DeclaredPart> Parts;
            public List<DeclaredPart> DeclaredTracks;
            public DeclaredGround Ground;
            public YardOffer Tracks;
            public TerminalModel Model;

            /// <summary>The player's own train; nulls for the game's.</summary>
            public (string loco, string wagon) Choice;
        }

        static Plan PlanOf(EntityManager em, Entity facility, out string reason)
        {
            reason = NoOldYard;
            if (!CanConvert(em, facility)) return null;
            TransportFacility f = em.GetComponentData<TransportFacility>(facility);
            TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
            YardTrack track = TransportSystem.TrackOf(em, facility, TrafficSystem.Of(em.World));
            float2 gate = f.LorryGate(type);
            var plan = new Plan
            {
                Type = type, Parts = TerminalLayouts.Of(type), Ground = new DeclaredGround(f.Position.xz, math.degrees(f.Yaw)), Choice = ChoiceOf(em, facility),
                Model = TerminalLayouts.Model(type, new MapPoint((int)math.round(gate.x), (int)math.round(gate.y)), (long)Core.Saving.PersistentIds.Of(em, facility), EconomySession.Catalog?.Goods),
            };
            plan.DeclaredTracks = DeclaredGround.TracksOf(plan.Parts);
            plan.Model.Wagons = WagonsOf(em, track, plan.Choice.wagon);

            reason = FreightQueries.NumberRefusal(em);
            if (reason != null) return null;
            Judgement slope = FreightPartChecks.Slope(FreightQueries.SlopeOf(f.Footprint(type)), FreightPlaceRules.Current);
            if (slope.IsRefused)
            {
                reason = slope.Reason;
                return null;
            }

            plan.Tracks = FreightQueries.CheckTracks(em, plan.Ground.Yard(plan.DeclaredTracks, FreightQueries.YardSection(track)), TerraformContext.ScenarioEditor, 0f, facility);
            reason = plan.Tracks.Allowed ? null : plan.Tracks.Reason;
            var ground = new List<Rect2>(1);
            for (int i = 0; reason == null && i < plan.Parts.Count; i++)
            {
                DeclaredPart p = plan.Parts[i];
                // The gate is where the road comes in, so nothing is asked of its ground.
                if (p.Place == LoadingPlaceKind.None && p.Store == FreightStorageKind.None) continue;
                ground.Clear();
                ground.Add(FreightQueries.GroundOf(plan.Ground.Point(p.X, p.Z), new float2(p.Length, p.Width), plan.Ground.YawOf(p)));
                float height = p.Place != LoadingPlaceKind.None ? FreightQueries.HeightOf(p.Place) : FreightQueries.HeightOf(p.Store);
                reason = FreightQueries.SiteRefusal(em, ground, null, Entity.Null, Entity.Null, height, false, facility);
            }

            return reason == null ? plan : null;
        }

        static (string loco, string wagon) ChoiceOf(EntityManager em, Entity facility)
        {
            if (!em.HasComponent<FreightYardTrain>(facility)) return default;
            FreightYardTrain train = em.GetComponentData<FreightYardTrain>(facility);
            // A pair of names too long to keep together goes back to the game's train.
            return train.Locomotive.Length > 0 && train.Wagons.Length > 0 && train.Locomotive.Length + 1 + train.Wagons.Length <= FreightEditor.MaxTrainBytes
                ? (train.Locomotive.ToString(), train.Wagons.ToString()) : default;
        }

        /// <summary>
        /// The classes the terminal's trains carry, as bits: what the chosen wagon holds, else every class a wagon exists for
        /// on this track. Everything when no rolling stock is loaded.
        /// </summary>
        static uint WagonsOf(EntityManager em, YardTrack track, string chosen)
        {
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return uint.MaxValue;
            AssetDefinition own = string.IsNullOrEmpty(chosen) ? null : catalog.Find(chosen)?.Definition;
            if (!FreightTrains.IsWagon(own)) own = null;
            // What is on sale at the start of the year, so a loaded game counts alike.
            long? year = null;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (q.TryGetSingleton(out SimClock clock)) year = GameCalendar.ToMilliseconds(GameCalendar.YearOf(clock.CalendarMs), 1, 1);
            }

            RailRules rules = RailRules.Current;
            uint classes = 0;
            for (int i = 1; i < StockClasses.Count; i++)
            {
                var s = (StockClass)i;
                // The game's own container train runs wherever the gauge is the main lines'.
                bool boxes = s == StockClass.Box && rules.GaugesWork(rules.Kind(RailKind.Heavy).GaugeMm, track.GaugeMm);
                if (own != null ? StockClasses.Fits(s, own.Spec) : boxes || FreightTrains.WagonFor(catalog, track, s, year) != null) classes |= 1u << i;
            }

            return classes;
        }

        // TRANSLATORS: why an old railway goods yard is not rebuilt from separate parts (tracks, loading places, stores): there is no such yard there, or it was rebuilt already.
        public static readonly string NoOldYard = Translations.Mark("There is no old freight yard there.");
    }

    /// <summary>What a yard's card says before it is converted; <see cref="YardConversion.Convert"/> does exactly this.</summary>
    public sealed class ConversionPreview
    {
        /// <summary>The goods the old yard took and the terminal would not, by id.</summary>
        public readonly List<string> GoodsThatStop = new List<string>();

        /// <summary>The most it would keep of each class it takes, kilograms. What waits above that stays.</summary>
        public readonly List<(StockClass stock, long capKg)> Caps = new List<(StockClass, long)>();

        /// <summary>The trains it would run, and the wagons of each.</summary>
        public int Trains, Wagons;

        /// <summary>People on duty at once while it is open.</summary>
        public float Posts;

        /// <summary>The city's upkeep of it a year, cents, without wages: the old yard's flat sum, and what its places, stores, gate and sorting are charged (<see cref="FreightStaffEntry.UpkeepCentsPerYear"/>). Its tracks are kept with the railways.</summary>
        public long YearlyBillBefore, YearlyBillAfter;
    }
}
