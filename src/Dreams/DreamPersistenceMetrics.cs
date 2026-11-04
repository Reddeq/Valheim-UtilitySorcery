using System;
using System.Diagnostics;
using System.Globalization;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamPersistenceStage { Full, Structure, Serialization, Save }
    internal static class DreamPersistenceMetrics
    {
        internal static long FullChecks, Reused;
        private static readonly long[] ticks = new long[4];
        internal readonly struct Scope : IDisposable
        {
            private readonly DreamPersistenceStage stage;
            private readonly long started;
            internal Scope(DreamPersistenceStage stage) { this.stage = stage; started = Stopwatch.GetTimestamp(); }
            public void Dispose() { ticks[(int)stage] += Stopwatch.GetTimestamp() - started; }
        }
        internal static Scope Measure(DreamPersistenceStage stage) => new Scope(stage);
        internal readonly struct Snapshot
        {
            private readonly long full, reused, geometry, structure, serialization, save;
            internal Snapshot(bool capture)
            { full = FullChecks; reused = Reused; geometry = ticks[0]; structure = ticks[1]; serialization = ticks[2]; save = ticks[3]; }
            internal long Full => FullChecks - full;
            internal long Hits => Reused - reused;
            internal string Report()
            {
                string Ms(long n) => (n * 1000d / Stopwatch.Frequency).ToString("0.###", CultureInfo.InvariantCulture);
                return "full_checks=" + Full + " reused=" + Hits + " full_ms=" + Ms(ticks[0] - geometry)
                    + " structure_ms=" + Ms(ticks[1] - structure) + " serialization_ms=" + Ms(ticks[2] - serialization) + " save_ms=" + Ms(ticks[3] - save);
            }
        }
        internal static Snapshot Capture() => new Snapshot(true);
    }
}
