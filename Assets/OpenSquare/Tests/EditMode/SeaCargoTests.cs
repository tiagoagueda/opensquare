using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>What goes by sea (#1363, <see cref="SeaCargo"/>): container berths take containerised goods only, food liquids need tanks of their own.</summary>
    public class SeaCargoTests
    {
        const PortCargo Quay = PortCargo.Containers | PortCargo.General | PortCargo.Bulk;

        [TestCase("textiles", true)]
        [TestCase("grain", false)]
        [TestCase("vehicles", false)]
        [TestCase("fuel", false)]
        public void ContainerBerthsTakeOnlyWhatGoesInContainers(string good, bool goes)
        {
            Assert.That(SeaCargo.Carries(PortCargo.Containers, false, Good(good)), Is.EqualTo(goes));
            Assert.That(SeaCargo.Carries(Quay, false, Good(good)), Is.True, "the shipped quay keeps its trade");
            Assert.That(SeaCargo.Carries(PortCargo.None, false, Good(good)), Is.True, "nothing known of the port: as before");
        }

        [Test]
        public void AContainerPortWithAJettyKeepsItsFuel() =>
            Assert.That(SeaCargo.Carries(PortCargo.Containers | PortCargo.Liquid, false, Good("fuel")), Is.True);

        [Test]
        public void AJettyAloneTakesOnlyWhatATankerBrings()
        {
            Assert.That(SeaCargo.Carries(PortCargo.Liquid, false, Good("fuel")), Is.True);
            Assert.That(SeaCargo.Carries(PortCargo.Gas, false, Good("fuel")), Is.False);
            Assert.That(SeaCargo.Carries(PortCargo.Liquid | PortCargo.Gas, false, Good("vehicles")), Is.False);
            Assert.That(SeaCargo.TankersOnly(PortCargo.None), Is.False);
            Assert.That(SeaCargo.TankersOnly(Quay | PortCargo.Liquid), Is.False);
        }

        [TestCase(PortCargo.None)]
        [TestCase(Quay)]
        [TestCase(PortCargo.Liquid)]
        public void MilkGoesBySeaOnlyInFoodGradeTanks(PortCargo handles)
        {
            Assert.That(SeaCargo.Carries(handles, false, Good("milk")), Is.False);
            Assert.That(SeaCargo.Carries(handles, true, Good("milk")), Is.True);
        }

        [Test]
        public void TheLinkSaysWhatItsPortTakes()
        {
            var view = new ExternalLinkView { Mode = TransportMode.Sea };
            SeaLinkCapacity.Apply(ref view, new PortSite { CargoBerths = 1, Handles = PortCargo.Containers, FoodGrade = true });
            Assert.That((view.PortHandles, view.FoodGrade), Is.EqualTo((PortCargo.Containers, true)));
        }

        static (PortFacilities ports, PortLine line) Jetty(params bool[] farms)
        {
            var all = new List<PortFacility> { PortSiting.Measure(1, "j", PortSpec.Defaults(PortKind.Jetty), 40, 80, 0, -40, 0, (x, z) => z > 0 ? 13f : 0f) };
            for (int i = 0; i < farms.Length; i++)
            {
                PortSpec farm = PortSpec.Defaults(PortKind.TankFarm);
                farm.FoodGrade = farms[i];
                all.Add(PortSiting.Measure(2 + i, "f", farm, 100, 70, i * 120, -500, 0, (x, z) => 0f));
            }

            var ports = new PortFacilities();
            ports.SetFacilities(all);
            return (ports, ports.LineOf(1));
        }

        static readonly TankerType Oil = new TankerType { Id = "oil", CargoTonnes = 45_000, DraughtM = 5, LengthM = 50 };
        static readonly TankerType Milk = new TankerType { Id = "milk", CargoTonnes = 90_000, DraughtM = 5, LengthM = 50, FoodGrade = true };

        static string At((PortFacilities ports, PortLine line) at, bool food, params TankerType[] types) =>
            TankerTerminals.TankerAt(at.ports, at.line, PortCargo.Liquid, types, food, out _)?.Id;

        [Test]
        public void AFoodGradeFarmAndTankerServeFoodAlone()
        {
            Assert.That(At(Jetty(), false, Oil, Milk), Is.EqualTo("oil"), "a jetty without a farm works as it did");
            Assert.That(At(Jetty(), true, Oil, Milk), Is.Null);
            Assert.That(At(Jetty(false), true, Oil, Milk), Is.Null, "no milk through an oil farm");
            Assert.That(At(Jetty(true), true, Oil), Is.Null, "nor in an oil tanker");
            Assert.That(At(Jetty(true), true, Oil, Milk), Is.EqualTo("milk"));
            Assert.That(At(Jetty(true), false, Oil, Milk), Is.Null, "no oil through a food farm");
            Assert.That(At(Jetty(false, true), false, Oil, Milk), Is.EqualTo("oil"));
            Assert.That(At(Jetty(false, true), true, Oil, Milk), Is.EqualTo("milk"));
        }
    }
}
