using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;

namespace OpenSquare.UI
{
    /// <summary>
    /// What the vehicle panel says of a service vehicle's call (issue #744):
    /// where it is going and why, with blue lights or without, and what it is
    /// doing now. Unity-free so it is tested in .NET. Texts are English marked
    /// for translation; the panel translates them.
    /// </summary>
    public static class ServiceCallFacts
    {
        /// <summary>Why the vehicle was sent, by the call's handler key; a call kind only a later service knows gets the general line.</summary>
        public static string Why(in ServiceCall call)
        {
            switch (call.HandlerKey)
            {
                case FireRules.Kind: return Translations.Mark("A building is on fire");
                case WildfireRules.Kind: return Translations.Mark("A wildfire is burning");
                case HealthRules.AmbulanceCall: return Translations.Mark("Somebody needs an ambulance");
                case PoliceRules.IncidentKind: return Translations.Mark("A crime was reported");
                // TRANSLATORS: Why a police car was sent, in the panel of the vehicle: a road crash in which people were hurt
                case PoliceRules.CrashKind: return Translations.Mark("A road crash with people hurt");
                case PoliceRules.PatrolKind: return Translations.Mark("A patrol of a district");
                case PostalRules.RoundKind: return Translations.Mark("Mail to collect and deliver");
                case WasteRules.CallKind: return Translations.Mark("Rubbish to collect");
                case Deathcare.CallKind: return Translations.Mark("A body to collect");
                case DisasterResponseRules.FireKind:
                case DisasterResponseRules.PoliceKind:
                case DisasterResponseRules.HealthKind:
                    return Translations.Mark("Sent to a disaster");
                default: return Translations.Mark("Answering a call");
            }
        }

        /// <summary>What the vehicle is doing now, from the leg of its run.</summary>
        public static string Doing(ServiceVehicleLeg leg) => leg switch
        {
            ServiceVehicleLeg.Outbound => Translations.Mark("On its way to the call"),
            ServiceVehicleLeg.OnSite => Translations.Mark("At the call, working"),
            _ => Translations.Mark("Driving back to its building"),
        };

        /// <summary>Blue lights are a warning tone: the road ahead gives way to it.</summary>
        public static FactTone DoingTone(ServiceVehicleLeg leg, bool emergency) =>
            leg == ServiceVehicleLeg.Outbound && emergency ? FactTone.Warning : FactTone.Normal;

        /// <summary>The note under the call: blue lights and signals, or an ordinary round.</summary>
        public static string Urgency(in ServiceCall call) => call.Emergency
            ? Translations.Mark("Emergency: blue lights, and the signals change for it")
            : Translations.Mark("Not urgent: it keeps to the speed of the traffic");
    }

    /// <summary>
    /// Where a ray meets a service helicopter (issue #744): a box 5 m wide, 12 m long and 4 m high round
    /// the pose, with slack so a small one is easy to click. Unity-free so it is tested in .NET.
    /// </summary>
    public static class ServiceFlightPick
    {
        public const float HalfWidth = 3.5f;
        public const float HalfLength = 7f;
        public const float Height = 4f;

        /// <summary>The distance along the ray (units of its direction) to the helicopter at (x, y, z) facing <paramref name="yaw"/> (radians clockwise from north), or <see cref="InspectMaths.Miss"/>.</summary>
        public static float Hit(float ox, float oy, float oz, float dx, float dy, float dz, float x, float y, float z, float yaw) =>
            InspectMaths.RayBox(ox, oy, oz, dx, dy, dz, x, z, (float)System.Math.Sin(yaw), (float)System.Math.Cos(yaw), HalfWidth, HalfLength, y, y + Height);
    }
}
