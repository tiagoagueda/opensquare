using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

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

        /// <summary>What taking an extension away gives back of what it cost, basis points (issue #740).</summary>
        public const int RefundBp = 5_000;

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
                or ServiceDemand.Pupils or ServiceDemand.PrimaryPupils or ServiceDemand.SecondaryPupils or ServiceDemand.Infants
                or ServiceDemand.Students or ServiceDemand.Cases or ServiceDemand.Inmates or ServiceDemand.Graves or ServiceDemand.Cremations;

        /// <summary>What the next extension costs, cents (before the city's share of it).</summary>
        public static long CostCents(ServiceType type) =>
            type == null ? 0 : type.BuildCostCents * WingCostBp / 10_000;

        /// <summary>What a building with <paramref name="wings"/> extensions has cost in all, cents (before the city's share of it): what its next one is judged with (issue #1786).</summary>
        public static long TotalCents(ServiceType type, int wings) =>
            type == null ? 0 : type.BuildCostCents + CostCents(type) * Math.Max(0, wings);

        /// <summary>What taking an extension away gives back, cents: <see cref="RefundBp"/> of what it cost (before the city's share of it).</summary>
        public static long RefundCents(ServiceType type) => CostCents(type) * RefundBp / 10_000;

        /// <summary>Why a building with <paramref name="wings"/> extensions has none to take away (translatable), or null.</summary>
        public static string RemovalRefusal(ServiceType type, int wings)
        {
            if (type == null) return Translations.Mark("There is no such public service.");
            if (wings <= 0) return Translations.Mark("It has no extension to take away.");
            return null;
        }

        /// <summary>
        /// Where extension <paramref name="wing"/> (1 to <see cref="MaxWings"/>) of a building
        /// stands, in the building's own frame: along its width, on alternate sides (right,
        /// left, right), clear of the main body and of the wings before it. Metres.
        /// </summary>
        public static float WingOffsetX(float width, int wing)
        {
            int n = Math.Max(1, Math.Min(MaxWings, wing));
            int steps = (n + 1) / 2;
            float side = n % 2 == 1 ? 1f : -1f;
            return side * (width * 0.5f + WingScale * width * (steps - 0.5f) + 0.02f * width * steps);
        }

        /// <summary>Side of the box that stands in for a building whose model declares no size, metres (as the placement tool's <c>ServicePlacement.StandInSize</c>).</summary>
        public const float StandInSize = 20f;

        /// <summary>Width, height and depth of a building from its model's declared size (0 or less for none): the stand-in box, and at least 3 m tall.</summary>
        public static float3 SizeOf(double width, double height, double depth) =>
            width <= 0 || depth <= 0
                ? new float3(StandInSize, 8f, StandInSize)
                : new float3((float)width, (float)Math.Max(3.0, height), (float)depth);

        /// <summary>Where extension <paramref name="wing"/> of a building stands: beside it along its width, the way it is drawn.</summary>
        public static float2 WingCentre(float width, float2 position, float yawDegrees, int wing)
        {
            double a = yawDegrees * Math.PI / 180.0;
            float2 right = new float2((float)Math.Cos(a), (float)-Math.Sin(a));
            return position + right * WingOffsetX(width, wing);
        }

        /// <summary>The ground an extension takes: a copy of the building's footprint at <see cref="WingScale"/>, beside it (the footprint's own front and right as in the placement tool).</summary>
        public static Rect2 WingFootprint(float3 size, float2 position, float yawDegrees, int wing)
        {
            double a = yawDegrees * Math.PI / 180.0;
            return new Rect2(WingCentre(size.x, position, yawDegrees, wing), new float2((float)Math.Sin(a), (float)Math.Cos(a)),
                new float2(size.x, size.z) * (0.5f * WingScale));
        }

        /// <summary>The size of one extension against the main building: this fraction of its width, depth and height.</summary>
        public const float WingScale = 0.6f;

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
