using System;
using System.Collections.Generic;

namespace SneakHouse.Pcg
{
    public static class WeightedPicker
    {
        public static int Select(IReadOnlyList<float> weights, Random random)
        {
            if (weights == null) throw new ArgumentNullException(nameof(weights));
            if (random == null) throw new ArgumentNullException(nameof(random));
            double total = 0;
            for (int i = 0; i < weights.Count; i++)
            {
                float weight = weights[i];
                if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0)
                    throw new ArgumentOutOfRangeException(nameof(weights), "Weights must be finite and nonnegative.");
                total += weight;
            }
            if (total <= 0) throw new ArgumentOutOfRangeException(nameof(weights), "At least one weight must be positive.");

            double target = random.NextDouble() * total;
            double cumulative = 0;
            int lastPositive = -1;
            for (int i = 0; i < weights.Count; i++)
            {
                float weight = weights[i];
                if (weight <= 0) continue;
                lastPositive = i;
                cumulative += weight;
                if (target < cumulative) return i;
            }
            return lastPositive;
        }
    }
}
