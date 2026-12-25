namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class RunicBearIds
    {
        internal const string Cave = "BearCave", NativeSleeping = "Bjorn_sleeping";
        internal const string Slam = "bjorn_slam";
    }

    // Authored creature balance and presentation; never bound to the player CFG.
    internal sealed class RunicBearConfig
    {
        internal readonly bool Enabled = true, StoneRingEnabled = true, PassiveVFXEnabled = true;
        internal readonly bool SlowEnabled = true, SlowVFXEnabled = true;
        internal readonly float SlowPercent = 90f;
        internal readonly float SpawnChance = 25f, MinDistance = 5f, MaxDistance = 20f,
            Cooldown = 25f, CastTime = 1f, Radius = 3f, Damage = 35f, Speed = 12f, MaxFlightTime = 3f;
        internal readonly int Count = 6;
        internal readonly bool AmbientSoundEnabled = true;
        internal readonly float AmbientSoundDistance = 30f, AmbientSoundVolume = 0.35f, RingSoundVolume = 0.4f;

        internal bool ValidDistances => Finite(MinDistance) && Finite(MaxDistance) && MaxDistance > MinDistance;
        internal bool ValidAttack => ValidDistances && Finite(Cooldown) && Finite(CastTime) && Finite(Radius)
            && Finite(Damage) && Finite(Speed) && Finite(MaxFlightTime);
        internal static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
    }
}
