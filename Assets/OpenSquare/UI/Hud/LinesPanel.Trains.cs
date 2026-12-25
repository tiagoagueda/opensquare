using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A train line's own settings in the lines panel: how many units of its
    /// train run coupled as one (#933, <see cref="TransitVehicleCatalog.WithUnits"/>),
    /// refused before the click where a station's platform is too short, the
    /// longest train its platforms take and the stop that sets it (#1392), and
    /// the top speed its trains keep to (#1002, <see cref="SetLineTopSpeedCommand"/>).
    /// </summary>
    public sealed partial class LinesPanel
    {
        void BuildTrain(int number, LineInfo info, long? today)
        {
            if (TrainRoutes.KindOf(info.Type.Mode) == null) return;
            var row = Ui.Box("os-row", "os-lines-section");
            int most = TransitVehicleCatalog.MaxUnits(info.Type);
            // The units front to back (#933): of one model, or of different models whose couplers match.
            List<TransitVehicleType> inTrain = TransitVehicleCatalog.UnitsIn(info.Type);
            List<TransitVehicleType> others = TransitVehicleCatalog.CouplesWith(info.Type, otherPowerToo: true);
            if (most > 1 || others.Count > 0)
            {
                int units = inTrain.Count;
                TransitVehicleType fewer = units > 1 ? TransitVehicleCatalog.Formation(inTrain.GetRange(0, units - 1), info.Type) : null;
                TransitVehicleType more = most > 1 ? TransitVehicleCatalog.Formation(With(inTrain, inTrain[units - 1]), info.Type) : null;
                Button less = Ui.IconButton(IconKind.Minus, "One unit fewer in each train", () => SetUnits(number, fewer));
                less.SetEnabled(fewer != null);
                row.Add(less);
                var stat = Ui.Box("os-row", "os-lines-stat");
                stat.Add(new Icon(IconKind.Join).Classes("os-lead-sm"));
                stat.Add(Ui.Raw("×" + units.ToString(Translations.Culture), "os-stat-value"));
                // TRANSLATORS: Tooltip in the line panel. {0} is the number of units (cars or sets) coupled into one train, {1} the most that may be coupled, {2} the length of the train with its unit.
                stat.tooltip = Translations.T("Units coupled in each train: {0} of at most {1}, {2} long", units, most, DisplayUnits.Length(info.Type.LengthMetres));
                if (info.Type.UnitIds != null)
                {
                    // TRANSLATORS: Second line of the tooltip above, for a train of units of different models. {0} is their names, front to back, joined by " + ".
                    stat.tooltip += "\n" + Translations.T("Front to back: {0}", string.Join(" + ", inTrain.ConvertAll(u => Translations.T(u.Name))));
                }

                row.Add(stat);
                Button plus = Ui.IconButton(IconKind.Plus, "One unit more in each train, coupled to the others", () => SetUnits(number, more));
                string refused = more == null ? null : UnitsRefused(more, info, today);
                plus.SetEnabled(more != null && refused == null);
                if (refused != null) plus.tooltip = refused;
                row.Add(plus);

                // A unit of another model whose coupler matches, coupled behind (#933): one button each, its name on mouse-over.
                foreach (TransitVehicleType other in others)
                {
                    List<TransitVehicleType> longer = With(inTrain, other);
                    TransitVehicleType mixed = TransitVehicleCatalog.Formation(longer, info.Type);
                    if (mixed == null)
                    {
                        // Only their power systems keep them apart (#1573): greyed, saying so.
                        if (TransitVehicleCatalog.MixRefusal(longer) != TransitVehicleCatalog.NoSharedPower) continue;
                        Button apart = Ui.IconButton(IconKind.Join, "Couple a unit of another model behind", () => { });
                        apart.tooltip = Translations.T(other.Name) + "\n" + Translations.T(TransitVehicleCatalog.NoSharedPower);
                        apart.SetEnabled(false);
                        row.Add(apart);
                        continue;
                    }

                    TransitVehicleType chosen = mixed;
                    Button couple = Ui.IconButton(IconKind.Join, "Couple a unit of another model behind", () => SetUnits(number, chosen));
                    string why = UnitsRefused(mixed, info, today);
                    // TRANSLATORS: Tooltip of a button in the line panel. {0} is the name of a train model whose coupler matches the line's train; a unit of it is coupled behind.
                    couple.tooltip = why ?? Translations.T("Couple a unit of {0} behind", Translations.T(other.Name));
                    couple.SetEnabled(why == null);
                    row.Add(couple);
                }
            }

            // The longest train the line takes, and the stop whose platform sets it (#1346, #1392): a ruler, the length, the rest on mouse-over.
            if (info.Limit.IsLimited)
            {
                var limit = Ui.Box("os-row", "os-lines-stat");
                limit.Add(new Icon(IconKind.Ruler).Classes("os-lead-sm"));
                limit.Add(Ui.Raw(DisplayUnits.Length(info.Limit.Metres), "os-stat-value"));
                limit.EnableInClassList("os-lines-warn", !info.Limit.Takes(info.Type.LengthMetres));
                limit.tooltip = info.Limit.Platform != 0
                    // TRANSLATORS: Tooltip in the line panel. {0} is the length of the longest train the line can run, with its unit; {1} the number of the stop on the line whose drawn platform sets it.
                    ? Translations.T("Trains up to {0} long: the platform at stop {1} sets it", DisplayUnits.Length(info.Limit.Metres), info.Limit.Call + 1)
                    // TRANSLATORS: Tooltip in the line panel. {0} is the length of the longest train the line can run, with its unit; {1} the number of the stop on the line whose station's platform sets it.
                    : Translations.T("Trains up to {0} long: the station at stop {1} sets it", DisplayUnits.Length(info.Limit.Metres), info.Limit.Call + 1);
                row.Add(limit);
            }

            // The line's top speed (#1002): below the trains' own.
            float ceiling = info.Type.MaxSpeedKmh;
            foreach ((string type, int _) in info.Mix)
            {
                TransitVehicleType other = TransitVehicleCatalog.Type(type);
                if (other != null && other.MaxSpeedKmh > ceiling) ceiling = other.MaxSpeedKmh;
            }

            int top = info.Line.TopSpeedKmh;
            // In steps of the player's units: 10 km/h, or 5 mph (#1002).
            UnitSystem shownIn = DisplayUnits.System;
            float slower = RailSpeedLimits.Slower(ceiling, top, RailSpeedLimits.MaxTopSpeedKmh, shownIn);
            float faster = RailSpeedLimits.Faster(ceiling, top, RailSpeedLimits.MaxTopSpeedKmh, shownIn);
            Button down = Ui.IconButton(IconKind.Minus, "A lower top speed for the line's trains", () => CommandQueue.Enqueue(SetLineTopSpeedCommand.InUnits(number, slower, shownIn)));
            down.SetEnabled(slower > 0f && (top == 0 || slower < top - 0.5f));
            row.Add(down);
            var speed = Ui.Box("os-row", "os-lines-stat");
            speed.Add(new Icon("gauge").Classes("os-lead-sm"));
            speed.Add(Ui.Raw(DisplayUnits.Speed(top > 0 ? top : ceiling), "os-stat-value"));
            speed.EnableInClassList("os-lines-warn", top > 0);
            speed.tooltip = top > 0
                // TRANSLATORS: Line panel note. {0} is the speed the trains keep to now and {1} the speed they could reach, both with their unit.
                ? Translations.T("The line's trains keep to {0}; they could run at {1}", DisplayUnits.Speed(top), DisplayUnits.Speed(ceiling))
                // TRANSLATORS: Line panel note. {0} is a speed with its unit: the top speed of the line's trains.
                : Translations.T("The line's trains run as fast as they and the track allow: {0} at most", DisplayUnits.Speed(ceiling));
            row.Add(speed);
            Button up = Ui.IconButton(IconKind.Plus, "A higher top speed for the line's trains", () => CommandQueue.Enqueue(SetLineTopSpeedCommand.InUnits(number, faster, shownIn)));
            up.SetEnabled(top > 0);
            row.Add(up);
            m_Detail.Add(row);
        }

        /// <summary>The units with one more behind.</summary>
        static List<TransitVehicleType> With(List<TransitVehicleType> units, TransitVehicleType behind)
        {
            var longer = new List<TransitVehicleType>(units) { behind };
            return longer;
        }

        /// <summary>Runs the line's trains as <paramref name="type"/>: its units coupled, through the line's vehicle.</summary>
        static void SetUnits(int number, TransitVehicleType type)
        {
            if (type != null) CommandQueue.Enqueue(new SetBusLineServiceCommand(number, vehicleType: type.Id));
        }

        /// <summary>Why the line cannot run <paramref name="coupled"/>, before the click: a station whose platform is too short, or not on sale; null when it can.</summary>
        static string UnitsRefused(TransitVehicleType coupled, LineInfo info, long? today)
        {
            // Every platform of the line (#1392): the longest train it takes, and the stop that sets it.
            if (info.Limit.IsLimited && !info.Limit.Takes(coupled.LengthMetres))
            {
                // TRANSLATORS: Line panel warning. {0} is the length of the coupled train, {1} the number of a stop on the line, {2} the length of the longest train its platforms take; both lengths with their unit.
                return Translations.T("The trains would be {0} long; at stop {1} the platforms take {2}.",
                    DisplayUnits.Length(coupled.LengthMetres), info.Limit.Call + 1, DisplayUnits.Length(info.Limit.Metres));
            }

            int at = RailStations.FirstTooShort(info.Stations, coupled);
            if (at >= 0)
            {
                // TRANSLATORS: Line panel warning. {0} is the length of the coupled train, {1} the number of a stop on the line, {2} the length of its platform; both lengths with their unit.
                return Translations.T("The trains would be {0} long; the platform at stop {1} is {2}.",
                    DisplayUnits.Length(coupled.LengthMetres), at + 1, DisplayUnits.Length(info.Stations[at].PlatformMetres));
            }

            return today.HasValue && !TransitVehicleCatalog.Offered(coupled, today.Value)
                // TRANSLATORS: Line panel warning. {0} is the name of a train type that is not yet available at the game date.
                ? Translations.T("{0} is not on sale yet.", Translations.T(coupled.Name))
                : null;
        }
    }
}
