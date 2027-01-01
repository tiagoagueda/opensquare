// Stand-ins for the few Unity.Collections, Unity.Jobs and Unity.Burst names in the traffic step (#1760), so that whole
// trains and lines run in the .NET tests. A native array is a plain one and a job runs at once, on this thread, as managed
// code: right for what trains and vehicles do, and no proof of what Burst compiles (TrafficBurstTests in Unity are that).
// Only used by DotNet/; Unity never sees this file.
using System;

namespace Unity.Burst
{
    public enum FloatMode
    {
        Default,
        Strict,
        Deterministic,
        Fast,
    }

    public enum FloatPrecision
    {
        Standard,
        High,
        Medium,
        Low,
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Class)]
    public sealed class BurstCompileAttribute : Attribute
    {
        public FloatMode FloatMode { get; set; }
        public FloatPrecision FloatPrecision { get; set; }
        public bool CompileSynchronously { get; set; }
    }
}

namespace Unity.Collections
{
    public enum Allocator
    {
        Temp,
        TempJob,
        Persistent,
    }

    public enum NativeArrayOptions
    {
        UninitializedMemory,
        ClearMemory,
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class ReadOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class WriteOnlyAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class NativeDisableParallelForRestrictionAttribute : Attribute
    {
    }

    /// <summary>An array under Unity's name. Always cleared, whatever is asked for.</summary>
    public struct NativeArray<T> : IDisposable where T : struct
    {
        T[] m_Items;

        public NativeArray(int length, Allocator allocator, NativeArrayOptions options = NativeArrayOptions.ClearMemory) => m_Items = new T[length];

        public NativeArray(T[] items, Allocator allocator) => m_Items = (T[])items.Clone();

        public int Length => m_Items?.Length ?? 0;

        public T this[int i]
        {
            get => m_Items[i];
            set => m_Items[i] = value;
        }

        public static void Copy(T[] from, NativeArray<T> to, int length) => Array.Copy(from, to.m_Items, length);

        public static void Copy(NativeArray<T> from, T[] to, int length) => Array.Copy(from.m_Items, to, length);

        public void Dispose() => m_Items = null;
    }
}

namespace Unity.Jobs
{
    public interface IJobParallelFor
    {
        void Execute(int index);
    }

    public struct JobHandle
    {
        public void Complete()
        {
        }
    }

    public static class IJobParallelForExtensions
    {
        public static JobHandle Schedule<T>(this T job, int length, int batch) where T : struct, IJobParallelFor
        {
            for (int i = 0; i < length; i++) job.Execute(i);
            return default;
        }
    }
}
