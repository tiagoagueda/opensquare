using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Economy;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The books of the companies that run private services (#1868): one a
    /// category, in <see cref="CompanyAccounts"/>. No organisation of the
    /// governance file stands behind it, so its owners cover what it is
    /// overdrawn by at the month's end (<see cref="CompanyCover.Owners"/>).
    /// </summary>
    public static class PrivateServices
    {
        /// <summary>The name of a category's company in the books.</summary>
        public static string BookOf(string categoryId) => "service:" + categoryId;

        /// <summary>The company pays for a building just put up.</summary>
        public static void Paid(EntityManager em, ServiceType type)
        {
            if (!GameSession.IsScenarioEditor) CompanyAccounts.Current.Book(BookOf(type.CategoryId), 0, CompanyBooks.Month(em), CompanyMoney.Works, type.BuildCostCents);
        }

        /// <summary>It gets its money back for one taken back.</summary>
        public static void Refund(EntityManager em, ServiceType type)
        {
            if (!GameSession.IsScenarioEditor) CompanyAccounts.Current.Refund(BookOf(type.CategoryId), CompanyBooks.Month(em), CompanyMoney.Works, type.BuildCostCents);
        }
    }

    /// <summary>
    /// The company that runs a private service builds one where it is needed
    /// (#1868, <c>Scripting/PrivateServiceSystem</c>): at its own cost, on a
    /// free site only (<see cref="ServiceSiteCheck"/>). Only the rules or the
    /// state's office issue it.
    /// </summary>
    public sealed class CompanyServiceCommand : ISimCommand, IGovernedCommand, IPlacedCommand
    {
        public readonly string Service;
        public readonly float2 Position;
        public readonly float Yaw;

        /// <summary>The new building's id, 0 when refused.</summary>
        public int Placed { get; private set; }

        /// <summary>Why it was refused (English, marked), or null.</summary>
        public string Reason { get; private set; }

        public CompanyServiceCommand(string service, float2 position, float yaw)
        {
            Service = service ?? string.Empty;
            Position = position;
            Yaw = yaw;
        }

        public string Permission => Permissions.StateServices;

        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) => new[] { Position };

        public void Apply(EntityManager entityManager, ulong tick)
        {
            ServiceType type = ServiceRegistry.Current.Find(Service) ?? ServiceRegistry.Current.ForAsset(Service);
            if (type == null)
            {
                Reason = Translations.Mark("There is no such public service.");
                return;
            }

            if (!ServiceOwnership.PrivateRun(type.CategoryId))
            {
                Reason = Translations.Mark("No company runs this service.");
                return;
            }

            var build = new PlaceServiceBuildingCommand(Service, Position, Yaw, false, approved: true) { Builder = ServiceBuilder.Company };
            build.Apply(entityManager, tick);
            Placed = build.Placed;
            Reason = Placed > 0 ? null : build.Reason;
            if (Placed <= 0) return;
            using EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            long now = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
            // TRANSLATORS: A notification: the private company that runs a public service (the post, for example) put a building up. {0} is what it is, such as a post office
            NotificationFeed.Post(now, NotificationArea.Politics, Importance.Info, Translations.T("A company opens: {0}", type.Name),
                Translations.T("The company that runs this service paid for it. It costs the town nothing."),
                new float3(Position.x, MapSession.GroundHeight(Position.x, Position.y), Position.y), "politics");
        }
    }
}
