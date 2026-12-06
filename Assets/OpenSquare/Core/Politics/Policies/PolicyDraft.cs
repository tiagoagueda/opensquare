using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Politics.Policies
{
    /// <summary>
    /// A policy being proposed from the Politics manager (issue #488): the
    /// places it may apply (the town, its districts, or both, as
    /// <see cref="PolicyDefinition.Scopes"/> allows) and its value stepped by
    /// the − and + buttons within its range. Unity-free, so it is tested in
    /// .NET (<c>PolicyDraftTests</c>); the proposal is the console's
    /// <c>EnactPolicyCommand</c>.
    /// </summary>
    public static class PolicyDraft
    {
        /// <summary>The places <paramref name="policy"/> may apply, in order: 0 (the town) first when allowed, then the districts in <paramref name="districts"/>.</summary>
        public static List<byte> Places(PolicyDefinition policy, IEnumerable<byte> districts)
        {
            var places = new List<byte>();
            if (policy == null) return places;
            if (policy.Allows(0)) places.Add(0);
            if (!policy.Allows(1) || districts == null) return places;
            var sorted = new List<byte>(districts);
            sorted.Sort();
            foreach (byte d in sorted)
            {
                if (d != 0 && !places.Contains(d)) places.Add(d);
            }

            return places;
        }

        /// <summary>The value to start from: the one in force at the place, else the policy's default.</summary>
        public static int Start(PolicyDefinition policy, int? inForce) => inForce ?? policy.DefaultValue;

        /// <summary><paramref name="value"/> moved by <paramref name="steps"/> of the policy's step (1 for a choice or no step), kept within its range.</summary>
        public static int Move(PolicyDefinition policy, int value, int steps)
        {
            if (!policy.Value.Has) return 0;
            int step = policy.Value.IsChoice || policy.Value.Step <= 0 ? 1 : policy.Value.Step;
            long next = (long)value + (long)steps * step;
            return (int)Math.Max(policy.Value.Min, Math.Min(policy.Value.Max, next));
        }
    }
}
