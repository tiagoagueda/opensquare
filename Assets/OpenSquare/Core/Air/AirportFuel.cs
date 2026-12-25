using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>How fuel gets to an airport's farm (decision AF4). Rail comes from #1363's tank racks; barge waits for its berths: see <see cref="AirportFuel.ReceiptLitresPerDay"/>.</summary>
    public enum FuelReceiptMode : byte
    {
        /// <summary>A pipeline drawn from the farm (<see cref="AirportPartKind.FuelPipeline"/>): continuous, the cheapest per m³.</summary>
        Pipeline = 0,

        /// <summary>Road tankers unloading at a rack (<see cref="AirportPartKind.FuelRack"/>).</summary>
        Road = 1,

        /// <summary>Rail tank cars, at a tank rack near the farm or a railway into it (<see cref="FuelMap.RailRacks"/>, issue #1421).</summary>
        Rail = 2,

        /// <summary>A barge or tanker ship at a jetty (needs #1363's barge berth: not built).</summary>
        Barge = 3,
    }

    /// <summary>How well off the fuel stock is (issue #1420, decision AF1 and the running-out rules).</summary>
    public enum FuelLevel : byte
    {
        /// <summary>At least the days of cover asked for (or no demand yet).</summary>
        Plenty,

        /// <summary>Below the warning (2 days by default): a warning, nothing lost yet.</summary>
        Low,

        /// <summary>Below one day: the airlines bring their own fuel in; the city sells none.</summary>
        OwnFuel,

        /// <summary>Nothing in the tanks: long-haul flights are cancelled, the medium-haul after some days.</summary>
        Empty,
    }

    /// <summary>
    /// An airport's fuel as it changes (issue #1420 follow-up): the litres in the
    /// tanks, the demand it has met (a daily average, to work out the days of
    /// cover), the days it has been empty and which supply is down. Saved with
    /// the airport's plan (<see cref="AirportPlan.FormatVersion"/> 2).
    /// </summary>
    public sealed class AirportFuelState
    {
        /// <summary>Litres in the tanks (-1: not filled yet; a farm that opens starts with the rules' initial share).</summary>
        public long StockL = -1;

        /// <summary>Litres drawn today, and the average of the days before (a seventh of each new day), litres a day.</summary>
        public long DemandTodayL, DemandAvgL;

        /// <summary>The last day stepped (<see cref="long.MinValue"/>: none yet), and the days in a row the tanks were empty.</summary>
        public long Day = long.MinValue;
        public int DryDays;

        /// <summary>The last day each way of supply is down (<see cref="long.MinValue"/>: it is not): a pipeline break, a tanker drivers' strike.</summary>
        public long PipelineDownUntil = long.MinValue, RoadDownUntil = long.MinValue;

        /// <summary>Litres delivered by each way and landings whose planes brought their own fuel: for the reports.</summary>
        public long DeliveredPipelineL, DeliveredRoadL, OwnFuelLandings;

        // ---- worked out by the simulation, not saved (issue #1442) ----

        /// <summary>What each pipeline part (by id) comes out at, as <see cref="FuelMap.Link"/> last found it; null before (every pipeline then counts at its full flow).</summary>
        public Dictionary<int, FuelLink> Links;

        /// <summary>The road tankers are driven (<see cref="AirportTankers"/>): the day's step then brings no fuel by road, the tankers do as they arrive.</summary>
        public bool RoadDriven;

        /// <summary>What the railway can bring a day, as <see cref="FuelMap.Link"/> last found it, and what it brought on the last day stepped, litres (issue #1421).</summary>
        public long RailLitresPerDay, RailTodayL;

        public AirportFuelState Clone() => (AirportFuelState)MemberwiseClone();

        public void Write(BinaryWriter w)
        {
            w.Write(StockL);
            w.Write(DemandTodayL);
            w.Write(DemandAvgL);
            w.Write(Day);
            w.Write(DryDays);
            w.Write(PipelineDownUntil);
            w.Write(RoadDownUntil);
            w.Write(DeliveredPipelineL);
            w.Write(DeliveredRoadL);
            w.Write(OwnFuelLandings);
        }

        public static AirportFuelState Read(BinaryReader r) => new AirportFuelState
        {
            StockL = r.ReadInt64(),
            DemandTodayL = Math.Max(0, r.ReadInt64()),
            DemandAvgL = Math.Max(0, r.ReadInt64()),
            Day = r.ReadInt64(),
            DryDays = Math.Max(0, r.ReadInt32()),
            PipelineDownUntil = r.ReadInt64(),
            RoadDownUntil = r.ReadInt64(),
            DeliveredPipelineL = r.ReadInt64(),
            DeliveredRoadL = r.ReadInt64(),
            OwnFuelLandings = r.ReadInt64(),
        };
    }

    /// <summary>What an airport's fuel is today, for the reports and the console.</summary>
    public struct FuelStatus
    {
        public int Farms, Tanks;
        public long StockL, CapacityL, DemandPerDayL;

        /// <summary>Stock over the average day's demand; <see cref="double.PositiveInfinity"/> before any demand.</summary>
        public double CoverDays;

        public FuelLevel Level;
        public int DryDays;

        /// <summary>What the pipelines, the road tankers and the railway can bring a day now, litres (0 when down).</summary>
        public long PipelineL, RoadL, RailL;
    }

    /// <summary>
    /// The fuel of an airport of parts (issue #1420 follow-up, decisions AF1 and
    /// AF4, docs/AVIATION.md "Fuel"): the stock of its farms in tanks, its days
    /// of cover, the supply by pipeline and by road tanker, what happens when
    /// it runs out and the siting of a farm. Version 1 (the farm, the hydrant
    /// and bowser parts and the price per litre) is <see cref="AirportCharges.BookFuel"/>.
    /// Plain arithmetic in litres, once a day and once a landing, so every
    /// machine agrees.
    /// </summary>
    public static class AirportFuel
    {
        public const long LitresPerM3 = 1_000;

        /// <summary>The tanks of a fuel farm: its own count, else by its storage (<see cref="AerodromeRules.FuelTankM3"/> each, at least three).</summary>
        public static int TanksOf(AirportPart farm, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            if (farm.Count > 0) return farm.Count;
            return Math.Max(3, (int)Math.Ceiling(Math.Max(0, farm.Value) / (double)Math.Max(1, r.FuelTankM3)));
        }

        /// <summary>A fuel farm's site, metres (across, deep): the model's 95 by 40 m (three tanks, the pump house and the tanker gantry) and a row of three tanks of 30 m for each three tanks more.</summary>
        public static (float x, float z) FarmSize(AirportPart farm)
        {
            int extra = Math.Max(0, TanksOf(farm) - 3);
            return (95f, 40f + 30f * (float)Math.Ceiling(extra / 3.0));
        }

        /// <summary>The farm's tanks beyond the three of its model, each where its piece stands in the farm's own frame (across, along its front): rows of three in front of the model.</summary>
        public static List<(float across, float along)> ExtraTanks(AirportPart farm)
        {
            var list = new List<(float, float)>();
            int extra = Math.Max(0, TanksOf(farm) - 3);
            (float _, float d) = FarmSize(farm);
            for (int i = 0; i < extra; i++)
            {
                list.Add(((i % 3 - 1) * 30f, -d * 0.5f + 40f + 15f + (i / 3) * 30f));
            }

            return list;
        }

        public static IEnumerable<AirportPart> OpenFarms(AirportPlan plan, long day)
        {
            if (plan == null) yield break;
            foreach (AirportPart p in plan.Parts)
            {
                if (p.Kind == AirportPartKind.FuelFarm && p.IsOpenOn(day)) yield return p;
            }
        }

        public static bool HasFarm(AirportPlan plan, long day)
        {
            foreach (AirportPart _ in OpenFarms(plan, day)) return true;
            return false;
        }

        /// <summary>The tanks' usable storage, litres: all but the tank held back to settle fresh fuel (a farm of one tank has no spare) [P IATA].</summary>
        public static long CapacityL(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            long sum = 0;
            foreach (AirportPart farm in OpenFarms(plan, day))
            {
                int tanks = TanksOf(farm, rules);
                double usable = tanks >= 2 ? (tanks - 1) / (double)tanks : 1.0;
                sum += (long)Math.Round(Math.Max(0, farm.Value) * (double)LitresPerM3 * usable);
            }

            return sum;
        }

        /// <summary>The litres in the tanks (a new farm's: its initial share of the storage).</summary>
        public static long StockL(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            long cap = CapacityL(plan, day, r);
            return plan.Fuel.StockL >= 0 ? Math.Min(plan.Fuel.StockL, cap) : (long)Math.Round(cap * r.FuelInitialFillPct / 100.0);
        }

        /// <summary>Days the stock lasts at the average day's demand; <see cref="double.PositiveInfinity"/> before there is any.</summary>
        public static double CoverDays(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            long avg = plan.Fuel.DemandAvgL;
            return avg <= 0 ? double.PositiveInfinity : StockL(plan, day, rules) / (double)avg;
        }

        /// <summary>How well off the stock is on <paramref name="day"/> (Plenty with no farm: its fuel is not counted).</summary>
        public static FuelLevel LevelOf(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            if (!HasFarm(plan, day)) return FuelLevel.Plenty;
            if (StockL(plan, day, r) <= 0) return FuelLevel.Empty;
            double cover = CoverDays(plan, day, r);
            return cover < r.FuelDaysOwnFuel ? FuelLevel.OwnFuel : cover < r.FuelDaysWarn ? FuelLevel.Low : FuelLevel.Plenty;
        }

        // ---------------------------------------------------------------- supply

        /// <summary>The distance from a point to a farm's site, metres (0 inside it).</summary>
        public static double DistanceToFarm(AirportPart farm, (float x, float z) at)
        {
            (float w, float d) = AirportPartCatalog.Size(farm);
            double h = farm.HeadingDeg * Math.PI / 180;
            double fx = Math.Sin(h), fz = Math.Cos(h);
            double dx = at.x - farm.At.x, dz = at.z - farm.At.z;
            double across = dx * fz - dz * fx, along = dx * fx + dz * fz;
            double ex = Math.Max(0, Math.Abs(across) - w * 0.5), ez = Math.Max(0, Math.Abs(along) - d * 0.5);
            return Math.Sqrt(ex * ex + ez * ez);
        }

        /// <summary>Whether a point is within the rules' joining distance of an open farm.</summary>
        public static bool Joins(AirportPlan plan, (float x, float z) at, long day, AerodromeRules rules)
        {
            foreach (AirportPart farm in OpenFarms(plan, day))
            {
                if (DistanceToFarm(farm, at) <= rules.FuelJoinM) return true;
            }

            return false;
        }

        /// <summary>A pipeline's flow, litres a day: its own m³ an hour, else the rules'.</summary>
        public static long PipelineLitresPerDay(AirportPart pipeline, AerodromeRules rules) =>
            (long)Math.Round((pipeline.Value > 0 ? pipeline.Value : rules.FuelPipelineM3PerHour) * 24.0 * LitresPerM3);

        /// <summary>Whether a pipeline is open on <paramref name="day"/> with an end at an open farm.</summary>
        public static bool Brings(AirportPlan plan, AirportPart pipeline, long day, AerodromeRules rules) =>
            pipeline.IsOpenOn(day) && pipeline.Points.Count >= 2 && (Joins(plan, pipeline.Points[0], day, rules) || Joins(plan, pipeline.Points[pipeline.Points.Count - 1], day, rules));

        /// <summary>What a pipeline can bring a day, litres: its flow, and no more than its source gives (<see cref="FuelLink.LitresPerDay"/>, once looked up).</summary>
        static long PipelineReceipt(AirportPlan plan, AirportPart pipeline, AerodromeRules rules)
        {
            long flow = PipelineLitresPerDay(pipeline, rules);
            return plan.Fuel.Links != null && plan.Fuel.Links.TryGetValue(pipeline.Id, out FuelLink link) ? Math.Min(flow, link.LitresPerDay) : flow;
        }

        /// <summary>The loads a rack and its tankers bring in a day: the fewer of what its racks unload and what its fleet carries.</summary>
        public static long RoadLitresPerDay(AirportPart rack, AerodromeRules rules)
        {
            double unloads = Math.Max(1, rack.Count) * rules.FuelRackUnloadsPerDay, hauls = Math.Max(0, rack.Value) * rules.FuelTankerTripsPerDay;
            return (long)Math.Round(Math.Min(unloads, hauls) * rules.FuelTankerM3 * LitresPerM3);
        }

        /// <summary>
        /// What a way of supply can bring to the farms a day, litres, when it is up
        /// (decision AF4). By rail it is what <see cref="FuelMap.Link"/> found near
        /// the farms (issue #1421). The seam for #1363: barges are receipts of a
        /// berth that is not built yet. When it is, set its case here, and let
        /// <see cref="Step"/> add it.
        /// </summary>
        public static long ReceiptLitresPerDay(AirportPlan plan, FuelReceiptMode mode, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            long sum = 0;
            switch (mode)
            {
                case FuelReceiptMode.Pipeline:
                    foreach (AirportPart p in plan.Of(AirportPartKind.FuelPipeline))
                    {
                        if (Brings(plan, p, day, r)) sum += PipelineReceipt(plan, p, r);
                    }

                    break;
                case FuelReceiptMode.Road:
                    foreach (AirportPart p in plan.Of(AirportPartKind.FuelRack))
                    {
                        if (p.IsOpenOn(day) && Joins(plan, p.At, day, r)) sum += RoadLitresPerDay(p, r);
                    }

                    break;
                case FuelReceiptMode.Rail:
                    if (HasFarm(plan, day)) sum = plan.Fuel.RailLitresPerDay;
                    break;
                default:
                    break;   // barge: #1363
            }

            return sum;
        }

        /// <summary>Whether a way of supply is down on <paramref name="day"/> (<see cref="Disrupt"/>).</summary>
        public static bool IsDown(AirportPlan plan, FuelReceiptMode mode, long day) => Down(plan.Fuel, mode, day);

        static bool Down(AirportFuelState st, FuelReceiptMode mode, long day)
        {
            long until = mode == FuelReceiptMode.Pipeline ? st.PipelineDownUntil : mode == FuelReceiptMode.Road ? st.RoadDownUntil : long.MinValue;
            return until != long.MinValue && day <= until;
        }

        /// <summary>Takes a way of supply down until day <paramref name="untilDay"/> (a pipeline break, a drivers' strike); <see cref="long.MinValue"/> ends it. <see cref="AirportFuelSupply"/> sets it off and tells the player.</summary>
        public static void Disrupt(AirportPlan plan, FuelReceiptMode mode, long untilDay)
        {
            if (mode == FuelReceiptMode.Pipeline) plan.Fuel.PipelineDownUntil = untilDay;
            else if (mode == FuelReceiptMode.Road) plan.Fuel.RoadDownUntil = untilDay;
        }

        // ---------------------------------------------------------------- the days

        /// <summary>Moves the airport's fuel to day <paramref name="day"/>: each day in between closes the demand into its average, brings the supply that is up (no more than the tanks hold) and counts a day empty.</summary>
        public static void Step(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            if (plan == null || day == long.MinValue) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportFuelState st = plan.Fuel;
            if (st.Day == long.MinValue || day < st.Day)
            {
                st.Day = day;
                Fill(plan, day, r);
                return;
            }

            long first = Math.Max(st.Day + 1, day - 400);   // a save long left alone does not loop for years
            for (long d = first; d <= day; d++) StepOne(plan, st, d, r);
            st.Day = day;
        }

        static void Fill(AirportPlan plan, long day, AerodromeRules r)
        {
            if (HasFarm(plan, day)) plan.Fuel.StockL = StockL(plan, day, r);   // a farm not open yet leaves the stock unfilled
        }

        static void StepOne(AirportPlan plan, AirportFuelState st, long day, AerodromeRules r)
        {
            // The day that ended joins the average.
            st.DemandAvgL = st.DemandAvgL == 0 ? st.DemandTodayL : (st.DemandAvgL * 6 + st.DemandTodayL + 3) / 7;
            st.DemandTodayL = 0;
            st.RailTodayL = 0;
            if (!HasFarm(plan, day))
            {
                st.DryDays = 0;
                return;
            }

            long capacity = CapacityL(plan, day, r);
            long stock = StockL(plan, day, r);
            long free = Math.Max(0, capacity - stock);
            long pipe = Down(st, FuelReceiptMode.Pipeline, day) ? 0 : Math.Min(free, ReceiptLitresPerDay(plan, FuelReceiptMode.Pipeline, day, r));
            long rail = st.RailTodayL = Math.Min(free - pipe, ReceiptLitresPerDay(plan, FuelReceiptMode.Rail, day, r));
            long road = st.RoadDriven || Down(st, FuelReceiptMode.Road, day) ? 0 : Math.Min(free - pipe - rail, ReceiptLitresPerDay(plan, FuelReceiptMode.Road, day, r));
            st.StockL = stock + pipe + rail + road;
            st.DeliveredPipelineL += pipe;
            st.DeliveredRoadL += road;
            st.DryDays = st.StockL <= 0 ? st.DryDays + 1 : 0;
        }

        // ---------------------------------------------------------------- the landings

        /// <summary>
        /// A plane that landed needs <paramref name="litres"/> before it leaves:
        /// they are drawn from the stock. Below the rules' days of cover the
        /// airlines bring their own fuel (nothing is drawn); when the tanks run
        /// short it is the plane's own for the rest. Returns the litres the farm
        /// gave; with no farm the fuel is not counted and all of it is returned.
        /// </summary>
        public static long Draw(AirportPlan plan, long day, long litres, AerodromeRules rules = null)
        {
            if (plan == null || litres <= 0) return Math.Max(0, litres);
            AerodromeRules r = rules ?? AerodromeRules.Current;
            if (!HasFarm(plan, day)) return litres;
            AirportFuelState st = plan.Fuel;
            st.StockL = StockL(plan, day, r);
            double cover = CoverDays(plan, day, r);
            st.DemandTodayL += litres;
            if (cover < r.FuelDaysOwnFuel)
            {
                st.OwnFuelLandings++;
                return 0;
            }

            long take = Math.Min(st.StockL, litres);
            st.StockL -= take;
            if (take < litres) st.OwnFuelLandings++;
            return take;
        }

        /// <summary>
        /// Whether the airport's farm lets an aircraft's flights go on (decision AF1,
        /// "at zero, long-haul flights are cancelled first"): with the tanks empty
        /// the long-haul types go, the medium-haul after the rules' days empty; the
        /// short sectors can still fly round trip. Always true with fuel, or with no
        /// farm (the old, uncounted fuel).
        /// </summary>
        public static bool Admits(AirportPlan plan, AircraftDesign design, long day, AerodromeRules rules = null)
        {
            if (plan == null || design == null) return true;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            if (!HasFarm(plan, day) || StockL(plan, day, r) > 0) return true;
            double km = Turnaround.SectorKm(design, r);
            if (km > r.SectorMediumKm) return false;
            if (km > r.SectorShortKm && plan.Fuel.DryDays >= r.FuelDryDaysMedium) return false;
            return true;
        }

        public static FuelStatus Status(AirportPlan plan, long day, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            var s = new FuelStatus();
            if (plan == null) return s;
            foreach (AirportPart farm in OpenFarms(plan, day))
            {
                s.Farms++;
                s.Tanks += TanksOf(farm, r);
            }

            s.CapacityL = CapacityL(plan, day, r);
            s.StockL = s.Farms > 0 ? StockL(plan, day, r) : 0;
            s.DemandPerDayL = plan.Fuel.DemandAvgL;
            s.CoverDays = CoverDays(plan, day, r);
            s.Level = LevelOf(plan, day, r);
            s.DryDays = plan.Fuel.DryDays;
            s.PipelineL = Down(plan.Fuel, FuelReceiptMode.Pipeline, day) ? 0 : ReceiptLitresPerDay(plan, FuelReceiptMode.Pipeline, day, r);
            s.RoadL = Down(plan.Fuel, FuelReceiptMode.Road, day) ? 0 : ReceiptLitresPerDay(plan, FuelReceiptMode.Road, day, r);
            s.RailL = ReceiptLitresPerDay(plan, FuelReceiptMode.Rail, day, r);
            return s;
        }

        // ---------------------------------------------------------------- the parts' prices

        /// <summary>A pipeline's or a rack's price, cents: a pipeline €1.3 M a km [S Lisbon's estimate], a rack €0.3 M and €0.225 M a tanker [E].</summary>
        public static long PriceCents(AirportPart p)
        {
            const long euro = 100;
            switch (p.Kind)
            {
                case AirportPartKind.FuelPipeline:
                    return (long)Math.Round(p.Length * 1_300.0) * euro;
                case AirportPartKind.FuelRack:
                    return (300_000L * Math.Max(1, p.Count) + 225_000L * Math.Max(0, p.Value)) * euro;
                default:
                    return 0;
            }
        }

        /// <summary>The days a pipeline (60 and a day a 100 m) or a rack (60) takes to build.</summary>
        public static int BuildDays(AirportPart p) => p.Kind == AirportPartKind.FuelPipeline ? 60 + (int)(p.Length / 100f) : 60;

        /// <summary>The fuel supplier's posts: a pipeline 1, a rack 2 and a driver for each tanker.</summary>
        public static int Posts(AirportPart p) => p.Kind == AirportPartKind.FuelPipeline ? 1 : p.Kind == AirportPartKind.FuelRack ? 2 * Math.Max(1, p.Count) + Math.Max(0, p.Value) : 0;

        // ---------------------------------------------------------------- the checks

        /// <summary>
        /// The fuel findings of <see cref="AirportReview.Check"/> (decision AF1): a
        /// farm needs its bund (refused without), three tanks (warns below), to stand
        /// clear of the runway strip and end safety area (those refuse, in the
        /// general check), below the transitional surface (refused) and the rules'
        /// distance from the terminal (warns); the supply must reach a farm and the
        /// days of cover must not be short. The public areas outside the airport
        /// are <see cref="AirportFuelSurroundings"/>'s, which needs the map.
        /// </summary>
        public static List<AirportFinding> Check(AirportLayout layout, AerodromeRules rules = null)
        {
            var found = new List<AirportFinding>();
            if (layout?.Plan == null) return found;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportPlan plan = layout.Plan;
            AirportRunway rw = layout.Runway;
            AirportPart runway = plan.First(AirportPartKind.Runway);
            if (runway == null) return found;
            int code = AerodromeCode.NumberOfLength(rw.LengthM);
            float strip = AerodromeCode.StripHalfWidth(code, runway.BestApproach, r);
            float half = rw.LengthM * 0.5f;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            void Refuse(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Refuse, m, id, args));

            AirportPart firstFarm = null;
            foreach (AirportPart farm in plan.Of(AirportPartKind.FuelFarm))
            {
                if (firstFarm == null) firstFarm = farm;
                if (!farm.Has(AirportPart.Bunded))
                {
                    // TRANSLATORS: A check of the airport tool: a fuel farm without its bund, the wall that would hold a tank's fuel if it leaked; {0} is a percentage.
                    Refuse(Translations.Mark("A fuel farm needs a bund that holds {0}% of its largest tank."), farm.Id, Math.Round(r.FuelBundShare * 100));
                }

                if (TanksOf(farm, r) < r.FuelMinTanks)
                {
                    // TRANSLATORS: A check of the airport tool: a fuel farm has too few tanks (one receives, one settles, one issues fuel); {0} is a number.
                    Warn(Translations.Mark("A fuel farm needs at least {0} tanks: one receiving, one settling, one issuing."), farm.Id, r.FuelMinTanks);
                }

                List<(float along, float right)> outline = AirportReview.Outline(rw, farm);
                float nearest = float.MaxValue;
                foreach ((float a, float rr) in outline)
                {
                    if (a >= -half && a <= half) nearest = Math.Min(nearest, Math.Abs(rr));
                }

                if (nearest != float.MaxValue && nearest >= strip && AirportReview.HeightOf(farm) > (nearest - strip) * AirportReview.TransitionalSlope)
                {
                    Refuse(Translations.Mark("It rises through the runway's transitional surface."), farm.Id);
                }

                foreach (AirportPart terminal in plan.Parts)
                {
                    // An old single terminal, or a hall or satellite of a terminal from parts (#1416).
                    if (terminal.Kind != AirportPartKind.Terminal && !AirportTerminals.IsTerminalBuilding(terminal.Kind)) continue;
                    double gap = PolygonGap(outline, AirportReview.Outline(rw, terminal));
                    if (gap < r.FuelPublicDistanceM)
                    {
                        // TRANSLATORS: A check of the airport tool: a fuel farm stands too near the terminal and the public (the rules' distance, 100 m by default).
                        Warn(Translations.Mark("A fuel farm should stand well clear of the terminal and the public."), farm.Id);
                        break;
                    }
                }
            }

            if (firstFarm == null)
            {
                foreach (AirportPart p in plan.Parts)
                {
                    // TRANSLATORS: A check of the airport tool: a fuel pipeline or tanker rack with no fuel farm to bring the fuel to.
                    if (p.Kind == AirportPartKind.FuelPipeline || p.Kind == AirportPartKind.FuelRack) Warn(Translations.Mark("There is no fuel farm to bring fuel to."), p.Id);
                }

                return found;
            }

            bool supplied = plan.Fuel.RailLitresPerDay > 0;   // by rail, once the map was looked at (issue #1421)
            foreach (AirportPart p in plan.Of(AirportPartKind.FuelPipeline))
            {
                if (OpenEnd(plan, p, r) is string open) Warn(open, p.Id);   // no source on the map at its far end (issue #1442)
                bool joins = p.Points.Count >= 2 && (Joins(plan, p.Points[0], long.MaxValue, r) || Joins(plan, p.Points[p.Points.Count - 1], long.MaxValue, r));
                supplied |= joins;
                // TRANSLATORS: A check of the airport tool: a fuel pipeline's end does not reach a fuel farm.
                if (!joins) Warn(Translations.Mark("This pipeline does not reach a fuel farm."), p.Id);
            }

            foreach (AirportPart p in plan.Of(AirportPartKind.FuelRack))
            {
                bool joins = Joins(plan, p.At, long.MaxValue, r);
                // TRANSLATORS: A check of the airport tool: a tanker rack that is not at a fuel farm.
                if (!joins) Warn(Translations.Mark("This tanker rack is not at a fuel farm."), p.Id);
                // TRANSLATORS: A check of the airport tool: a tanker rack with no road tankers to bring fuel.
                else if (p.Value <= 0) Warn(Translations.Mark("This tanker rack has no road tankers."), p.Id);
                else supplied = true;
            }

            // TRANSLATORS: A check of the airport tool: the fuel farm has no pipeline or tanker rack, so no fuel arrives.
            if (!supplied) Warn(Translations.Mark("No pipeline or tanker rack brings fuel to the farm: it will run dry."), firstFarm.Id);

            if (plan.Fuel.DemandAvgL > 0 && plan.Fuel.Day != long.MinValue && HasFarm(plan, plan.Fuel.Day) && CoverDays(plan, plan.Fuel.Day, r) < r.FuelDaysWarn)
            {
                // TRANSLATORS: A check of the airport tool: the fuel stock lasts too few days; {0} is a number of days.
                Warn(Translations.Mark("Less than {0} days of fuel in stock."), firstFarm.Id, Math.Round(r.FuelDaysWarn, 1));
            }

            return found;
        }

        /// <summary>What to say of a pipeline whose far end reaches no source on the map, so nothing comes, or only the assumed supplier's share where the rules give one (issue #1442); null when it does, or the map was not looked at yet.</summary>
        public static string OpenEnd(AirportPlan plan, AirportPart pipeline, AerodromeRules rules = null)
        {
            if (plan.Fuel.Links == null || !plan.Fuel.Links.TryGetValue(pipeline.Id, out FuelLink link)) return null;
            switch (link.Kind)
            {
                case FuelSourceKind.Assumed when !((rules ?? AerodromeRules.Current).FuelAssumedSupplierPct > 0):
                    // TRANSLATORS: A check of the airport tool: a fuel pipeline ends in the open, so no fuel comes through it.
                    return Translations.Mark("This pipeline ends at no refinery, tank farm, oil products pipeline or map edge: it brings no fuel.");
                case FuelSourceKind.Assumed:
                    // TRANSLATORS: A check of the airport tool: a fuel pipeline ends in the open, so only a little fuel comes from a supplier outside the map.
                    return Translations.Mark("This pipeline ends at no refinery, tank farm, oil products pipeline or map edge: a distant supplier sends little.");
                case FuelSourceKind.DryNetwork:
                    // TRANSLATORS: A check of the airport tool: a fuel pipeline joins an oil products pipeline that nothing puts fuel into.
                    return Translations.Mark("The oil products pipeline this one joins has no refinery, tank farm or map edge on it.");
                default:
                    return null;
            }
        }

        /// <summary>The gap between two convex outlines in the same frame, metres (0 when a corner of one is inside the other).</summary>
        public static double PolygonGap(List<(float along, float right)> a, List<(float along, float right)> b)
        {
            if (a.Count < 3 || b.Count < 3) return double.MaxValue;
            double best = double.MaxValue;
            foreach (var p in a)
            {
                if (Inside(b, p)) return 0;
                for (int i = 0; i < b.Count; i++) best = Math.Min(best, SegmentDistance(p, b[i], b[(i + 1) % b.Count]));
            }

            foreach (var p in b)
            {
                if (Inside(a, p)) return 0;
                for (int i = 0; i < a.Count; i++) best = Math.Min(best, SegmentDistance(p, a[i], a[(i + 1) % a.Count]));
            }

            return best;
        }

        static bool Inside(List<(float along, float right)> poly, (float along, float right) p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if ((poly[i].right > p.right) != (poly[j].right > p.right) &&
                    p.along < (poly[j].along - poly[i].along) * (p.right - poly[i].right) / (poly[j].right - poly[i].right) + poly[i].along) inside = !inside;
            }

            return inside;
        }

        static double SegmentDistance((float along, float right) p, (float along, float right) a, (float along, float right) b)
        {
            double dx = b.along - a.along, dz = b.right - a.right, len2 = dx * dx + dz * dz;
            double t = len2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((p.along - a.along) * dx + (p.right - a.right) * dz) / len2));
            double qx = a.along + dx * t - p.along, qz = a.right + dz * t - p.right;
            return Math.Sqrt(qx * qx + qz * qz);
        }
    }
}
