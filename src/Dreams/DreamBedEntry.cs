using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    // Presentation only: native isBed=true would enroll this character in global sleep.
    internal sealed class DreamBedEntry
    {
        private const float LieDownSeconds = 2.5f;
        private Player player;
        private Bed bed;
        private float readyAt;
        internal bool Waiting { get; private set; }
        internal bool Valid => player && bed && bed.m_spawnPoint && player.IsAttached() && !player.IsDead();
        internal bool Ready => Time.realtimeSinceStartup >= readyAt;
        internal bool Begin(Player owner, Bed source)
        {
            if (!owner || !source || !source.m_spawnPoint || owner.IsAttached() || owner.IsDead()) return false;
            player = owner;
            bed = source;
            // Same attachment, offset and replicated pose as Bed.Interact, but never
            // set s_inBed or call SetSleeping: neither night skip nor spawn changes.
            player.AttachStart(bed.m_spawnPoint, bed.gameObject, true, false, false,
                DreamIds.BedAnimation, new Vector3(0, 0.5f, 0), null);
            Waiting = player.IsAttached();
            readyAt = Time.realtimeSinceStartup + LieDownSeconds;
            return Waiting;
        }
        internal void FadeStarted() => Waiting = false;
        internal void BeforeMove(Player owner, float teleportTime)
        {
            // Verified native UpdateTeleport first changes position after two seconds.
            // Keep the lying pose during its fade, then detach before that movement.
            if (player == owner && !Waiting && teleportTime >= 2f) Stop();
        }
        internal void Stop()
        {
            if (player && player.IsAttached()) player.AttachStop();
            player = null;
            bed = null;
            Waiting = false;
        }
    }
}
