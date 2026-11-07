using System.Diagnostics;

namespace ReddeqsUtilitySorcery.Dreams
{
    // A single native clone/projection is indivisible; yield between objects.
    internal readonly struct DreamFrameBudget
    {
        internal const double Milliseconds = 3;
        private readonly long started;
        internal DreamFrameBudget(bool start) { started = Stopwatch.GetTimestamp(); }
        internal bool Exhausted => (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency >= Milliseconds;
    }
}
