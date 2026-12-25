namespace ReddeqsUtilitySorcery.Core
{
    // Bridge for private effects created without a ConfigFile (Odin's ritual
    // and cloned native SFX). Only client-local presentation reads this state.
    internal static class LocalPresentationSettings
    {
        private static ModConfig config;
        internal static void Initialize(ModConfig settings) => config = settings;
        internal static void Clear() => config = null;
        internal static bool Reduced => config?.ReduceScreenEffects.Value == true;
        internal static float Volume(float authoredVolume) => authoredVolume * (config?.EffectsVolume.Value ?? 1f);
    }
}
