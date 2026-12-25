using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The air cargo tools (issue #1421; docs/AVIATION.md "Air cargo"): a cargo
    /// shed drawn by its front and depth on whole bays, its rooms added by the m²
    /// with a click in it, a high-bay store on its bays, truck docks along the back
    /// of a cargo building, the lorry yard, the sort hub, the mail centre, stands for
    /// freighters, and taking any of them away. Pictures first; the options of a tool
    /// show only while it is in hand. The card by the cursor says the price, what the
    /// checks refuse and warn of, and before the first shed or freighter stand what
    /// changes for good (decisions T11, T13). The places are
    /// <see cref="AirportCargoPlacing"/>'s, the checks and the money the commands'.
    /// </summary>
    public static partial class PathToolsHud
    {
        const string CargoPrefix = "transport.airport.cargo-";

        static readonly AirportPartKind[] s_CargoRooms =
        {
            AirportPartKind.ColdRoom, AirportPartKind.DangerousGoodsRoom, AirportPartKind.AnimalCentre, AirportPartKind.Vault, AirportPartKind.BondedZone,
        };

        /// <summary>The m² a click adds to a room, or takes off it.</summary>
        static readonly int[] s_CargoRoomSteps = { 100, 500, 2_000, -100, -500 };

        /// <summary>The doors of a row of docks; 0: as many as the building still wants.</summary>
        static readonly int[] s_CargoDoors = { 0, 2, 4, 8, 12, 20, 40 };
        static readonly int[] s_CargoBays = { 10, 20, 40, 80, 160, 320 };

        static int s_CargoGrade = (int)CargoGrade.Standard, s_CargoRoom, s_CargoRoomStep, s_CargoDoor, s_CargoBay, s_CargoHub;
        static bool s_CargoRemote;

        /// <summary>Adds the air cargo tools and their options to <paramref name="group"/>.</summary>
        static void AirportCargoTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a shed for the airport's freight. Short text: keep the translation short too
            add(CargoShedTool(), group, 48, Translations.Mark("Airport: draw a cargo shed"), IconKind.Warehouse, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: adds a cold room, a vault or another special room to a cargo shed. Short text: keep the translation short too
            add(CargoRoomTool(), group, 48, Translations.Mark("Airport: rooms in a cargo shed"), IconKind.Snow, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: puts tall racks for containers into a cargo shed. Short text: keep the translation short too
            add(CargoHighBayTool(), group, 48, Translations.Mark("Airport: high-bay store in a cargo shed"), IconKind.Layers, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: puts doors where lorries load at the back of a cargo shed. Short text: keep the translation short too
            add(CargoDocksTool(), group, 48, Translations.Mark("Airport: truck docks"), IconKind.Freight, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the yard where lorries wait at the cargo sheds. Short text: keep the translation short too
            add(CargoYardTool(), group, 48, Translations.Mark("Airport: lorry yard"), IconKind.SurfaceParking, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the hall where a parcel company sorts parcels. Short text: keep the translation short too
            add(CargoPlacedTool("sort", AirportPartKind.SortHub), group, 48, Translations.Mark("Airport: parcel sort hub"), IconKind.Package, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the building where air mail is sorted. Short text: keep the translation short too
            add(CargoPlacedTool("mail", AirportPartKind.MailCentre), group, 48, Translations.Mark("Airport: mail centre"), IconKind.Warehouse, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a stand for cargo planes only. Short text: keep the translation short too
            add(CargoStandTool(), group, 48, Translations.Mark("Airport: freighter stand"), IconKind.Arrivals, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: takes a cargo shed, truck docks, a freighter stand and so on away. Short text: keep the translation short too
            add(CargoRemoveTool(), group, 48, Translations.Mark("Airport: remove a cargo part"), IconKind.Remove, feature);

            // The grades (450 to 452) and the rooms (453 to 457), one picture each.
            // TRANSLATORS: The mouse-over of an option of the cargo shed tool: how the shed is worked.
            CargoGradeOption(group, 450, CargoGrade.Manual, Translations.Mark("Manual shed: forklifts and floor space, the least cargo a day"));
            // TRANSLATORS: The mouse-over of an option of the cargo shed tool: how the shed is worked.
            CargoGradeOption(group, 451, CargoGrade.Standard, Translations.Mark("Standard shed: racks and roller beds"));
            // TRANSLATORS: The mouse-over of an option of the cargo shed tool: how the shed is worked.
            CargoGradeOption(group, 452, CargoGrade.Automated, Translations.Mark("Automated shed: machines store and fetch, the most cargo a day"));
            // TRANSLATORS: The mouse-over of an option of the tool that adds rooms to an airport's cargo shed.
            CargoRoomOption(group, 453, 0, Translations.Mark("Cold room: fresh goods and medicines"));
            // TRANSLATORS: The mouse-over of an option of the tool that adds rooms to an airport's cargo shed.
            CargoRoomOption(group, 454, 1, Translations.Mark("Dangerous goods room"));
            // TRANSLATORS: The mouse-over of an option of the tool that adds rooms to an airport's cargo shed.
            CargoRoomOption(group, 455, 2, Translations.Mark("Animal centre: live animals"));
            // TRANSLATORS: The mouse-over of an option of the tool that adds rooms to an airport's cargo shed.
            CargoRoomOption(group, 456, 3, Translations.Mark("Vault: valuables"));
            // TRANSLATORS: The mouse-over of an option of the tool that adds rooms to an airport's cargo shed.
            CargoRoomOption(group, 457, 4, Translations.Mark("Bonded zone: goods waiting for customs"));

            // TRANSLATORS: The mouse-over of an option of the tool that adds rooms to an airport's cargo shed; a click takes the next value.
            CargoStepOption(group, 458, "room", "room-size", Translations.Mark("The floor a click adds to the room, or takes off it: click for the next"), IconKind.Plus,
                () => (s_CargoRoomSteps[s_CargoRoomStep] > 0 ? "+" : "−") + DisplayUnits.Area(Math.Abs(s_CargoRoomSteps[s_CargoRoomStep])),
                () => s_CargoRoomStep = (s_CargoRoomStep + 1) % s_CargoRoomSteps.Length);
            // TRANSLATORS: The mouse-over of an option of the tool that puts truck docks at an airport's cargo shed; a click takes the next value. [ and ] are keys.
            CargoStepOption(group, 459, "docks", "doors", Translations.Mark("The doors of the row of truck docks: click for the next, or [ and ]"), IconKind.Freight,
                // TRANSLATORS: Beside a lorry in the truck docks' option: as many doors as the shed's floor needs. Short text: keep the translation short too
                () => s_CargoDoors[s_CargoDoor] == 0 ? Translations.T("as needed") : DisplayUnits.Number(s_CargoDoors[s_CargoDoor]), () => s_CargoDoor = (s_CargoDoor + 1) % s_CargoDoors.Length,
                AirCargoGlyphs.Of(AirportPartKind.TruckDocks));
            // TRANSLATORS: The mouse-over of an option of the tool that places an airport's lorry yard; a click takes the next value. [ and ] are keys.
            CargoStepOption(group, 460, "yard", "bays", Translations.Mark("The bays of the lorry yard: click for the next, or [ and ]"), IconKind.SurfaceParking,
                () => DisplayUnits.Number(s_CargoBays[s_CargoBay]), () => s_CargoBay = (s_CargoBay + 1) % s_CargoBays.Length, AirCargoGlyphs.Of(AirportPartKind.LorryYard));
            // TRANSLATORS: The mouse-over of an option of the tool that places a parcel sort hub at an airport; a click takes the next value. [ and ] are keys.
            CargoStepOption(group, 461, "sort", "hub-size", Translations.Mark("The size of the sort hub, by the parcels it sorts in an hour: click for the next, or [ and ]"), IconKind.Package,
                () => DisplayUnits.Number(AerodromeRules.Current.Cargo.HubParcels(s_CargoHub)), () => s_CargoHub = (s_CargoHub + 1) % 3, AirCargoGlyphs.Of(AirportPartKind.SortHub));
            // TRANSLATORS: The mouse-over of an option of the tool that places a stand for cargo planes; a click takes the other value.
            CargoStepOption(group, 461, "stand", "stand-kind", Translations.Mark("The freighter stand placed: at a cargo shed, or out on the apron; click for the other"), IconKind.Arrivals,
                () => StandName(s_CargoRemote ? StandKind.Remote : StandKind.Contact), () => s_CargoRemote = !s_CargoRemote, AirCargoGlyphs.FreighterStand);

            CargoPrices();
            CargoGlyphs();
        }

        // ---------------------------------------------------------------- the options

        /// <summary>Whether the tool of an option is in hand; the tool is looked up once.</summary>
        static Func<bool> InHand(string id)
        {
            HudTool tool = null;
            foreach (HudTool t in HudRegistry.Tools)
            {
                if (t.Id == CargoPrefix + id) tool = t;
            }

            return () => tool != null && tool.IsActive();
        }

        static void CargoGradeOption(string group, int order, CargoGrade grade, [Localised] string name) => HudRegistry.Register(new HudMenuOption
        {
            Id = CargoPrefix + "option.grade-" + (int)grade, Group = group, Row = "cargo-grade", Order = order, Name = name, Icon = IconKind.Warehouse, LucideIcon = AirCargoGlyphs.Of(grade),
            Shown = InHand("shed"), IsSelected = () => s_CargoGrade == (int)grade, Select = () => s_CargoGrade = (int)grade,
            Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(new AirportPart { Kind = AirportPartKind.CargoShed, Value = (int)grade })),
        });

        static void CargoRoomOption(string group, int order, int index, [Localised] string name) => HudRegistry.Register(new HudMenuOption
        {
            Id = CargoPrefix + "option.room-" + (index + 1), Group = group, Row = "cargo-rooms", Order = order, Name = name, Icon = IconKind.Box, LucideIcon = AirCargoGlyphs.Of(s_CargoRooms[index]),
            Shown = InHand("room"), IsSelected = () => s_CargoRoom == index, Select = () => s_CargoRoom = index,
            Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(new AirportPart { Kind = s_CargoRooms[index], Count = Math.Max(0, s_CargoRoomSteps[s_CargoRoomStep]) })),
        });

        static void CargoStepOption(string group, int order, string tool, string id, [Localised] string name, IconKind icon, Func<string> value, Action select, string glyph = null) => HudRegistry.Register(new HudMenuOption
        {
            Id = CargoPrefix + "option." + id, Group = group, Row = "cargo-" + id, Order = order, Name = name, Icon = icon, LucideIcon = glyph, Shown = InHand(tool), Value = value, Select = select,
        });

        /// <summary>The cargo area's own glyphs on its tools and on the options that step through sizes.</summary>
        static void CargoGlyphs()
        {
            foreach (HudTool tool in HudRegistry.Tools)
            {
                string glyph = tool.Id switch
                {
                    CargoPrefix + "shed" => AirCargoGlyphs.Shed,
                    CargoPrefix + "room" => AirCargoGlyphs.Of(AirportPartKind.ColdRoom),
                    CargoPrefix + "highbay" => AirCargoGlyphs.Of(AirportPartKind.HighBay),
                    CargoPrefix + "docks" => AirCargoGlyphs.Of(AirportPartKind.TruckDocks),
                    CargoPrefix + "yard" => AirCargoGlyphs.Of(AirportPartKind.LorryYard),
                    CargoPrefix + "sort" => AirCargoGlyphs.Of(AirportPartKind.SortHub),
                    CargoPrefix + "mail" => AirCargoGlyphs.Of(AirportPartKind.MailCentre),
                    CargoPrefix + "stand" => AirCargoGlyphs.FreighterStand,
                    _ => null,
                };
                if (glyph != null) tool.LucideIcon = tool.Picture = glyph;
            }
        }

        static void CargoPrices()
        {
            foreach (HudTool tool in HudRegistry.Tools)
            {
                switch (tool.Id)
                {
                    case CargoPrefix + "sort": tool.Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(new AirportPart { Kind = AirportPartKind.SortHub, Value = s_CargoHub })); break;
                    case CargoPrefix + "mail": tool.Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(new AirportPart { Kind = AirportPartKind.MailCentre })); break;
                    case CargoPrefix + "yard": tool.Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(new AirportPart { Kind = AirportPartKind.LorryYard, Count = s_CargoBays[s_CargoBay] })); break;
                    case CargoPrefix + "stand": tool.Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(AirportCargoPlacing.FreighterStand(s_StandLetter, s_CargoRemote, 0f, 0f, 0f))); break;
                }
            }
        }

        // ---------------------------------------------------------------- the tools

        /// <summary>
        /// A tool whose part <see cref="AirportCargoPlacing"/> works out for the airport the first point is
        /// for, drawn from the first hover. <paramref name="make"/> may give nothing: <paramref name="nowhere"/> says why.
        /// </summary>
        static PathToolSpec CargoTool(string id, [Localised] string instructions, int minPoints, int maxPoints, Func<Core.Air.Airport, IReadOnlyList<float3>, AirportPart> make,
            [Localised] string nowhere = null, Action<int> resize = null)
        {
            // The airport's ground, with a margin: docks and yards stand outside it, behind sheds that may be deep.
            AirportPart Part(EntityManager em, IReadOnlyList<float3> points, out Core.Air.Airport a, out string why)
            {
                a = AirportFor(em, points, 0f, out why);
                AirportPart part = a == null ? null : make(a, points);
                if (a != null && part == null) why = nowhere;
                return part;
            }

            return new PathToolSpec
            {
                Id = CargoPrefix + id,
                MinPoints = minPoints,
                MaxPoints = maxPoints,
                HalfWidth = 1f,
                OverlayHalfWidth = 0.6f,
                Instructions = instructions,
                ResizeRing = resize,
                Check = (em, points, _) =>
                {
                    AirportPart part = Part(em, points, out Core.Air.Airport a, out string why);
                    if (part == null) return (why, null);
                    (string error, string info) = CheckAndQuote(em, a, part);
                    return error != null ? (error, null) : (null, info + AirCargoText.FromThenOn(a.Plan, part));
                },
                Overlay = (em, points) =>
                {
                    AirportPart part = Part(em, points, out Core.Air.Airport _, out string _);
                    if (part == null) return null;
                    var segments = new List<(float2 a, float2 b)>();
                    foreach (PlacingLine l in AirportPlacing.PlotLines(part)) segments.Add((new float2(l.X0, l.Z0), new float2(l.X1, l.Z1)));
                    return segments;
                },
                Make = (points, _) =>
                {
                    World world = World.DefaultGameObjectInjectionWorld;
                    if (world == null) return null;
                    AirportPart part = Part(world.EntityManager, points, out Core.Air.Airport a, out string _);
                    return part == null ? null : new AddAirportPartCommand(a.Number, part, Editor, s_LevelGround);
                },
                Result = PartResult,
            };
        }

        static PathToolSpec CargoShedTool() => CargoTool("shed",
            // TRANSLATORS: How to use an airport tool, shown while it is picked. It draws a cargo shed; bays are the squares it is made of.
            Translations.Mark("Click the two ends of its front, on the edge of an apron, then how deep it is: it goes in whole bays. The submenu, or [ and ], sets how it is worked."),
            3, 3, (a, points) => AirportCargoPlacing.Draw(a.WholeLayout, new AirportPart { Kind = AirportPartKind.CargoShed, Value = s_CargoGrade }, Flat(points)),
            null, step => s_CargoGrade = math.clamp(s_CargoGrade + step, 0, 2));

        static PathToolSpec CargoPlacedTool(string id, AirportPartKind kind) => CargoTool(id,
            // TRANSLATORS: How to use an airport tool, shown while it is picked. It places a parcel sort hub or a mail centre.
            Translations.Mark("Click where it goes, its front on the edge of an apron, then the way it faces."),
            1, 2, (a, points) => AirportCargoPlacing.Place(a.WholeLayout, new AirportPart { Kind = kind, Value = kind == AirportPartKind.SortHub ? s_CargoHub : 0 }, Flat(points)),
            null, kind == AirportPartKind.SortHub ? step => s_CargoHub = math.clamp(s_CargoHub + step, 0, 2) : (Action<int>)null);

        static PathToolSpec CargoDocksTool() => CargoTool("docks",
            // TRANSLATORS: How to use an airport tool, shown while it is picked. It puts doors for lorries at a cargo building.
            Translations.Mark("Click behind a cargo shed, sort hub or mail centre: the docks go against its back wall. They need a road near them."),
            1, 1, (a, points) => AirportCargoPlacing.Docks(a.Plan, points[0].x, points[0].z, s_CargoDoors[s_CargoDoor]),
            // TRANSLATORS: A refusal of the airport tool: truck docks need a cargo building with free wall behind it.
            Translations.Mark("Truck docks go to the back of a cargo building with room left there."), step => s_CargoDoor = math.clamp(s_CargoDoor + step, 0, s_CargoDoors.Length - 1));

        static PathToolSpec CargoYardTool() => CargoTool("yard",
            // TRANSLATORS: How to use an airport tool, shown while it is picked. It places the yard where lorries wait.
            Translations.Mark("Click near the truck docks, outside the airport's fence and beside a road, then the way it faces."),
            1, 2, (a, points) => AirportCargoPlacing.Yard(a.WholeLayout, s_CargoBays[s_CargoBay], Flat(points)),
            null, step => s_CargoBay = math.clamp(s_CargoBay + step, 0, s_CargoBays.Length - 1));

        static PathToolSpec CargoHighBayTool() => CargoTool("highbay",
            // TRANSLATORS: How to use an airport tool, shown while it is picked. It puts tall racks for containers into a cargo shed; bays are the squares the shed is made of.
            Translations.Mark("Click two bays in a cargo shed: tall racks fill the floor from one to the other."),
            2, 2, (a, points) => AirportCargoPlacing.HighBay(a.Plan, Flat(points)),
            // TRANSLATORS: A refusal of the airport tool: tall racks for containers only fit inside a cargo shed.
            Translations.Mark("A high-bay store has to be inside a cargo shed."));

        static PathToolSpec CargoStandTool() => CargoTool("stand",
            // TRANSLATORS: How to use an airport tool, shown while it is picked. It places a stand for cargo planes.
            Translations.Mark("Click the middle of the stand, then the way the plane's nose points. The submenu sets its kind and code letter; no passengers use it."),
            2, 2, (a, points) =>
            {
                float2 d = points[points.Count - 1].xz - points[0].xz;
                float heading = math.lengthsq(d) > 1f ? math.degrees(math.atan2(d.x, d.y)) : AirportPlacing.FacingRunway(a.WholeLayout, points[0].x, points[0].z) + 180f;
                return AirportCargoPlacing.FreighterStand(s_StandLetter, s_CargoRemote, points[0].x, points[0].z, heading);
            });

        // ---------------------------------------------------------------- rooms, and taking away

        /// <summary>The airport of parts at a point and the first cargo part there that <paramref name="which"/> accepts, the last placed first.</summary>
        static AirportPart CargoPartAt(EntityManager em, float3 at, Func<AirportPart, bool> which, out Core.Air.Airport a)
        {
            a = AirportPlacing.AirportFor(AirportEditor.Book(em), at.x, at.z, 0f, out bool _);
            if (a?.Plan == null) return null;
            for (int i = a.Plan.Parts.Count - 1; i >= 0; i--)
            {
                AirportPart p = a.Plan.Parts[i];
                if (!which(p)) continue;
                (float w, float d) = p.Kind == AirportPartKind.Stand ? AirportPartCatalog.StandSize(p) : AirportPartCatalog.Size(p);
                (float across, float ahead) = AirportTerminals.Local(p, (at.x, at.z));
                if (math.abs(across) <= w * 0.5f && math.abs(ahead) <= d * 0.5f) return p;
            }

            return null;
        }

        static PathToolSpec CargoRoomTool()
        {
            PathToolSpec spec = PickSpec(CargoPrefix + "room",
                // TRANSLATORS: How to use an airport tool, shown while it is picked. It adds a cold room, a vault and so on to a cargo shed.
                Translations.Mark("Click in a cargo shed to add floor to the room the submenu shows; the submenu also sets how much."),
                (em, at) =>
                {
                    AirportPart shed = CargoPartAt(em, at, p => p.Kind == AirportPartKind.CargoShed, out Core.Air.Airport a);
                    if (shed == null) return (null, null);
                    AirportPartKind kind = s_CargoRooms[s_CargoRoom];
                    int have = AirportCargoPlacing.RoomM2(a.Plan, shed, kind), step = s_CargoRoomSteps[s_CargoRoomStep], want = Math.Max(0, have + step);
                    // TRANSLATORS: On the card by the cursor of the tool that adds rooms to an airport's cargo shed: the room and the floor it will have. {0} is its name (as "cold room"), {1} an area
                    string what = Translations.T("{0}: {1}", AirCargoText.Room(kind), DisplayUnits.Area(want));
                    if (want == have) return (what, null);
                    if (want > have)
                    {
                        var more = new AirportPart { Kind = kind, Count = want - have, HeadingDeg = shed.HeadingDeg };
                        more.Points.Add(shed.At);
                        long cents = AirportPartCatalog.PriceCents(more);
                        what += "\n" + Money(cents);
                        string reason = AirportEditor.CheckPart(em, a, more, Editor) ?? (Editor || CityAffords(cents) ? null : Translations.Mark("The city cannot afford it."));
                        if (reason != null) return (what + "\n" + Translations.T(reason), null);
                    }

                    return (what, new SetAirportCargoRoomCommand(a.Number, shed.Id, kind, want));
                },
                // TRANSLATORS: "Built." is shown after a room is added to an airport's cargo shed, followed by its price.
                c => c is SetAirportCargoRoomCommand s && (s.Done || s.Reason != null) ? s.Reason != null ? Translations.T(s.Reason) : Translations.T("Built.") + Cost(s.CostCents) : null);
            return spec;
        }

        static PathToolSpec CargoRemoveTool() => PickSpec(CargoPrefix + "remove",
            // TRANSLATORS: How to use an airport tool, shown while it is picked.
            Translations.Mark("Click a cargo shed, truck docks, a lorry yard, a high-bay store or a freighter stand to take it away. Nothing is paid back."),
            (em, at) =>
            {
                AirportPart part = CargoPartAt(em, at, p => p.Kind == AirportPartKind.HighBay, out Core.Air.Airport a) ??
                                   CargoPartAt(em, at, p => AirportCargo.HasFootprint(p.Kind) || AirportCargo.IsFreighterStand(p), out a);
                if (part == null) return (null, null);
                // TRANSLATORS: On the card by the cursor of the tool that takes cargo parts of an airport away. {0} is the part's name (as "cargo shed")
                string what = Translations.T("Remove: {0}", AirCargoText.Part(part));
                int with = AirportCargoPlacing.HangingOn(a.Plan, part).Count;
                // TRANSLATORS: Under the name of an airport's cargo building about to be taken away. {0} is how many of its rooms, racks and rows of truck docks go too
                if (with > 0) what += "\n" + Translations.N(with, "with {0} room, rack or row of docks", "with {0} rooms, racks and rows of docks");
                return (what, new RemoveAirportPartCommand(a.Number, part.Id));
            },
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is RemoveAirportPartCommand r && (r.Removed || r.Reason != null) ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Removed.") : null);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAirportCargoTools()
        {
            s_CargoGrade = (int)CargoGrade.Standard;
            s_CargoRoom = s_CargoRoomStep = s_CargoDoor = s_CargoBay = s_CargoHub = 0;
            s_CargoRemote = false;
        }
    }
}
