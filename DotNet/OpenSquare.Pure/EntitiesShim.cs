// Stand-ins for the few Unity.Entities names that Unity-free road files carry
// (issue #1242): a buffer element's marker and attribute, the component marker,
// and Entity as a plain value. Only used by DotNet/; Unity never sees this
// file. There is no EntityManager here on purpose: code that reads the world
// stays out of OpenSquare.Pure (TrackJunctionRoom.Entities.cs, for one).
using System;

namespace Unity.Entities
{
    public interface IComponentData
    {
    }

    public interface IBufferElementData
    {
    }

    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class InternalBufferCapacityAttribute : Attribute
    {
        public InternalBufferCapacityAttribute(int capacity)
        {
        }
    }

    /// <summary>An entity as a plain value: its index and version, nothing behind it.</summary>
    public struct Entity : IEquatable<Entity>
    {
        public int Index;
        public int Version;

        public static Entity Null => default;

        public bool Equals(Entity other) => Index == other.Index && Version == other.Version;
        public override bool Equals(object obj) => obj is Entity e && Equals(e);
        public override int GetHashCode() => unchecked(Index * 397 ^ Version);
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
        public override string ToString() => $"Entity({Index}:{Version})";
    }
}
