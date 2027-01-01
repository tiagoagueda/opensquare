using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The card of a freight terminal (#1363), opened by a click on any of its loading places, stores and gates, or on a sorting yard's tracks (#1364): what it
    /// still needs, how full each kind of goods' room is, its trains, docks and staff, whether it sorts wagons, its hours, its points to the line,
    /// the train it sends, and its parts, each with an amber mark where something is said against it. A click on a part
    /// picks it, and the bin takes that one away. Pictures; names, numbers and prices on mouse-over. The rows that are
    /// clicked are kept across refreshes and made again only when what they offer changes, so a click is never lost.
    /// </summary>
    public sealed partial class FreightTerminalInspector : IInspector
    {
        public static readonly FreightTerminalInspector Instance = new FreightTerminalInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>The height of the boxes picked, metres.</summary>
        const float PickHeight = 8f;

        /// <summary>How near a click must be to a sorting yard's track, metres.</summary>
        const float YardReach = 3f;

        readonly VisualElement m_Page = new VisualElement();
        readonly List<TerminalUse> m_Uses = new List<TerminalUse>();
        string m_Shape;

        // The part picked on the card, by persistent id, and the target it was picked for.
        long m_Picked;
        InspectTarget m_Target;

        // What the terminal is and what is said against its parts, worked out again only after an edit.
        int m_Version = int.MinValue;
        uint m_Roads;
        Entity m_Known;
        TerminalModel m_Model;
        readonly List<PartOf> m_Parts = new List<PartOf>();

        struct PartOf
        {
            public long Id;
            public Entity Entity;
            public string Glyph, Name, Warning;
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!FreightQueries.Any(em)) return false;
            float ground = !float.IsInfinity(groundDistance) && groundDistance > 0f ? groundDistance : float.MaxValue;
            Entity best = Entity.Null;
            Nearest<LoadingPlace>(em, ray, ground, ref best, ref distance);
            Nearest<FreightStorage>(em, ray, ground, ref best, ref distance);
            Nearest<TerminalPart>(em, ray, ground, ref best, ref distance);
            if (best == Entity.Null)
            {
                // A sorting yard is only track (#1364); a little before the road's own card, which has it at 0.5.
                if (ground == float.MaxValue) return false;
                Vector3 at = ray.GetPoint(ground);
                Entity yard = FreightQueries.YardUnder(em, new float3(at.x, at.y, at.z), YardReach);
                if (yard == Entity.Null) return false;
                target = new InspectTarget(yard);
                distance = ground + 0.4f;
                return true;
            }

            target = new InspectTarget(FreightQueries.TerminalOf(em, best), (long)PersistentIds.Of(em, best));
            return true;
        }

        static void Nearest<T>(EntityManager em, Ray ray, float ground, ref Entity best, ref float distance) where T : unmanaged, IComponentData
        {
            Vector3 o = ray.origin, d = ray.direction;
            var boxes = new List<Rect2>();
            foreach (Entity e in FreightQueries.All<T>(em))
            {
                Entity terminal = FreightQueries.TerminalOf(em, e);
                if (terminal == Entity.Null || !em.Exists(terminal)) continue;
                boxes.Clear();
                FreightQueries.Footprint(em, e, boxes);
                float y = FreightQueries.Middle(em, e).y;
                foreach (Rect2 r in boxes)
                {
                    float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, r.Centre.x, r.Centre.y, r.Forward.x, r.Forward.y, r.HalfSize.x, r.HalfSize.y, y - 0.5f, y + PickHeight);
                    if (!InspectMaths.InFrontOfGround(t, ground) || t >= distance) continue;
                    distance = t;
                    best = e;
                }
            }
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<FreightTerminal>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity terminal = target.Entity;
            FreightTerminal t = em.GetComponentData<FreightTerminal>(terminal);
            if (m_Target.Entity != target.Entity || m_Target.Id != target.Id)
            {
                m_Target = target;
                m_Picked = target.Id;
            }

            Learn(em, terminal);
            view.Title(IconKind.Freight, FreightQueries.NameOf(t));
            view.Lens("transit.lines");
            view.Edit(FreightHud.PlaceId);
            view.Role(FreightHud.PlaceId);
            if (m_Model == null) return;
            PartOf picked = m_Parts.Find(p => p.Id == m_Picked);
            view.GoTo(picked.Id == 0 && m_Parts.Count == 0 ? FreightQueries.GateOf(em, terminal) : FreightQueries.Middle(em, picked.Id != 0 ? picked.Entity : m_Parts[0].Entity));

            BusService buses = TransportSystem.Of(em.World)?.Buses;
            // The terminal as its trains know it has its staff and the wagons there are; just after an edit the one read here.
            FreightYard yard = default;
            bool runs = buses != null && buses.TryFreightYard(m_Model.Key, out yard) && yard.Work != null;
            TerminalModel work = runs ? yard.Work : m_Model;
            TerminalTrains trains = null;
            if (buses != null) buses.TryTerminalTrains(m_Model.Key, out trains);

            string missing = RollingRoadLines.GoodsMissing(m_Model);
            if (missing != null) view.Row(IconKind.Warning, Translations.T(missing), null, FactTone.Warning);
            FirmSidingCard.Fill(em, terminal, work, view);
            if (m_Model.Parcels) FillParcels(em, terminal, view);
            FillUses(em, work, view);
            FillStanding(em, buses, work, view);
            if (work.IsYard) FillYard(work, view);
            else if (!RollingRoadLines.OnlyRamp(work)) FillTrains(em, work, runs, yard, trains, view);
            RollingRoadCard.Fill(em.World, work, view);
            FillStaff(terminal, view);

            string shape = Shape(em, terminal, t, trains);
            if (shape != m_Shape)
            {
                m_Shape = shape;
                Redraw(em, terminal, t, trains);
            }

            view.Add(m_Page);
            FillPicked(view);
        }

        /// <summary>The terminal's model, its parts and what is said against them, once for each edit of a terminal, a road, or a port or an airport, whose dangerous goods count too.</summary>
        void Learn(EntityManager em, Entity terminal)
        {
            uint roads = unchecked(Simulation.Roads.RoadNetworkEditor.GetVersion(em) * 31 + TransportEditor.Version(em));
            roads = unchecked((roads * 31 + Simulation.Assets.PlacedAssets.Version(em)) * 31 + (uint)AirportEditor.Book(em).Version);
            if (m_Known == terminal && m_Version == FreightQueries.Version && m_Roads == roads) return;
            m_Known = terminal;
            m_Version = FreightQueries.Version;
            m_Roads = roads;
            m_Parts.Clear();
            if (!FreightQueries.TryModel(em, terminal, out m_Model)) return;
            void Add(Entity e, string glyph, string name)
            {
                string warning = FreightQueries.WarningOf(em, e);
                m_Parts.Add(new PartOf { Id = (long)PersistentIds.Of(em, e), Entity = e, Glyph = glyph, Name = Translations.T(name), Warning = warning == null ? null : Translations.T(warning) });
            }

            foreach (Entity e in FreightQueries.Of<LoadingPlace>(em, terminal))
            {
                LoadingPlaceKind kind = em.GetComponentData<LoadingPlace>(e).Kind;
                Add(e, FreightGlyphs.Of(kind), LoadingPlaceKinds.Name(kind));
            }

            foreach (Entity e in FreightQueries.Of<FreightStorage>(em, terminal))
            {
                FreightStorageKind kind = em.GetComponentData<FreightStorage>(e).Kind;
                Add(e, FreightGlyphs.Of(kind), FreightStorageKinds.Name(kind));
            }

            foreach (Entity e in FreightQueries.Of<TerminalPart>(em, terminal)) Add(e, FreightGlyphs.Gate, s_Gate);
        }

        // TRANSLATORS: a part of a railway goods terminal: where lorries drive in.
        static readonly string s_Gate = Translations.Mark("Lorry gate");

        // ---- what is shown -------------------------------------------------------------------

        /// <summary>A bar for each kind of goods it keeps, amber when more lies there than there is room for or a shared shed is full, then the kinds nothing hauls and why animals go by road.</summary>
        void FillUses(EntityManager em, TerminalModel work, InspectView view)
        {
            var traffic = em.World.GetExistingSystemManaged<TrafficSystem>();
            m_Uses.Clear();
            m_Stock.Clear();
            if (traffic?.Freight != null)
            {
                traffic.Freight.Rooms.Recount(m_Stock, traffic.Tick);
                TerminalRooms.Uses(work, m_Stock, m_Uses);
            }

            // TRANSLATORS: Heading on a railway goods terminal's card: how full it is.
            if (m_Uses.Count > 0) view.Section(IconKind.Box, Translations.T("Goods there"));
            foreach (TerminalUse use in m_Uses)
            {
                bool over = FreightTerminalFacts.Over(use) || FreightTerminalFacts.FullShared(use);
                var row = Ui.Box("os-row", "os-inspect-row");
                row.Add(GlyphIcon(FreightTerminalFacts.GlyphOf(use.Stock), IconKind.Box, over).Classes("os-lead-sm"));
                var bar = Ui.Box("os-politics-bar");
                var fill = Ui.Box("os-politics-bar-fill", over ? "os-politics-mid" : "os-politics-good");
                fill.style.width = Length.Percent(FreightTerminalFacts.ShareOf(use) * 100f);
                bar.Add(fill);
                row.Add(bar);
                row.tooltip = FreightTerminalFacts.Use(use);
                view.Add(row);
            }

            FillDangerous(view);
            List<StockClass> without = FreightTerminalFacts.WithoutWagon(work);
            // A firm's siding says it only where the firm has animals (FirmSidingCard).
            string animals = work.Firm == 0 ? FreightTerminalFacts.NoLivestock(work) : null;
            if (without.Count == 0 && animals == null) return;
            var tiles = Ui.Box("os-dock-option-row");
            foreach (StockClass s in without) tiles.Add(Shown(FreightTerminalFacts.GlyphOf(s), IconKind.Box, FreightTerminalFacts.NoWagon(work, s), true));
            if (animals != null) tiles.Add(TurnedAway(FreightTerminalFacts.GlyphOf(StockClass.Livestock), animals));
            view.Add(tiles);
        }

        /// <summary>Its trains and what one is, how often it is cut, how many stand there, the lorries served at once and the wagons sorted.</summary>
        void FillTrains(EntityManager em, TerminalModel work, bool runs, in FreightYard yard, TerminalTrains trains, InspectView view)
        {
            TransitVehicleType train = trains?.Default;
            TerminalFigures figures = work.Figures(FreightTrackRules.Current, RailFreight.LocoMetres, RailFreight.WagonMetres);
            int services = 0;
            RailFreightBook book = em.World.GetExistingSystemManaged<TrafficSystem>()?.Freight?.Rail;
            if (book != null)
            {
                foreach (FreightRoute r in book.Routes)
                {
                    // By its yard, never by the line's number.
                    if (r.YardKey == work.Key) services += r.Trains;
                }
            }

            view.Section(IconKind.Train, Translations.T("Its freight train"));
            var row = Ui.Box("os-dock-option-row");
            int held = runs ? yard.TrainsHeld : figures.TrainsHeld, cuts = runs ? yard.Cuts : figures.Cuts;
            // TRANSLATORS: On a railway goods terminal's card. {0} is the number of freight trains that serve it.
            string running = Translations.N(services, "{0} train serves it", "{0} trains serve it");
            // TRANSLATORS: On a railway goods terminal's card, under the number of trains that serve it. {0} is how many trains its tracks have room for at once.
            if (!work.Parcels) running += "\n" + Translations.N(held, "Room for {0} train at once", "Room for {0} trains at once");
            row.Add(Shown(null, IconKind.Train, running, services == 0));
            int wagons = train != null ? Math.Max(0, train.Cars - 1) : figures.Wagons;
            // TRANSLATORS: On a railway goods terminal's card: how long its train is. {0} is the number of wagons.
            string length = Translations.N(wagons, "Train of {0} wagon", "Train of {0} wagons");
            float metres = train != null ? train.LengthMetres : figures.TrainMetres;
            if (metres > 0f) length += ", " + DisplayUnits.Length(metres);
            row.Add(Shown(null, IconKind.Ruler, length, wagons == 0));
            if (cuts > 0)
            {
                // TRANSLATORS: On a railway goods terminal's card: its train is longer than one loading track, so it is taken apart and stands on several. {0} is how many times it is divided.
                row.Add(Shown(null, IconKind.Split, Translations.N(cuts, "Its train is divided {0} time over the loading tracks, which takes time", "Its train is divided {0} times over the loading tracks, which takes time"), false));
            }

            AddBarred(work, row);
            if (work.BlocksLine) row.Add(Shown(null, IconKind.Warning, Translations.T(LoadingPlaceChecks.OnRunningLine), true));

            // No lorry comes to a firm's own siding.
            if (work.Firm == 0)
            {
                // TRANSLATORS: On a railway goods terminal's card. {0} is the number of lorries that are loaded or unloaded at the same time.
                row.Add(Shown(FreightGlyphs.Of(LoadingPlaceKind.GoodsDockRoad), IconKind.Freight, Translations.N(work.LorryDocks, "{0} lorry served at once", "{0} lorries served at once"), false));
            }

            if (SortedTile(work) is VisualElement sorted) row.Add(sorted);
            view.Add(row);
        }

        /// <summary>The sign of each kind of track no train waits on though it is for that, with the reason on mouse-over (#1760).</summary>
        internal static void AddBarred(TerminalModel work, VisualElement row)
        {
            var said = new HashSet<(FreightTrackRole, WaitBar)>();
            foreach (TerminalTrack t in work.Tracks)
            {
                WaitBar bar = TerminalModel.BarOf(t);
                if (TerminalStands.Reason(bar) is string why && said.Add((t.Role, bar)))
                    row.Add(Shown(FreightGlyphs.Of(t.Role), IconKind.Train, Translations.T(FreightTrackRoles.Name(t.Role)) + "\n" + Translations.T(why), true));
            }
        }

        void FillStaff(Entity terminal, InspectView view)
        {
            FreightStaffEntry staff = FreightTerminalStaff.Of(terminal);
            if (staff == null) return;
            var row = Ui.Box("os-dock-option-row");
            Fact fact = FirmFacts.Staffing(staff.Workers, staff.Jobs);
            string text = staff.Workers < 0
                // TRANSLATORS: On a railway goods terminal's card before the city's economy has started. {0} is the number of jobs there.
                ? Translations.N(staff.Jobs, "{0} job", "{0} jobs")
                : Translations.T(fact.English, staff.Workers, staff.Jobs);
            // TRANSLATORS: On a railway goods terminal's card, under its number of workers: short of staff it loads and unloads more slowly. {0} is a share, such as 60%.
            if (staff.Staffing < 1f) text += "\n" + Translations.T("Works at {0} of its speed", DisplayUnits.Permille((int)Math.Round(Math.Max(0.25f, staff.Staffing) * 100f) * 10));
            row.Add(Shown(null, IconKind.Work, text, staff.Workers >= 0 && staff.Workers < staff.Jobs));
            // TRANSLATORS: On a railway goods terminal's card. {0} is the money its places, stores and gates cost each year, without wages. The city pays it, or the firm at a firm's own siding, so do not say who pays.
            row.Add(Shown(null, IconKind.Money, Translations.T("Upkeep a year: {0}", MunicipalBudget.Money(staff.UpkeepCentsPerYear)), false));
            view.Add(row);
        }

        // ---- what is clicked -----------------------------------------------------------------

        string Shape(EntityManager em, Entity terminal, in FreightTerminal t, TerminalTrains trains)
        {
            YardTrack track = FreightQueries.TrackOf(em, terminal);
            var sb = new StringBuilder();
            sb.Append(t.Number).Append('|').Append(m_Version).Append('|').Append(m_Roads).Append('|').Append(m_Picked).Append('|').Append((int)t.Connection).Append('|')
                .Append(t.OpenMinute).Append('-').Append(t.CloseMinute).Append('-').Append(t.Days).Append('|').Append(ChoiceOf(em, terminal)).Append('|').Append(track).Append('|')
                .Append(trains?.Default?.AssetId).Append('|').Append(Translations.Language);
            long? today = FreightYardInspector.Today(em);
            foreach (CatalogAsset a in FreightTrains.Locomotives(AssetCatalog.Current, track, today)) sb.Append('|').Append(a.FullId);
            sb.Append('#');
            foreach (CatalogAsset a in FreightTrains.Wagons(AssetCatalog.Current, track, today)) sb.Append('|').Append(a.FullId);
            return sb.ToString();
        }

        static string ChoiceOf(EntityManager em, Entity terminal)
        {
            if (!em.HasComponent<FreightTerminalTrain>(terminal)) return string.Empty;
            FreightTerminalTrain chosen = em.GetComponentData<FreightTerminalTrain>(terminal);
            return chosen.Automatic != 0 ? string.Empty : chosen.Train.ToString();
        }

        void Redraw(EntityManager em, Entity terminal, FreightTerminal t, TerminalTrains trains)
        {
            m_Page.Clear();
            FreightTrains.TryChoice(ChoiceOf(em, terminal), out string loco, out string wagon);
            loco ??= string.Empty;
            wagon ??= string.Empty;
            OpeningHours hours = TerminalBudget.HoursOf(t.OpenMinute, t.CloseMinute, t.Days);

            m_Page.Add(HoursRow(t.Number, loco, wagon, hours));
            if (t.LegacyAccess == 0)
            {
                // A parcel terminal's trains stop on the running line: it has no points to work.
                if (!m_Model.Parcels) m_Page.Add(ConnectionRow(t));
            }
            else
            {
                var old = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
                // TRANSLATORS: On the card of a railway goods terminal made from an old freight yard: its tracks need not be joined to the line, for trains reach it as they did before.
                old.Add(Shown(null, IconKind.Link, Translations.T("Trains reach it as they reached the old yard: no track to the line is needed"), false));
                m_Page.Add(old);
            }

            if (SortingRow(m_Model) is VisualElement sorting) m_Page.Add(sorting);
            if (DangerousRow(em, terminal, t.Number) is VisualElement dangerous) m_Page.Add(dangerous);
            YardTrack track = FreightQueries.TrackOf(em, terminal);
            long? today = FreightYardInspector.Today(em);
            List<CatalogAsset> locos = FreightTrains.Locomotives(AssetCatalog.Current, track, today), wagons = FreightTrains.Wagons(AssetCatalog.Current, track, today);
            TransitVehicleType standard = (loco.Length == 0 ? trains?.Default : null) ?? FreightTrains.DefaultTrain(AssetCatalog.Current, track, today) ?? RailFreight.Train;
            // The train goes with the hours in one command: the ones it has stay.
            void Send(string l, string w) => CommandQueue.Enqueue(new SetTerminalTrainCommand(t.Number, l, w, hours.OpenMinute, hours.CloseMinute, hours.Days));
            // Where only lorries board, or wagons are only sorted, there is no goods train to choose.
            bool goods = !RollingRoadLines.OnlyRamp(m_Model) && !m_Model.IsYard;
            if (goods) m_Page.Add(FreightYardInspector.LocomotiveRow(standard, locos, loco, wagon, wagons, Send));
            if (goods && loco.Length > 0) m_Page.Add(FreightYardInspector.WagonRow(wagons, loco, wagon, Send));

            if (m_Parts.Count > 0) m_Page.Add(PartsRow(em, terminal, t, trains));
            PartOf picked = m_Parts.Find(p => p.Id == m_Picked);
            if (picked.Id != 0) m_Page.Add(PickedRow(em, picked));
        }

        static VisualElement HoursRow(int number, string loco, string wagon, OpeningHours now)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            IconKind[] icons = { IconKind.Weekday, IconKind.Calendar, IconKind.Clock };
            bool known = false;
            for (int i = 0; i < FreightTerminalFacts.Hours.Length; i++)
            {
                OpeningHours h = FreightTerminalFacts.Hours[i];
                bool on = FreightTerminalFacts.Same(h, now);
                known |= on;
                Button tile = FreightYardInspector.Tile(new Icon(icons[i]), null, FirmFacts.HoursText(h), on,
                    () => CommandQueue.Enqueue(new SetTerminalTrainCommand(number, loco, wagon, h.OpenMinute, h.CloseMinute, h.Days)));
                tile.name = "terminal.hours." + i; // for scripted runs (-osuiscript)
                row.Add(tile);
            }

            // Hours of its own, from a save or a command: shown as they are.
            if (!known) row.Add(Shown(null, IconKind.Clock, FirmFacts.HoursText(now), false));
            return row;
        }

        /// <summary>Its points to the line, by hand or signalled; both amber while none is chosen.</summary>
        static VisualElement ConnectionRow(in FreightTerminal t)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            int number = t.Number;
            YardConnection now = t.Connection;
            void Add(YardConnection c, IconKind icon)
            {
                Icon picture = new Icon(icon);
                if (now == YardConnection.None) picture.AddToClassList("os-lines-warn");
                long cents = now == c ? 0 : FreightPartChecks.ConnectionChangeCents(now, c);
                row.Add(FreightYardInspector.Tile(picture, null, FreightTerminalFacts.Connection(c, cents), now == c, () => CommandQueue.Enqueue(new SetTerminalConnectionCommand(number, c))));
            }

            Add(YardConnection.GroundFrame, IconKind.Person);
            Add(YardConnection.Signalled, IconKind.Traffic);
            return row;
        }

        /// <summary>A tile for each part, the picked one lit, amber where something is said against it.</summary>
        VisualElement PartsRow(EntityManager em, Entity terminal, FreightTerminal t, TerminalTrains trains)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            World world = em.World;
            foreach (PartOf p in m_Parts)
            {
                long id = p.Id;
                row.Add(FreightYardInspector.Tile(GlyphIcon(p.Glyph, IconKind.Freight, p.Warning != null), null, p.Warning == null ? p.Name : p.Name + "\n" + p.Warning, id == m_Picked, () =>
                {
                    m_Picked = m_Picked == id ? 0 : id;
                    // The rows as they are now; what else changed comes with the next refresh.
                    if (world.IsCreated && world.EntityManager.Exists(terminal)) Redraw(world.EntityManager, terminal, t, trains);
                }));
            }

            return row;
        }

        /// <summary>What is said against the picked part, and the bin that takes it away.</summary>
        static VisualElement PickedRow(EntityManager em, PartOf part)
        {
            VisualElement row = Ui.Box("os-dock-option-row");
            if (part.Warning != null) row.Add(Shown(null, IconKind.Warning, part.Warning, true));
            float3 at = FreightQueries.Middle(em, part.Entity);
            Func<ISimCommand> remove = em.HasComponent<LoadingPlace>(part.Entity) ? () => new RemoveLoadingPlaceCommand(at)
                : em.HasComponent<FreightStorage>(part.Entity) ? () => new RemoveFreightStorageCommand(at)
                : () => (ISimCommand)new RemoveTerminalPartCommand(at);
            // TRANSLATORS: A button's tooltip on a railway goods terminal's card. {0} is one of its parts, such as "Lorry gate" or "Stockpile".
            row.Add(FreightYardInspector.Tile(new Icon(IconKind.Bulldoze), null, Translations.T("Remove: {0}", part.Name), false, () => CommandQueue.Enqueue(remove())));
            return row;
        }

        // ---- tiles ---------------------------------------------------------------------------

        internal static Icon GlyphIcon(string glyph, IconKind other, bool amber)
        {
            Icon icon = string.IsNullOrEmpty(glyph) ? new Icon(other) : new Icon(glyph);
            if (amber) icon.AddToClassList("os-lines-warn");
            return icon;
        }

        /// <summary>A picture that only says something, on mouse-over; amber for what needs a look.</summary>
        internal static VisualElement Shown(string glyph, IconKind other, string tooltip, bool amber)
        {
            var tile = new VisualElement();
            tile.AddToClassList("os-option");
            tile.AddToClassList("os-dock-tile");
            tile.Add(GlyphIcon(glyph, other, amber));
            tile.tooltip = tooltip;
            return tile;
        }
    }
}
