using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Services;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Services;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>What the cards say a service costs a month is what the budget books for it, for every shipped type (issue #1868).</summary>
    public class ServiceCostCardTests
    {
        [Test]
        public void TheCardsShowWhatTheBudgetBooksForEveryShippedService()
        {
            long now = GameCalendar.DefaultStartMs;
            var packages = new List<ModPackage>();
            ServiceRegistry before = ServiceRegistry.Current;
            try
            {
                foreach (string folder in Directory.GetDirectories(Path.Combine(Application.streamingAssetsPath, "Packages")))
                {
                    if (Directory.Exists(Path.Combine(folder, "services"))) packages.Add(ModPackage.Open(folder));
                }

                var errors = new List<string>();
                ServiceRegistry registry = ServiceContent.LoadRegistry(packages, SimClock.Create(42, now), errors);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
                Assert.That(registry.Types.Count, Is.GreaterThan(100));
                ServiceRegistry.Current = registry;

                var economy = new EconomyWorld(new GoodsCatalog(), new FixedFiscalRules(), new EconomyServices(), 7, now);
                var levels = new ServiceLevels();
                int departmentBp = economy.Budget.ServiceLevelBp(Departments.Services);
                foreach (ServiceType type in registry.Types)
                {
                    var point = new ServicePoint { Id = 1, TypeKey = type.Key, Open = true };
                    long wages = ServiceStaffing.WagesCents(type, levels.StaffingBp(type.CategoryId, departmentBp), economy);
                    long Wages(int id) => wages;

                    var budget = new MunicipalBudget(new FixedFiscalRules(), now);
                    ServiceMonthSystem.BookWages(budget, new[] { point }, new HashSet<string>(), levels, Wages);
                    long booked = 0;
                    foreach (RecurringCost c in budget.RecurringCosts) booked += c.MonthlyCents;

                    Assert.That(ServiceUpkeep.CityMonthlyCents(registry, point, levels, Wages), Is.EqualTo(booked), type.Id + ": the building's card");
                    Assert.That(ServiceUpkeep.PlannedMonthlyCents(registry, type, levels, departmentBp, economy), Is.EqualTo(booked), type.Id + ": the card before it is placed");
                }
            }
            finally
            {
                ServiceRegistry.Current = before;
                foreach (ModPackage p in packages) p.Dispose();
            }
        }
    }
}
