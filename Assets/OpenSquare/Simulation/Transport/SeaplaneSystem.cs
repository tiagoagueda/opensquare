using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Seaplane bases and seaplane lines (issue #1424, docs/AVIATION.md "Seaplane bases"), once
    /// per movement-clock tick: the bases (<see cref="SeaplaneBook"/>) open as their parts do and
    /// cost their upkeep a day; the lines (<see cref="SeaplaneLineSet"/>) fly their day each
    /// calendar day, as the helicopter lines do (<see cref="HeliShuttleSystem"/>), and their fares
    /// and costs go to the budget. Bases are placed and removed by <c>PlaceSeaplaneBaseCommand</c>
    /// and <c>RemoveSeaplaneBaseCommand</c>, part by part by <c>AddSeaplanePartCommand</c>, lines by <c>AddSeaplaneLineCommand</c> and
    /// <c>RemoveSeaplaneLineCommand</c> (the <c>sea</c> console command). Saved by
    /// <see cref="SeaplaneSaveSection"/>. The logic is in Core (<see cref="SeaplaneReview"/>,
    /// <see cref="SeaplanePresets"/>, <see cref="SeaplaneLineSet"/>); this is the glue to the map and the clock.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(TransportSystem))]
    public sealed partial class SeaplaneSystem : SystemBase
    {
        public const string FareIncomeLine = "fee:seaplane_fares";
        public const string CostLine = "transport:seaplanes";
        public const string UpkeepLine = "transport:seaplane_bases";

        public SeaplaneBook Book { get; } = new SeaplaneBook();
        public SeaplaneLineSet Lines { get; } = new SeaplaneLineSet();

        long m_UpkeepDay = long.MinValue;
        long m_Hour = long.MinValue;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            if (Book.Count == 0 && Lines.Count == 0)
            {
                if (NoiseMoved) FollowNoise();   // the last base's noise goes with it
                return;
            }

            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (Core.Setup.GameSetup.Current.Has(Core.Setup.Cheats.InstantConstruction)) Book.OpenAll(clock.DayNumber);
            int residents = SystemAPI.TryGetSingleton(out Core.People.PopulationStats pop) ? pop.Residents : 0;
            long today = clock.DayNumber;
            SeaplaneLineSet lines = Lines;
            // Each base once, and only on the ticks that begin a day or an hour (the set asks for none on the others).
            var stops = new Dictionary<int, SeaplaneStop?>();
            SeaplaneStop? StopAt(int id)
            {
                if (stops.TryGetValue(id, out SeaplaneStop? s)) return s;
                SeaplaneBase b = Book.Find(id);
                return stops[id] = b != null && b.IsOpenOn(today) ? StopOf(World, b, today) : (SeaplaneStop?)null;
            }

            lines.Update(clock.CalendarMs, StopAt, (a, b) => (float)(HeliShuttles.Km(a, b) * 1.3 / 30.0 * 60.0),
                residents, TypeOf, NeedsOf, DepthAt, null, (a, b) => RouteOf(World, a, b));
            long hour = clock.CalendarMs / 3_600_000L;
            if (hour != m_Hour)
            {
                m_Hour = hour;
                lines.SampleHour(clock.CalendarMs, StopAt, TypeOf, HourAt(clock.CalendarMs, today));
                FollowNoise();
            }
            else if (NoiseMoved)
            {
                FollowNoise();
            }

            lines.TakeMoney(out long income, out long cost);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            budget?.Receive(FareIncomeLine, income);
            budget?.Pay(CostLine, cost);

            // Upkeep of every open base, each calendar day begun.
            if (m_UpkeepDay == long.MinValue || today < m_UpkeepDay) m_UpkeepDay = today;
            if (today > m_UpkeepDay)
            {
                long days = System.Math.Min(31, today - m_UpkeepDay);
                m_UpkeepDay = today;
                long upkeep = 0;
                foreach (SeaplaneBase b in Book.Bases)
                {
                    if (b.IsOpenOn(today)) upkeep += SeaplanePartCatalog.UpkeepCentsPerYear(b, today) / 365 * days;
                }

                if (upkeep > 0) budget?.Pay(UpkeepLine, upkeep);
            }
        }

        /// <summary>What a service's craft asks of the water, from its asset's <c>[vehicle_aircraft]</c> table and its wingspan.</summary>
        public static SeaplaneNeeds NeedsOf(SeaplaneServiceType type) => NeedsOfAsset(type?.VehicleAsset);

        public static SeaplaneNeeds NeedsOfAsset(string assetId)
        {
            AssetDefinition def = string.IsNullOrEmpty(assetId) ? null : AssetCatalog.Current?.Find(assetId)?.Definition;
            return def == null ? default : SeaplaneNeeds.Of(def.Aircraft, def.WidthMetres);
        }

        /// <summary>The water's depth at a map point, metres (0 on land or with no map): the sea-floor data of #1266 under the water's surface.</summary>
        public static float DepthAt(float x, float z) => MapSession.HasMap ? MapSession.Current.WaterDepthAt(new float2(x, z)) : 0f;

        /// <summary>
        /// The ship channels a waterlane is checked against (decision AW3): the canals and fairways of the
        /// water network (the ones drawn: a port's approach, a ferry's, a dug canal), refused; the
        /// natural rivers boats use too, which only warn (<see cref="ShipChannel.WarnOnly"/>).
        /// </summary>
        public static List<ShipChannel> Channels()
        {
            var list = new List<ShipChannel>();
            WaterwayNetwork net = MapSession.HasMap ? OpenSquare.Simulation.Shipping.ShippingSession.Network : null;
            if (net == null) return list;
            foreach (WaterwayLane lane in net.Lanes)
            {
                if (lane == null || lane.Removed || lane.Points == null || lane.Points.Length < 2) continue;
                if (lane.Kind == WaterwayKind.Open) continue;
                var points = new List<(float x, float z)>(lane.Points.Length);
                foreach (System.Numerics.Vector2 p in lane.Points) points.Add((p.X, p.Y));
                list.Add(new ShipChannel(points, lane.Width) { WarnOnly = lane.Kind == WaterwayKind.River });
            }

            return list;
        }

        /// <summary>Why a seaplane base of this preset may not go there (English, untranslated), or null; <paramref name="b"/> is the laid-out base.</summary>
        public static string CheckPreset(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, bool editor, out SeaplaneBase b)
        {
            b = null;
            if (preset == null) return Translations.Mark("Unknown seaplane base.");
            if (Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Airport, editor) is string locked) return locked;
            if (!MapSession.HasMap) return Translations.Mark("No city is open.");
            int length = SeaplanePresets.ClampLane(preset, lengthM);
            var lane = new AirportRunway(centre.x, centre.y, headingDeg, length, preset.LaneWidthM > 0 ? preset.LaneWidthM : SeaplaneRules.Current.WidthPreferredM, 0f, 0f);
            b = SeaplanePresets.Build(preset, lane, side);
            foreach (AirportPart p in b.Plan.Parts)
            {
                foreach ((float x, float z) in p.Points)
                {
                    if (!MapSession.Current.Definition.Contains(new float2(x, z))) return Translations.Mark("Outside the map.");
                }
            }

            foreach (AirportPart p in b.Plan.Parts)
            {
                if (ShoreRefusal(em, p, editor) is string taken) return taken;
            }

            if (Of(em.World)?.Book.FullRefusal is string full) return full;
            List<AirportFinding> found = Findings(em, b);
            return AirportReview.Refuses(found, out string refusal) ? refusal : null;
        }

        /// <summary>What a preset would cost there, cents, or 0 when it cannot be built there.</summary>
        public static long PresetCostCents(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side) =>
            CheckPreset(em, preset, centre, headingDeg, lengthM, side, true, out SeaplaneBase b) == null ? SeaplanePartCatalog.PlanPriceCents(b) + WoodCents(b.Plan.Parts.ToArray()) : 0;

        /// <summary>Builds a ready-made base: each part in its own time, the base open when the last is. Null and a reason (untranslated) when it cannot go there.</summary>
        public static SeaplaneBase PlacePreset(EntityManager em, AirportPreset preset, float2 centre, float headingDeg, float lengthM, int side, bool editor, out string reason, out long costCents)
        {
            costCents = 0;
            SeaplaneSystem system = Of(em.World);
            if (system == null)
            {
                reason = Translations.Mark("No city is open.");
                return null;
            }

            reason = CheckPreset(em, preset, centre, headingDeg, lengthM, side, editor, out SeaplaneBase b);
            if (reason != null) return null;
            long today = long.MinValue;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (q.TryGetSingleton(out SimClock clock)) today = clock.DayNumber;
            }

            foreach (AirportPart p in b.Plan.Parts)
            {
                p.OpensDay = Core.Setup.ConstructionSpeeds.OpensDay(today, SeaplanePartCatalog.BuildDays(p), editor);
                p.CostCents = editor ? 0 : SeaplanePartCatalog.PriceCents(p);
            }

            costCents = editor ? 0 : SeaplanePartCatalog.PlanPriceCents(b);   // it counts a part of no price at its full one
            SeaplaneBase placed = system.Book.Add(b, out reason);
            if (placed != null)
            {
                NoteBuilt(em, SeaplaneBuildKind.Base, placed.Id, costCents, placed.Middle);
                Zoning.WoodlandWorks.FellForCity(Zoning.WoodlandWorks.OfRects(GroundsOf(placed.Plan.Parts)), editor); // #1823
            }

            return placed;
        }

        public static SeaplaneSystem Of(World world) => world == null || !world.IsCreated ? null : world.GetExistingSystemManaged<SeaplaneSystem>();
    }

    /// <summary>Seaplane bases and lines in saved games (<see cref="SeaplaneBook.Write"/>, <see cref="SeaplaneLineSet.Write"/>). A save without it had none.</summary>
    [SaveSection]
    public sealed class SeaplaneSaveSection : SaveSection
    {
        public override string Id => "transport.seaplanes";

        /// <summary>1: the bases then the lines, which have their own format number. 2: the bases' format number before them too (<see cref="SeaplaneBook.SaveVersion"/>, issues #1437 to #1439).</summary>
        public override int Version => 2;

        public override int Order => 570;

        public override void Write(SaveWriter w)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(w.EntityManager.World);
            w.Out.Write(system != null);
            if (system == null) return;
            w.Out.Write(SeaplaneBook.SaveVersion);
            system.Book.Write(w.Out);
            w.Out.Write(SeaplaneLineSet.SaveVersion);
            system.Lines.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(r.EntityManager.World);
            if (!r.In.ReadBoolean())
            {
                system?.Book.Clear();
                system?.Lines.Clear();
                return;
            }

            (system?.Book ?? new SeaplaneBook()).Read(r.In, r.Version < 2 ? 1 : r.In.ReadInt32());
            int lines = r.In.ReadInt32();
            (system?.Lines ?? new SeaplaneLineSet()).Read(r.In, lines);
        }

        public override void ReadMissing(SaveReader r)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(r.EntityManager.World);
            system?.Book.Clear();
            system?.Lines.Clear();
        }
    }
}
