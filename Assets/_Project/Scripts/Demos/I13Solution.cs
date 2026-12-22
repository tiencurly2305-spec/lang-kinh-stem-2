using System;
using System.Collections.Generic;

namespace CardboardXR.Demos
{
    // Conserves the volume and the amount of each dissolved constituent during transfer.
    public sealed class I13Solution
    {
        readonly Dictionary<string, double> moles = new(StringComparer.Ordinal);
        readonly List<string> transferKeys = new();
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        public I13Solution(double capacityMl)
        {
            if (!Finite(capacityMl) || capacityMl < 0) throw new ArgumentOutOfRangeException(nameof(capacityMl));
            CapacityMl = capacityMl;
        }

        public double CapacityMl { get; }
        public double VolumeMl { get; private set; }
        public double Amount(string id) => moles.TryGetValue(id, out double value) ? value : 0;
        public IEnumerable<string> Constituents => moles.Keys;

        public void Fill(string id, double volumeMl, double concentration)
        {
            if (string.IsNullOrWhiteSpace(id) || !Finite(volumeMl) || !Finite(concentration) ||
                concentration < 0 || volumeMl < 0 || VolumeMl + volumeMl > CapacityMl)
                throw new ArgumentException("Invalid virtual solution");
            VolumeMl += volumeMl;
            if (concentration > 0) moles[id] = Amount(id) + concentration * volumeMl / 1000d;
        }

        public double Transfer(double requestMl, I13Solution destination, I13Solution overflow)
        {
            if (destination == null || overflow == null || ReferenceEquals(this, destination) ||
                ReferenceEquals(this, overflow) || ReferenceEquals(destination, overflow) ||
                !Finite(requestMl) || requestMl < 0) return 0d;
            double drawn = Math.Min(requestMl, VolumeMl);
            if (drawn <= 0) return 0d;
            double accepted = Math.Min(drawn, destination.CapacityMl - destination.VolumeMl);
            double spill = Math.Min(drawn - accepted, overflow.CapacityMl - overflow.VolumeMl);
            double remaining = VolumeMl;
            // Read the source composition once and give each receiver its exact share.
            transferKeys.Clear();
            transferKeys.AddRange(moles.Keys);
            foreach (var key in transferKeys)
            {
                double amount = moles[key];
                double received = amount * accepted / remaining;
                double lost = amount * spill / remaining;
                if (received > 0) destination.moles[key] = destination.Amount(key) + received;
                if (lost > 0) overflow.moles[key] = overflow.Amount(key) + lost;
                moles[key] = Math.Max(0, amount - received - lost);
            }
            destination.VolumeMl += accepted;
            overflow.VolumeMl += spill;
            VolumeMl = Math.Max(0, remaining - accepted - spill);
            if (VolumeMl <= 1e-9) { VolumeMl = 0; moles.Clear(); }
            return accepted + spill;
        }
    }
}
