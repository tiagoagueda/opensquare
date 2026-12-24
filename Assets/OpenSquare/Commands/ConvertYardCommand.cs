using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Turns the old freight yard within <see cref="Radius"/> metres of <see cref="Point"/> into a terminal of parts (#1363,
    /// <see cref="YardConversion"/>), free, in its place; as <see cref="ConvertStationCommand"/> does a station. No undo.
    /// </summary>
    public sealed class ConvertYardCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public ConvertYardCommand(float3 point, float radius = 6f)
            : this(point, radius, Core.GameSession.IsScenarioEditor)
        {
        }

        public ConvertYardCommand(float3 point, float radius, bool editor)
        {
            Point = point;
            Radius = radius;
            Editor = editor;
        }

        public string Validate() => FreightLimits.Place("yard point", Point) ?? CommandLimits.Range("yard radius", Radius, 0f, 200f);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity yard = TransportEditor.FindFacility(entityManager, Point, Radius, (e, t) => t.IsFreightYard && YardConversion.CanConvert(entityManager, e));
            YardConversion.Convert(entityManager, yard, out string reason);
            Reason = reason;
        }
    }
}
