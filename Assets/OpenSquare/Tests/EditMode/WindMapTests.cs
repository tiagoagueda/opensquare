using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The wind lens (issue #836): its values come from the turbines' own maths, and it is wired into the lens system. Plain .NET.</summary>
    public class WindMapTests
    {
        static FacilityType Onshore => UtilityCatalog.Facility("power.wind_turbine");
        static FacilityType Offshore => UtilityCatalog.Facility("power.wind_turbine_offshore");

        static WeatherState Wind(float speed, float from = 270f) => new WeatherState { WindSpeed = speed, WindGust = speed * 1.4f, WindFrom = from };

        static Climate Steady(float speed, float from)
        {
            var c = new Climate();
            for (int m = 0; m < 12; m++)
            {
                c.WindSpeed[m] = speed;
                c.WindFrom[m] = from;
            }

            return c;
        }

        [Test]
        public void TheTypicalWindIsTheYearsMeanSpeedFromItsUsualQuarter()
        {
            WeatherState w = WindMap.Typical(Steady(6f, 250f));
            Assert.That(w.WindSpeed, Is.EqualTo(6f).Within(0.01f));
            Assert.That(w.WindFrom, Is.EqualTo(250f).Within(0.5f));
        }

        [Test]
        public void TheTypicalDirectionAcrossNorthDoesNotAverageToSouth()
        {
            Climate c = Steady(5f, 350f);
            for (int m = 6; m < 12; m++) c.WindFrom[m] = 10f;
            WeatherState w = WindMap.Typical(c);
            Assert.That(w.WindFrom, Is.LessThan(5f).Or.GreaterThan(355f));
        }

        [Test]
        public void WithoutAClimateTheTypicalWindIsTheStandIn()
        {
            Assert.That(WindMap.Typical(null).WindSpeed, Is.EqualTo(WindFarms.StandInWind.WindSpeed));
        }

        [Test]
        public void TheCellValueIsTheTurbinesHubSpeed()
        {
            WeatherState w = Wind(6f);
            Assert.That(WindMap.CellValue(w, Onshore, Offshore, false, 0f, 0f), Is.EqualTo(WindFarms.HubSpeed(w, Onshore, 0f)));
            Assert.That(WindMap.CellValue(w, Onshore, Offshore, false, 0f, 100f), Is.EqualTo(WindFarms.HubSpeed(w, Onshore, 100f)));
            Assert.That(WindMap.CellValue(w, Onshore, Offshore, true, 10f, 0f), Is.EqualTo(WindFarms.HubSpeed(w, Offshore, 0f)));
        }

        [Test]
        public void HighGroundAndTheSeaGetMoreWindThanFlatLand()
        {
            WeatherState w = Wind(6f);
            float flat = WindMap.CellValue(w, Onshore, Offshore, false, 0f, 0f);
            Assert.That(WindMap.CellValue(w, Onshore, Offshore, false, 0f, 100f), Is.GreaterThan(flat));
            Assert.That(WindMap.CellValue(w, Onshore, Offshore, false, 0f, -100f), Is.LessThan(flat));
            Assert.That(WindMap.CellValue(w, Onshore, Offshore, true, 10f, 0f), Is.GreaterThan(flat));
        }

        [Test]
        public void SeaDeeperThanTheFoundationIsMarkedBlocked()
        {
            Assert.That(WindMap.CellValue(Wind(8f), Onshore, Offshore, true, Offshore.MaxWaterDepthM + 1f, 0f), Is.EqualTo(WindMap.Blocked));
            Assert.That(WindMap.CellValue(Wind(8f), Onshore, Offshore, true, Offshore.MaxWaterDepthM, 0f), Is.GreaterThan(0f));
        }

        [Test]
        public void TheClassesFollowTheTurbinesMarks()
        {
            Assert.That(WindMap.ClassOf(2.9f), Is.EqualTo(WindClass.Idle));
            Assert.That(WindMap.ClassOf(WindField.CutInSpeed), Is.Not.EqualTo(WindClass.Idle));
            Assert.That(WindMap.ClassOf(5f), Is.EqualTo(WindClass.Light));
            Assert.That(WindMap.ClassOf(10f), Is.EqualTo(WindClass.Good));
            Assert.That(WindMap.ClassOf(WindField.RatedSpeed), Is.EqualTo(WindClass.Full));
            Assert.That(WindMap.ClassOf(WindField.CutOutSpeed), Is.EqualTo(WindClass.Stopped));
            Assert.That(WindMap.ClassOf(float.NaN), Is.EqualTo(WindClass.Idle));
        }

        [Test]
        public void TheColoursFormARamp()
        {
            NumberRamp ramp = NumberRamp.Of(-2f, WindMap.RampStops);
            Assert.That(ramp.Colour(WindMap.Blocked), Is.Not.EqualTo(0u));
            Assert.That(ramp.Rgb(WindField.RatedSpeed), Is.Not.EqualTo(ramp.Rgb(WindField.CutInSpeed)));
        }

        [Test]
        public void ALoneTurbineGivesItsOwnOutputAndTakesNothing()
        {
            WeatherState w = Wind(8f);
            WindSiteReading r = WindMap.Assess(w, Onshore, 0f, 0f, 0f, new List<FacilityType>(), new List<WindTurbineSite>(), new List<float>());
            Assert.That(r.WakePermille, Is.EqualTo(1000));
            Assert.That(r.OutputPermille, Is.EqualTo(WindFarms.OutputPermille(w, Onshore, 0f, 1000)));
            Assert.That(r.OutputWatts, Is.EqualTo(Onshore.Capacity * r.OutputPermille / 1000L));
            Assert.That(r.TakenWatts, Is.EqualTo(0L));
            Assert.That(r.NetWatts, Is.EqualTo(r.OutputWatts));
        }

        [Test]
        public void ATurbineDownwindOfAnotherStandsInItsWake()
        {
            WeatherState w = Wind(8f, 270f);   // from the west: blowing east
            var types = new List<FacilityType> { Onshore };
            var sites = new List<WindTurbineSite> { new WindTurbineSite(-400f, 0f, Onshore.RotorDiameterM, false) };
            var reliefs = new List<float> { 0f };

            WindSiteReading behind = WindMap.Assess(w, Onshore, 0f, 0f, 0f, types, sites, reliefs);
            Assert.That(behind.WakePermille, Is.LessThan(1000));
            Assert.That(behind.OutputPermille, Is.LessThan(WindFarms.OutputPermille(w, Onshore, 0f, 1000)));
            Assert.That(behind.TakenWatts, Is.EqualTo(0L), "it casts its wake east, away from the one upwind");

            WindSiteReading beside = WindMap.Assess(w, Onshore, -400f, 600f, 0f, types, sites, reliefs);
            Assert.That(beside.WakePermille, Is.EqualTo(1000));
        }

        [Test]
        public void ATurbineUpwindOfAnotherTakesFromIt()
        {
            WeatherState w = Wind(8f, 270f);
            var types = new List<FacilityType> { Onshore };
            var sites = new List<WindTurbineSite> { new WindTurbineSite(400f, 0f, Onshore.RotorDiameterM, false) };
            var reliefs = new List<float> { 0f };

            WindSiteReading upwind = WindMap.Assess(w, Onshore, 0f, 0f, 0f, types, sites, reliefs);
            Assert.That(upwind.TakenWatts, Is.GreaterThan(0L));
            Assert.That(upwind.NetWatts, Is.LessThan(upwind.OutputWatts));
            Assert.That(upwind.WakePermille, Is.EqualTo(1000));
        }

        [Test]
        public void TheWakeWidensDownwind()
        {
            Assert.That(WindMap.WakeHalfWidth(100f, 0f, false), Is.EqualTo(50f).Within(0.01f));
            Assert.That(WindMap.WakeHalfWidth(100f, 500f, false), Is.GreaterThan(WindMap.WakeHalfWidth(100f, 100f, false)));
            Assert.That(WindMap.WakeHalfWidth(100f, 500f, true), Is.LessThan(WindMap.WakeHalfWidth(100f, 500f, false)), "a wake lasts longer at sea");
            Assert.That(WindMap.WakeLength(100f), Is.EqualTo(1000f).Within(0.01f));
        }

        [Test]
        public void DownwindPointsWhereTheWindGoes()
        {
            WindMap.Downwind(270f, out float x, out float z);   // from the west
            Assert.That(x, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(z, Is.EqualTo(0f).Within(1e-4f));
            WindMap.Downwind(0f, out x, out z);                 // from the north
            Assert.That(z, Is.EqualTo(-1f).Within(1e-4f));
        }

        [Test]
        public void EveryWindFarmToolTurnsTheWindLensOn()
        {
            foreach (string family in new[] { UtilityFamilies.WindTurbines, UtilityFamilies.WindArrayCables, UtilityFamilies.WindSubstations, UtilityFamilies.WindSubstationsMv })
            {
                Assert.That(LensRules.For(family, "Electricity")?.Lens, Is.EqualTo("wind"), family);
            }

            Assert.That(LensRules.For("power.overhead", "Electricity").Lens, Is.EqualTo("power"), "the other electricity tools keep theirs");
        }

        [Test]
        public void TheWindLensHasAGroupASwatchAndAHelpLine()
        {
            Assert.That(LensTaxonomy.GroupOf("wind"), Is.EqualTo("utilities"));
            Assert.That(LensTaxonomy.SwatchOf("wind"), Is.Not.SameAs(LensTaxonomy.PlainSwatch));
            Assert.That(LensHelp.For("wind"), Does.StartWith("To use: "));
        }
    }
}
