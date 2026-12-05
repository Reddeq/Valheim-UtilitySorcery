namespace ReddeqsUtilitySorcery.Core
{
    // A typed internal value, deliberately disconnected from BepInEx, disk and
    // synchronization. Instances may be varied by framework tests to exercise
    // snapshot boundaries; production initializes them with authored defaults.
    internal sealed class TuningValue<T>
    {
        private T value;
        private readonly System.Func<T, T> transform;
        internal T Value { get => transform == null ? value : transform(value); set => this.value = value; }
        internal TuningValue(T value, System.Func<T, T> transform = null)
        { this.value = value; this.transform = transform; }
    }
}
