using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Simulation.Sky;
using Unity.Entities;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// The drought monitor in the game (issue #351, <see cref="Drought"/>):
    /// each calendar hour the weather's rain goes into the game's drought
    /// (<see cref="DroughtSession.Current"/>), which at each new day weighs
    /// it against the climate's normal and declares the level; the changes
    /// are posted as notices (the drought's warning). The dry spell itself
    /// is set off by the disasters' scheduler (<see cref="DroughtDisaster"/>)
    /// and read by the weather through <see cref="SkySession.Settings"/>.
    /// Main thread; cheap (one number an hour).
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(WeatherSystem))]
    [UpdateBefore(typeof(SimClockSystem))]
    public partial class DroughtSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate<WeatherNow>();
        }

        protected override void OnUpdate()
        {
            WeatherNow now = SystemAPI.GetSingleton<WeatherNow>();
            Climate climate = SkySession.Climate;
            if (climate == null) return;
            DroughtSession.AnnualRainMm = climate.AnnualPrecipitation;
            Drought drought = DroughtSession.Current;
            drought.AddHour(now.State.HourNumber, now.State.PrecipitationRate, climate);
            List<DroughtEvent> events = drought.TakeEvents();
            if (events.Count > 0)
            {
                Notify(SystemAPI.GetSingleton<SimClock>().CalendarMs, events);
            }
        }

        /// <summary>The notices of a drought's changes: what the rain fell short by and what follows.</summary>
        public static void Notify(long nowMs, List<DroughtEvent> events)
        {
            foreach (DroughtEvent e in events)
            {
                string shortRain = DisplayUnits.Permille(e.ShortPermille);
                string longRain = DisplayUnits.Permille(e.LongPermille);
                switch (e.Kind)
                {
                    case DroughtEventKind.Worse:
                        switch (e.Level)
                        {
                            case DroughtLevel.Watch:
                                // TRANSLATORS: A text in the drought system. Short text: keep the translation short too
                                NotificationFeed.Post(nowMs, NotificationArea.Environment, Importance.Notable, Translations.T("Dry spell"),
                                    // TRANSLATORS: A text in the drought system. {0} is the short rain
                                    Translations.T("Rain over the last three months has been {0} of normal. If it stays dry, rivers, reservoirs and wells will run low.", shortRain),
                                    source: DisasterIds.Drought);
                                break;
                            case DroughtLevel.Warning:
                                // TRANSLATORS: A text in the drought system. Short text: keep the translation short too
                                NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Warning, Translations.T("Drought warning"),
                                    // TRANSLATORS: A text in the drought system. {0} is the short rain
                                    Translations.T("Rain over the last three months: {0} of normal. Soils are drying, rivers falling and reservoirs drawing down. Keep water in the reservoirs while you can, and think of restricting its use.", shortRain),
                                    source: DisasterIds.Drought, alert: AlertKind.DisasterWarning);
                                break;
                            case DroughtLevel.Severe:
                                // TRANSLATORS: A text in the drought system. Short text: keep the translation short too
                                NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Critical, Translations.T("Severe drought"),
                                    // TRANSLATORS: A text in the drought system. {0} is the short rain; {1} is the long rain
                                    Translations.T("Rain: {0} of normal over three months, {1} over the year. Water restrictions apply under the automatic policy; wells and river intakes give less, and fires catch easily.", shortRain, longRain),
                                    source: DisasterIds.Drought, alert: AlertKind.DisasterWarning);
                                break;
                            case DroughtLevel.Extreme:
                                // TRANSLATORS: A text in the drought system. Short text: keep the translation short too
                                NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Critical, Translations.T("Extreme drought"),
                                    // TRANSLATORS: A text in the drought system. {0} is the short rain; {1} is the long rain
                                    Translations.T("Rain: {0} of normal over three months, {1} over the year. Severe water restrictions apply under the automatic policy; crops fail without irrigation and the fire danger is extreme.", shortRain, longRain),
                                    source: DisasterIds.Drought, alert: AlertKind.DisasterWarning);
                                break;
                        }

                        break;
                    case DroughtEventKind.Easing:
                        // TRANSLATORS: A text in the drought system. Short text: keep the translation short too
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Notable, Translations.T("Drought easing"),
                            // TRANSLATORS: A text in the drought system. {0} is the t; {1} is the short rain
                            Translations.T("Some rain has come back: now a {0}. Rain over the last three months: {1} of normal.", Translations.T(Drought.LevelName(e.Level)), shortRain),
                            source: DisasterIds.Drought);
                        break;
                    case DroughtEventKind.Over:
                        // TRANSLATORS: A text in the drought system. Short text: keep the translation short too
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Notable, Translations.T("Drought over"),
                            // TRANSLATORS: A text in the drought system. {0} is the to string; {1} is the t; {2} is a percentage
                            Translations.T("The drought is over after {0} days; at its worst it was a {1}, with {2} of the normal rain. Aquifers and reservoirs take months to fill again.",
                                e.Days.ToString(System.Globalization.CultureInfo.InvariantCulture), Translations.T(Drought.LevelName(e.Peak)), DisplayUnits.Permille(e.EpisodePermille)),
                            source: DisasterIds.Drought);
                        break;
                }
            }
        }
    }

    /// <summary>
    /// The game's drought (issue #351, <see cref="DroughtSession"/>): the dry
    /// spell under way, the rain against the normal over three months and a
    /// year, the level declared and the dry run so far. The disaster that set
    /// the spell off is saved with the disasters. A save without it (older
    /// games) starts with no drought and the rain normal.
    /// </summary>
    [SaveSection]
    public sealed class DroughtSaveSection : SaveSection
    {
        public override string Id => "disasters.drought";
        public override int Version => 1;

        /// <summary>After the weather (30).</summary>
        public override int Order => 31;

        public override void Write(SaveWriter w) => DroughtSession.Current.Write(w.Out);

        public override void Read(SaveReader r) => DroughtSession.Set(Drought.Read(r.In));

        public override void ReadMissing(SaveReader r) => DroughtSession.Reset();
    }
}
