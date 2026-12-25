using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What an airport of parts tells its flights of freighters (issue #1421):
    /// which stands are theirs (<see cref="AirportCargo.StandTakes"/>, decision
    /// T13), which freighters come and how many. Called at the end of
    /// <see cref="Airport.ToAirfield"/>.
    /// </summary>
    public sealed partial class Airport
    {
        void FillFreighters(Airfield f, AirportLayout layout)
        {
            AirportPlan plan = Plan;
            AerodromeRules r = AerodromeRules.Current;
            bool own = plan.Cargo.FreighterStandOpened, any = false;
            CodeLetter letter = CodeLetter.A;
            for (int i = 0; i < f.Stands.Count; i++)
            {
                Stand s = f.Stands[i];
                AirportPart part = plan.Find(s.Id);
                bool passengers = AirportCargo.StandTakes(plan, part, false), freighters = AirportCargo.StandTakes(plan, part, true);
                s.Use = !passengers ? StandUse.Freighters : freighters ? StandUse.Any : StandUse.Passengers;
                f.Stands[i] = s;
                if (s.Use != StandUse.Freighters || !AirportCargo.StandWorks(this, part)) continue;
                any = true;
                if (part.Letter > letter) letter = part.Letter;
            }

            if (!any && !own) return;   // freighters come among the other planes, as they always did

            // A freighter must fit a freighter stand, not the passengers' (T13); the runway, the fire cover and the fuel ask of it what they ask of every plane.
            long day = Today;
            AirportPart runway = plan.First(AirportPartKind.Runway);
            int fire = AirportReview.Fire(layout, day).Category;
            Func<AircraftType, bool> others = f.Admits;
            f.Admits = t => t.Design.Freighter
                ? (any && AirportReview.Admits(layout, runway, letter, fire, t.Design) && AirportFuel.Admits(plan, t.Design, day)) || (!own && others(t))
                : others(t);
            if (f.AdmitsOn != null)
            {
                var laid = new List<LaidRunway>();
                foreach (LaidRunway l in layout.Runways)
                {
                    if (l.Primary || l.Open) laid.Add(l);
                }

                // Of a freighter a runway asks what the runway itself takes. Which stands there are is Admits' to say: a freighter on its way
                // when the last one that fits it closes, or when the first freighter stand opens (T13), must still land.
                Func<AircraftType, int, bool> othersOn = f.AdmitsOn;
                f.AdmitsOn = (t, i) => t.Design.Freighter
                    ? i >= 0 && i < laid.Count && AirportReview.AdmitsOn(laid[i].Part ?? runway, laid[i].Geometry, CodeLetter.F, fire, t.Design)
                    : othersOn(t, i);
            }

            AirLift lift = AirportCargo.LiftOf(this, r);
            int wave = 2 * AirportIntegrator.WaveLandings(this, r);
            f.NightWavePerHour = wave / (double)AirportIntegrator.WaveHours;
            f.FreighterMovementsPerHour = Math.Max(0, lift.FreighterMovementsPerDay - wave) / Math.Max(1, r.Cargo.AirsideHours);
            f.FreighterKgPerDay = lift.FreighterKgPerDay;
        }
    }
}
