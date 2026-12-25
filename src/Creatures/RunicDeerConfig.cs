namespace ReddeqsUtilitySorcery.Creatures
{
    // Authored creature balance and presentation; never bound to the player CFG.
    internal sealed class RunicDeerConfig
    {
        internal readonly bool Enabled = true;
        internal readonly float SpawnChance = 5f, SpawnInterval = 600f, ShiftDistance = 10f, MeleeCooldown = 5f,
            ParticleIntensity = 1f, SoundDistance = 25f, SoundVolume = 0.35f;
        internal readonly int MaxSpawned = 2, GroupSize = 1;
    }
}
