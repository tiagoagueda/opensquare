using System;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a ground vehicle yard of an airport of parts (issue #1456;
    /// docs/AVIATION.md "Ground handling"): a click on it shows the airport's
    /// handlers as pictures of a vehicle over their colour, the yard's lit, their
    /// names and fees on mouse-over. A click on another gives it the yard
    /// (<see cref="SetAirportYardCommand"/>). Two more tiles license a handler or let
    /// an airline handle its own planes; under them the lit handler's colour is
    /// picked, and its licence withdrawn. The tiles are kept across the card's
    /// refreshes and made again only when what they show changes, so a click is
    /// never lost. <see cref="InspectTarget.Id"/> is the airport's number and the
    /// yard's part id (<see cref="IdOf"/>).
    /// </summary>
    public sealed class AirportYardInspector : IInspector
    {
        public static readonly AirportYardInspector Instance = new AirportYardInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>The height of the box picked, metres: a catering truck's.</summary>
        const float PickHeight = 4f;

        /// <summary>The plane the fees are told for: an A320's seats.</summary>
        const int FeeSeats = 180;

        readonly VisualElement m_Page = new VisualElement();
        string m_Shape;

        static long IdOf(int airport, int part) => ((long)airport << 32) | (uint)part;

        static bool TryGet(EntityManager em, long id, out Airport airport, out AirportPart yard)
        {
            airport = AirportEditor.Book(em)?.Find((int)(id >> 32));
            yard = airport?.Plan?.Find((int)(id & 0xffffffffL));
            return yard != null && yard.Kind == AirportPartKind.GseYard;
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            AirportBook book = MapSession.HasMap ? AirportEditor.Book(em) : null;
            if (book == null) return false;
            Vector3 o = ray.origin, d = ray.direction;
            float ground = !float.IsInfinity(groundDistance) && groundDistance > 0f ? groundDistance : float.MaxValue;
            bool found = false;
            foreach (Airport a in book.All)
            {
                if (a.Plan == null) continue;
                foreach (AirportPart p in a.Plan.Of(AirportPartKind.GseYard))
                {
                    (float width, float depth) = AirportPartCatalog.Size(p);
                    (float x, float z) = p.At;
                    float h = math.radians(p.HeadingDeg), y = MapSession.Current.HeightAt(new float2(x, z));
                    float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, x, z, math.sin(h), math.cos(h), width * 0.5f, depth * 0.5f, y, y + PickHeight);
                    if (!InspectMaths.InFrontOfGround(t, ground) || t >= distance) continue;
                    distance = t;
                    target = new InspectTarget(Entity.Null, IdOf(a.Number, p.Id));
                    found = true;
                }
            }

            return found;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => MapSession.HasMap && TryGet(em, target.Id, out _, out _);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            if (!TryGet(em, target.Id, out Airport airport, out AirportPart part)) return;
            // TRANSLATORS: The title of an airport's vehicle yard's card: the depot of the ground vehicles (tugs, loaders, buses) that serve the stands. Short text: keep the translation short too
            view.Title(IconKind.Freight, Translations.T("Vehicle yard"));
            (float x, float z) = part.At;
            view.GoTo(new float3(x, MapSession.Current.HeightAt(new float2(x, z)), z));

            GroundYard yard = null;
            GroundService ground = airport.Layout?.Ground;
            if (ground != null)
            {
                foreach (GroundYard y in ground.Yards)
                {
                    if (y.Part.Id == part.Id) yard = y;
                }
            }

            if (yard != null)
            {
                view.Row(IconKind.Freight, yard.Vehicles.ToString(Translations.Culture),
                    // TRANSLATORS: The tooltip of the number of vehicles in an airport's vehicle yard's card. {0} is how many of them are electric
                    Translations.T("Vehicles of the yard, {0} of them electric", yard.ElectricVehicles));
                // TRANSLATORS: A row of an airport's vehicle yard's card: how many stands (where planes park) it serves, of the most it can. {0} and {1} are numbers
                view.Row(IconKind.SurfaceParking, Translations.T("{0} of {1}", yard.Stands.Count, yard.Capacity),
                    // TRANSLATORS: The tooltip of a row of an airport's vehicle yard's card, beside two numbers such as "8 of 10".
                    Translations.T("The stands it serves, of the most it can"));
            }

            AirportPlan plan = airport.Plan;
            string shape = Shape(target.Id, plan, part.Id);
            if (shape != m_Shape)
            {
                m_Shape = shape;
                m_Page.Clear();
                AirportHandler chosen = plan.Handler(plan.YardOf(part.Id).HandlerId) ?? plan.Handler(0);
                m_Page.Add(HandlerRow(airport.Number, plan, part.Id, chosen));
                m_Page.Add(ColourRow(airport.Number, plan, chosen));
            }

            view.Add(m_Page);
        }

        static string Shape(long id, AirportPlan plan, int part)
        {
            YardSetting set = plan.YardOf(part);
            var sb = new StringBuilder();
            sb.Append(id).Append('|').Append(set.HandlerId).Append('|').Append(set.ElectricPct).Append('|').Append(set.FleetPct).Append('|').Append(Translations.Culture.Name);
            foreach (AirportHandler h in plan.Handlers) sb.Append('|').Append(h.Id).Append(':').Append((int)h.Kind).Append(':').Append(h.Colour).Append(':').Append(h.Name);
            return sb.ToString();
        }

        /// <summary>The airport's handlers, the yard's lit, then the tiles that add one.</summary>
        static VisualElement HandlerRow(int airport, AirportPlan plan, int part, AirportHandler chosen)
        {
            VisualElement row = Ui.Box("os-dock-option-row");
            foreach (AirportHandler h in plan.Handlers)
            {
                YardSetting setting = plan.YardOf(part);
                setting.HandlerId = h.Id;
                Button tile = Tile(IconKind.Freight, VehicleOf(h.Kind), Describe(h), h == chosen,
                    () => CommandQueue.Enqueue(new SetAirportYardCommand(airport, part, setting)));
                var strip = new VisualElement { pickingMode = PickingMode.Ignore };
                strip.style.position = Position.Absolute;
                strip.style.left = 4;
                strip.style.right = 4;
                strip.style.bottom = 3;
                strip.style.height = 6;
                strip.style.backgroundColor = UiColours.FromRgb((int)AirportHandling.LiveryOf(plan, h.Id));
                tile.Add(strip);
                row.Add(tile);
            }

            bool room = plan.Handlers.Count < AirportHandlingEditor.MaxHandlers;
            void Add(HandlerKind kind, string tooltip)
            {
                Button tile = Tile(IconKind.Plus, null, room ? tooltip : Translations.T("No more handlers can be licensed here."), false,
                    () => CommandQueue.Enqueue(new AddAirportHandlerCommand(airport, kind, string.Empty, AirportHandling.FreeColour(plan))));
                tile.SetEnabled(room);
                // The vehicle it would drive, small beside the plus.
                var picture = new VisualElement { pickingMode = PickingMode.Ignore };
                picture.style.position = Position.Absolute;
                picture.style.right = 1;
                picture.style.bottom = 1;
                picture.style.width = 28;
                picture.style.height = 24;
                DockPictures.OfTool(picture, null, VehicleOf(kind));
                tile.Add(picture);
                row.Add(tile);
            }

            // TRANSLATORS: The tooltip of a button in an airport's vehicle yard's card: lets another company serve planes on the ground (load bags, push planes back) at this airport.
            Add(HandlerKind.Licensed, Translations.T("License another ground handler: it brings its own vehicles and staff, and pays the airport a licence fee"));
            // TRANSLATORS: The tooltip of a button in an airport's vehicle yard's card: lets an airline serve its own planes on the ground at this airport.
            Add(HandlerKind.SelfHandling, Translations.T("Let an airline handle its own planes: it brings its own vehicles and staff, and pays the airport a licence fee"));
            return row;
        }

        /// <summary>The colours the lit handler's vehicles may have, its own marked, and the tile that withdraws its licence.</summary>
        static VisualElement ColourRow(int airport, AirportPlan plan, AirportHandler chosen)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            uint own = AirportHandling.LiveryOf(plan, chosen.Id);
            int id = chosen.Id;
            foreach (uint colour in AirportHandling.LiveryPalette)
            {
                uint c = colour;
                var swatch = new Button(() => CommandQueue.Enqueue(new SetAirportHandlerColourCommand(airport, id, c)));
                swatch.AddToClassList("os-district-colour");
                swatch.style.backgroundColor = UiColours.FromRgb((int)c);
                swatch.SetSelected(own == c);
                // TRANSLATORS: The tooltip of a colour in an airport's vehicle yard's card. {0} is the name of a ground handler
                swatch.tooltip = Translations.T("The colour of the vehicles: {0}", NameOf(chosen));
                row.Add(swatch);
            }

            if (id != 0)
            {
                row.Add(Tile(IconKind.Remove, null,
                    // TRANSLATORS: The tooltip of a button in an airport's vehicle yard's card. {0} is the name of a ground handler
                    Translations.T("Withdraw the licence of {0}: its yards go to the airport company", NameOf(chosen)), false,
                    () => CommandQueue.Enqueue(new RemoveAirportHandlerCommand(airport, id))));
            }

            return row;
        }

        /// <summary>The vehicle that stands for a kind of handler in the pictures.</summary>
        static string VehicleOf(HandlerKind kind) =>
            (kind == HandlerKind.AirportCompany ? GroundVehicles.TugTowbar : kind == HandlerKind.Licensed ? GroundVehicles.BaggageTractor : GroundVehicles.Stairs).Model(false);

        static string NameOf(AirportHandler h)
        {
            if (!string.IsNullOrEmpty(h.Name)) return h.Name;
            switch (h.Kind)
            {
                // TRANSLATORS: A ground handler's name: the company that runs the airport, serving the planes on the ground itself. Short text: keep the translation short too
                case HandlerKind.AirportCompany: return Translations.T("Airport company");
                // TRANSLATORS: A ground handler's name: an airline that serves its own planes on the ground. {0} is a number that tells several apart
                case HandlerKind.SelfHandling: return Translations.T("Self-handling airline {0}", h.Id);
                // TRANSLATORS: A ground handler's name: a company licensed to serve planes on the ground. {0} is a number that tells several apart
                default: return Translations.T("Licensed handler {0}", h.Id);
            }
        }

        /// <summary>A handler's name, and what the airport earns by it.</summary>
        static string Describe(AirportHandler h)
        {
            AerodromeRules r = AerodromeRules.Current;
            long fee = AirportHandling.FeeCents(FeeSeats, false, r), licence = fee * r.HandlingLicenceFeeBp / 10_000;
            string earns;
            switch (h.Kind)
            {
                case HandlerKind.AirportCompany:
                    // TRANSLATORS: Part of a ground handler's tooltip in an airport's vehicle yard's card. {0} is an amount of money; {1} is a number of seats
                    earns = Translations.T("The airport earns {0} for each turn of a plane of {1} seats, and pays for the vehicles.", MunicipalBudget.Money(fee), FeeSeats);
                    break;
                case HandlerKind.SelfHandling:
                    // TRANSLATORS: Part of a ground handler's tooltip in an airport's vehicle yard's card. {0} is an amount of money; {1} is a number of seats
                    earns = Translations.T("It pays the airport {0} for each turn of a plane of {1} seats, and pays for its vehicles.", MunicipalBudget.Money(licence), FeeSeats);
                    break;
                default:
                    // TRANSLATORS: Part of a ground handler's tooltip in an airport's vehicle yard's card. {0} and {2} are amounts of money; {1} is a number of seats
                    earns = Translations.T("It earns {0} for each turn of a plane of {1} seats, pays the airport {2} of it, and pays for its vehicles.",
                        MunicipalBudget.Money(fee), FeeSeats, MunicipalBudget.Money(licence));
                    break;
            }

            return NameOf(h) + "\n" + earns;
        }

        /// <summary>A picture tile: the asset's picture over a pictogram, its name as the tooltip, lit when chosen.</summary>
        static Button Tile(IconKind icon, string assetId, string name, bool chosen, Action click)
        {
            var tile = new Button(click);
            tile.AddToClassList("os-tool");
            tile.AddToClassList("os-option");
            tile.AddToClassList("os-dock-tile");
            tile.EnableInClassList("os-on", chosen);
            tile.Add(new Icon(icon));
            if (!string.IsNullOrEmpty(assetId)) DockPictures.OfTool(tile, null, assetId);
            tile.tooltip = name;
            return tile;
        }
    }
}
