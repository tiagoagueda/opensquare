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
    /// refused before the click where a station's platform is too short, and
    /// the top speed its trains keep to (#1002, <see cref="SetLineTopSpeedCommand"/>).
    /// </summary>
    public sealed partial class LinesPanel
    {
        void BuildTrain(int number, LineInfo info, long? today)
        {
            if (TrainRoutes.KindOf(info.Type.Mode) == null) return;
            var row = Ui.Box("os-row", "os-lines-section");
            int most = TransitVehicleCatalog.MaxUnits(info.Type);
            if (most > 1)
            {
                int units = TransitVehicleCatalog.UnitsOf(info.Type);
                TransitVehicleType fewer = TransitVehicleCatalog.WithUnits(info.Type, units - 1);
                TransitVehicleType more = TransitVehicleCatalog.WithUnits(info.Type, units + 1);
                Button less = Ui.IconButton(IconKind.Minus, "One unit fewer in each train", () => SetUnits(number, fewer));
                less.SetEnabled(fewer != null);
                row.Add(less);
                var stat = Ui.Box("os-row", "os-lines-stat");
                stat.Add(new Icon(IconKind.Join).Classes("os-lead-sm"));
                stat.Add(Ui.Raw("×" + units.ToString(Translations.Culture), "os-stat-value"));
                // TRANSLATORS: Tooltip in the line panel. {0} is the number of units (cars or sets) coupled into one train, {1} the most that may be coupled, {2} the length of the train with its unit.
                stat.tooltip = Translations.T("Units coupled in each train: {0} of at most {1}, {2} long", units, most, DisplayUnits.Length(info.Type.LengthMetres));
                row.Add(stat);
                Button plus = Ui.IconButton(IconKind.Plus, "One unit more in each train, coupled to the others", () => SetUnits(number, more));
                string refused = more == null ? null : UnitsRefused(more, info, today);
                plus.SetEnabled(more != null && refused == null);
                if (refused != null) plus.tooltip = refused;
                row.Add(plus);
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

        /// <summary>Runs the line's trains as <paramref name="type"/>: its units coupled, through the line's vehicle.</summary>
        static void SetUnits(int number, TransitVehicleType type)
        {
            if (type != null) CommandQueue.Enqueue(new SetBusLineServiceCommand(number, vehicleType: type.Id));
        }

        /// <summary>Why the line cannot run <paramref name="coupled"/>, before the click: a station whose platform is too short, or not on sale; null when it can.</summary>
        static string UnitsRefused(TransitVehicleType coupled, LineInfo info, long? today)
        {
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
