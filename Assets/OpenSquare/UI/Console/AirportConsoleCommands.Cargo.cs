using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary><c>airport cargo</c>: what an airport's cargo handles and how full it is, a shed's rooms and grade, and docks added by number (issue #1421; docs/AVIATION.md "Air cargo").</summary>
    static partial class AirportConsoleCommands
    {
        /// <summary>The rooms by the command's own words, in the parts' order.</summary>
        static readonly (string word, AirportPartKind kind)[] s_CargoRoomWords =
        {
            ("cold", AirportPartKind.ColdRoom),
            ("dangerous", AirportPartKind.DangerousGoodsRoom),
            ("animals", AirportPartKind.AnimalCentre),
            ("vault", AirportPartKind.Vault),
            ("bonded", AirportPartKind.BondedZone),
        };

        static string Cargo(Airport a, string[] args)
        {
            if (a.IsLegacy)
            {
                // TRANSLATORS: Console output of the airport command. "airport convert" is what the player types: do not translate it
                return Translations.T("This airport has the old fixed layout: airport convert turns it into parts.");
            }

            if (args.Length < 2) return CargoStatus(a);
            switch (args[1].ToLowerInvariant())
            {
                case "room": return CargoRoom(a, args);
                case "grade": return CargoGradeOf(a, args);
                case "docks": return CargoDocks(a, args);
                default: return CargoUse();
            }
        }

        // TRANSLATORS: Console output: how a command is used. The words are what the player types: translate only "Use", "shed" and "building"
        static string CargoUse() => Translations.T("Use: airport cargo, airport cargo room <shed> cold|dangerous|animals|vault|bonded <m²>, airport cargo grade <shed> manual|standard|automated, airport cargo docks <building> [doors].");

        static bool Number(string[] args, int at, out int value)
        {
            value = 0;
            return args.Length > at && int.TryParse(args[at], NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        static string CargoRoom(Airport a, string[] args)
        {
            int which = args.Length > 3 ? System.Array.FindIndex(s_CargoRoomWords, r => r.word == args[3].ToLowerInvariant()) : -1;
            if (which < 0 || !Number(args, 2, out int id) || !Number(args, 4, out int m2) || m2 < 0 || m2 > AirportCargo.MaxRoomM2) return CargoUse();
            AirportPart shed = a.Plan.Find(id);
            if (shed == null || shed.Kind != AirportPartKind.CargoShed) return NoShed(args[2]);
            AirportPartKind kind = s_CargoRoomWords[which].kind;
            int had = AirportCargoPlacing.RoomM2(a.Plan, shed, kind);
            CommandQueue.Enqueue(new SetAirportCargoRoomCommand(a.Number, id, kind, m2));
            // TRANSLATORS: Console output of airport cargo room: asks for a change, which the airport's checks may still refuse. {0} is a shed's part number; {1} a room (as "cold room"); {2} and {3} areas
            return Translations.T("Cargo shed {0}: {1} from {2} to {3}.", id, AirCargoText.Room(kind), DisplayUnits.Area(had), DisplayUnits.Area(m2));
        }

        static string CargoGradeOf(Airport a, string[] args)
        {
            int grade = args.Length > 3 ? System.Array.IndexOf(new[] { "manual", "standard", "automated" }, args[3].ToLowerInvariant()) : -1;
            if (grade < 0 || !Number(args, 2, out int id)) return CargoUse();
            AirportPart shed = a.Plan.Find(id);
            if (shed == null || shed.Kind != AirportPartKind.CargoShed) return NoShed(args[2]);
            CommandQueue.Enqueue(new SetAirportCargoCommand(a.Number, id, (CargoGrade)grade));
            // TRANSLATORS: Console output of airport cargo grade. {0} is a shed's part number; {1} how it is worked from now on (as "automated"); {2} an amount of money
            return Translations.T("Cargo shed {0} is now {1}, for {2}.", id, AirCargoText.Grade((CargoGrade)grade), Core.Economy.MunicipalBudget.Money(AirportCargoPlacing.GradeCents(a.Plan, shed, (CargoGrade)grade)));
        }

        static string CargoDocks(Airport a, string[] args)
        {
            int doors = 0;
            if (!Number(args, 2, out int id) || (args.Length > 3 && (!Number(args, 3, out doors) || doors < 1 || doors > AirportCargo.MaxDocks))) return CargoUse();
            AirportPart building = a.Plan.Find(id);
            if (building == null || !AirportCargo.IsBuilding(building.Kind))
            {
                // TRANSLATORS: Console output of airport cargo docks: the part number given is no cargo shed, sort hub or mail centre. {0} is what the player typed
                return Translations.T("{0} is not a cargo building of this airport.", args[2]);
            }

            AirportPart docks = AirportCargoPlacing.DocksAt(a.Plan, building, 0f, doors);
            // TRANSLATORS: Console output of airport cargo docks: no wall is left for doors at the back of a cargo building.
            if (docks == null) return Translations.T("No room is left at the back of this building.");
            string reason = AirportEditor.CheckPart(Em, a, docks, Core.GameSession.IsScenarioEditor);
            if (reason != null) return Translations.T(reason);
            CommandQueue.Enqueue(new AddAirportPartCommand(a.Number, docks, Core.GameSession.IsScenarioEditor, false));
            // TRANSLATORS: Console output of airport cargo docks. {0} is the number of doors for lorries, {1} a cargo building's part number; {2} an amount of money
            return Translations.N(AirportCargo.DocksOf(docks), "Building {0} truck dock at {1}, for {2}.", "Building {0} truck docks at {1}, for {2}.", id, Core.Economy.MunicipalBudget.Money(AirportPartCatalog.PriceCents(docks)));
        }

        // TRANSLATORS: Console output of airport cargo: the part number given is not a cargo shed's. {0} is what the player typed
        static string NoShed(string word) => Translations.T("{0} is not a cargo shed of this airport.", word);

        /// <summary>The airport's cargo in lines: what holds until the first shed and freighter stand, the chain with its limit marked, the use, the goods refused, each building.</summary>
        static string CargoStatus(Airport a)
        {
            AirportCargoPanel p = AirportCargoPanel.Of(a);
            AirportCargoStatus s = p.Status;
            var sb = new StringBuilder();
            if (!s.ShedOpened) sb.Append(AirCargoText.FirstShed()).Append('\n');
            if (!s.FreighterStandsOnly) sb.Append(AirCargoText.FirstFreighterStand()).Append('\n');
            foreach (CargoBar b in p.Bars)
            {
                // TRANSLATORS: Console output of airport cargo, one of the things that limit it. {0} is its name (as "the truck docks"), {1} a mass
                sb.Append(b.Holds ? "> " : "  ").Append(Translations.T("{0}: up to {1} a day", AirCargoText.Limit(b.Limit), AirCargoText.Mass(b.KgPerDay))).Append('\n');
            }

            if (p.WaitsForShed) sb.Append(AirCargoText.WaitsForShed()).Append('\n');
            if (s.ShedOpened)
            {
                // TRANSLATORS: Console output of airport cargo, over the last days. {0} to {2} are masses
                sb.Append(Translations.T("In a day {0} came in and {1} went out; {2} waits.", AirCargoText.Mass(s.Use.In.TotalKg), AirCargoText.Mass(s.Use.Out.TotalKg), AirCargoText.Mass(s.Use.Waiting.TotalKg))).Append('\n');
                if (s.Use.ByRoadKg > 0) sb.Append(AirCargoText.ByRoad(s.Use)).Append('\n');
            }

            if (s.ShedOpened && s.Capacity.Buildings > 0)
            {
                // TRANSLATORS: Console output of airport cargo. {0} is a number of percent, {1} a mass
                sb.Append(Translations.T("{0} % of the {1} it can handle in a day", DisplayUnits.Number(s.Share * 100, "0"), AirCargoText.Mass(s.Capacity.KgPerDay))).Append('\n');
            }

            if (s.ShedOpened && s.Capacity.Buildings > 0 && s.Band != AirCargoBand.Free) sb.Append(AirCargoText.Warning(s)).Append('\n');
            foreach (CargoGoods g in p.Goods)
            {
                if (!g.Taken) sb.Append(AirCargoText.Goods(g).Replace("\n", ": ")).Append('\n');
            }

            if (p.BondedRefuses) sb.Append(AirCargoText.Border(p)).Append('\n');
            if (s.FreighterStandsOnly)
            {
                // TRANSLATORS: Console output of airport cargo: how many open stands only cargo planes use. {0} is a number
                sb.Append(Translations.N(s.FreighterStands, "{0} freighter stand", "{0} freighter stands")).Append('\n');
            }

            foreach (CargoBuildingState b in s.Buildings)
            {
                sb.Append(b.Building.Id.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(AirCargoText.Building(a, b).Replace("\n", ", "));
                if (b.Building.Kind == AirportPartKind.CargoShed) sb.Append(", ").Append(AirCargoText.Grade(AirportCargo.GradeOf(b.Building)));
                foreach ((string word, AirportPartKind kind) in s_CargoRoomWords)
                {
                    int m2 = AirportCargoPlacing.RoomM2(a.Plan, b.Building, kind);
                    if (m2 > 0) sb.Append(", ").Append(word).Append(' ').Append(DisplayUnits.Area(m2));
                }

                sb.Append('\n');
            }

            return sb.ToString().TrimEnd();
        }
    }
}
