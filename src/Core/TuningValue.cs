namespace ReddeqsUtilitySorcery.Core
{
    // A typed internal value, deliberately disconnected from BepInEx, disk and
    // synchronization. Instances may be varied by framework tests to exercise
    // snapshot boundaries; production initializes them with authored defaults.
    internal sealed class TuningValue<T>
    {
        internal T Value { get; set; }
        internal TuningValue(T value) { Value = value; }
    }
}
