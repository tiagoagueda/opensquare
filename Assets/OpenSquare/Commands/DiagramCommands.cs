using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Moves a station of the network diagram (issue #675): the station of the stop
    /// <see cref="Key"/> is drawn in the cell of a place on the map from now on
    /// (<see cref="DiagramPlaces"/>). The drawing only: nothing on the ground moves,
    /// so any player may.
    /// </summary>
    public sealed class MoveDiagramStationCommand : ISimCommand, IValidatedCommand
    {
        public readonly long Key;
        public readonly float X;
        public readonly float Z;

        public bool Applied { get; private set; }

        public MoveDiagramStationCommand(long key, float x, float z)
        {
            Key = key;
            X = x;
            Z = z;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("X", X, -DiagramPlaces.MaxMetres, DiagramPlaces.MaxMetres),
            CommandLimits.Range("Z", Z, -DiagramPlaces.MaxMetres, DiagramPlaces.MaxMetres));

        public void Apply(EntityManager em, ulong tick) =>
            Applied = em.World.GetExistingSystemManaged<TransitDemandSystem>()?.Diagram.Set(Key, X, Z) ?? false;
    }

    /// <summary>Lets a station of the network diagram go back to where the layout puts it; or, with <see cref="All"/>, every one.</summary>
    public sealed class ResetDiagramCommand : ISimCommand
    {
        public readonly long Key;
        public readonly bool All;

        public bool Applied { get; private set; }

        public ResetDiagramCommand(long key, bool all = false)
        {
            Key = key;
            All = all;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            DiagramPlaces places = em.World.GetExistingSystemManaged<TransitDemandSystem>()?.Diagram;
            if (places == null) return;
            if (All)
            {
                Applied = places.Count > 0;
                places.Clear();
            }
            else
            {
                Applied = places.Release(Key);
            }
        }
    }
}
