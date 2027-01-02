// The few classes that traffic and the lines' vehicles name and that need the world or the economy (#1760). Only what those
// name is here, and nothing behind it. Only used by DotNet/; Unity never sees this file.
using OpenSquare.Core.Transit;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Coaches ask it for a car shuttle (BusService.Shuttles.cs). Nobody sets one here, so there is none.</summary>
    public sealed class CarShuttleSystem
    {
        public CarShuttles Shuttles { get; } = new CarShuttles();

        public (int line, int end, float2 gate)? CoachRoute(float2 from, float2 to, bool noRoad, ulong nowTick) => null;

        public bool BookCoach(int shuttle, int end, int line, int run, ulong tick) => false;

        public void ForgetCoach(int line, int run)
        {
        }
    }
}

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>The lorries saved traffic knows by their place among the shared profiles (TrafficSim.Saving.cs); none runs here.</summary>
    public static class TrafficFreightCarrier
    {
        public static readonly AgentProfile Van = new AgentProfile { Role = "van" };
        public static readonly AgentProfile Articulated = new AgentProfile();
    }
}

namespace OpenSquare.Simulation.Economy
{
    /// <summary>The companies' books (BusService.Companies.cs, BusService.TrackAccess.cs): no operator has a company here.</summary>
    public static class CompanyBooks
    {
        public static OpenSquare.Core.Politics.OrganisationDefinition OfOperator(string id) => null;

        /// <summary>The usual price: nobody has failed (issue #1786).</summary>
        public static int PriceBp(string operatorId) => 10_000;
    }
}
