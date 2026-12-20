using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// Service buildings that grow with the town (issue #740, docs/design/SERVICES.md
    /// "Extending a building"): a school or a clinic is extended in place, up to
    /// <see cref="MaxWings"/> times, instead of another one being built. Each
    /// extension adds half the type's own capacity, staff, beds and upkeep, and
    /// costs <see cref="WingCostBp"/> of its build cost, so it is the cheaper way
    /// to the same room where the site allows it. Integer arithmetic only, so
    /// replays agree. Pure.
    /// </summary>
    public static class ServiceGrowth
    {
        /// <summary>Most extensions a building takes.</summary>
        public const int MaxWings = 3;

        /// <summary>What one extension adds of the type's own figures, basis points.</summary>
        public const int WingBp = 5_000;

        /// <summary>What one extension costs of the type's build cost, basis points.</summary>
        public const int WingCostBp = 4_000;

        /// <summary>The type as a building with <paramref name="wings"/> extensions has it: capacity, staff, beds and upkeep scaled. The type itself with none.</summary>
        public static ServiceType Of(ServiceType type, int wings)
        {
            if (type == null || wings <= 0) return type;
            int w = Math.Min(MaxWings, wings);
            ServiceType grown = type.ShallowCopy();
            grown.Capacity = Scale(type.Capacity, w);
            grown.Staff = Scale(type.Staff, w);
            grown.Beds = Scale(type.Beds, w);
            grown.UpkeepCentsPerMonth = type.UpkeepCentsPerMonth * (10_000 + (long)WingBp * w) / 10_000;
            return grown;
        }

        /// <summary>A figure with <paramref name="wings"/> extensions: the figure times 1 + 0.5 a wing.</summary>
        public static int Scale(int value, int wings) =>
            (int)Math.Min(int.MaxValue, (long)value * (10_000 + (long)WingBp * Math.Max(0, wings)) / 10_000);

        /// <summary>Whether a type's room is counted in a way an extension can add to: a service for homes' residents, households, pupils or infants.</summary>
        public static bool CanGrow(ServiceType type) =>
            type != null && type.Capacity > 0 && type.Warning == null && type.Demand is ServiceDemand.Residents or ServiceDemand.Households
                or ServiceDemand.Pupils or ServiceDemand.PrimaryPupils or ServiceDemand.SecondaryPupils or ServiceDemand.Infants;

        /// <summary>What the next extension costs, cents (before the city's share of it).</summary>
        public static long CostCents(ServiceType type) =>
            type == null ? 0 : type.BuildCostCents * WingCostBp / 10_000;

        /// <summary>Why a building with <paramref name="wings"/> extensions cannot be extended (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public static string Refusal(ServiceType type, int wings)
        {
            if (type == null) return Translations.Mark("There is no such public service.");
            if (!CanGrow(type)) return Translations.Mark("This kind of building cannot be extended.");
            if (wings >= MaxWings) return Translations.Mark("It is as big as it gets: another building is needed.");
            return null;
        }

        /// <summary>Whether it is full: the clients it took reach the room it has, so the next homes are turned away.</summary>
        public static bool IsFull(int load, int room) => room > 0 && load >= room;
    }
}
