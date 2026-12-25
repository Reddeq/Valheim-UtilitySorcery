using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public enum TelekinesisPhase { Requesting, Held, Launching, Launched, Settling, Released, Preparing, Suspended }

    // Protocol rules shared by the real server and deterministic checks. No Unity state here.
    public sealed class TelekinesisNetworkState
    {
        public TelekinesisPhase Phase { get; private set; }
        public int LastImpact { get; private set; }
        public bool Finished => Phase == TelekinesisPhase.Released;
        public bool Transition(TelekinesisPhase next)
        {
            if (Finished || next == Phase) return false;
            var allowed = next == TelekinesisPhase.Released
                || Phase == TelekinesisPhase.Requesting && next == TelekinesisPhase.Held
                || Phase == TelekinesisPhase.Held && next == TelekinesisPhase.Launching
                || Phase == TelekinesisPhase.Held && next == TelekinesisPhase.Preparing
                || Phase == TelekinesisPhase.Held && next == TelekinesisPhase.Suspended
                || Phase == TelekinesisPhase.Suspended && next == TelekinesisPhase.Held
                || Phase == TelekinesisPhase.Preparing && next == TelekinesisPhase.Launching
                || Phase == TelekinesisPhase.Launching && next == TelekinesisPhase.Launched
                || Phase == TelekinesisPhase.Launched && next == TelekinesisPhase.Settling;
            if (allowed) Phase = next;
            return allowed;
        }
        public bool AcceptImpact(int sequence)
        {
            if (Phase != TelekinesisPhase.Launched || sequence <= LastImpact || sequence > 256) return false;
            LastImpact = sequence;
            return true;
        }
        public static bool ValidScalar(float value, float minimum, float maximum) =>
            !float.IsNaN(value) && !float.IsInfinity(value) && value >= minimum && value <= maximum;

        public static bool Expired(double now, double last, double timeout) => now - last > timeout;
        public static bool TransferReady(long actualOwner, long expectedOwner, uint actualRevision, uint requiredRevision) =>
            actualOwner == expectedOwner && actualRevision >= requiredRevision;
    }

    // Monotonic requests cannot resurrect a completed reservation through replay.
    public sealed class TelekinesisRequestOrder
    {
        private readonly Dictionary<long, long> last = new Dictionary<long, long>();
        public bool Accept(long peer, long sequence)
        {
            if (sequence <= 0 || last.TryGetValue(peer, out var previous) && sequence <= previous) return false;
            last[peer] = sequence;
            return true;
        }
    }

    public sealed class TelekinesisReservationBook
    {
        private readonly Dictionary<string, string> objects = new Dictionary<string, string>();
        private readonly Dictionary<long, string> players = new Dictionary<long, string>();
        public bool Reserve(long peer, string objectId, string session)
        {
            if (string.IsNullOrEmpty(objectId) || string.IsNullOrEmpty(session) || objects.ContainsKey(objectId) || players.ContainsKey(peer)) return false;
            objects.Add(objectId, session); players.Add(peer, session); return true;
        }
        public void Release(long peer, string objectId, string session)
        {
            if (objects.TryGetValue(objectId, out var owner) && owner == session) objects.Remove(objectId);
            if (players.TryGetValue(peer, out owner) && owner == session) players.Remove(peer);
        }
        public bool Retarget(string previous,string next,string session)
        {
            if(string.IsNullOrEmpty(next)||objects.ContainsKey(next)
                ||!objects.TryGetValue(previous,out var current)||current!=session)return false;
            objects.Add(next,session);objects.Remove(previous);return true;
        }
        // A Quick Throw no longer occupies the player's holding slot once its
        // flight is confirmed. Its object reservation survives until settlement.
        public void ReleasePlayer(long peer,string session)
        { if(players.TryGetValue(peer,out var current)&&current==session)players.Remove(peer); }

        // Reclaim the holding slot without releasing the object's exclusive lock.
        public bool ResumePlayer(long peer, string objectId, string session)
        {
            if (string.IsNullOrEmpty(objectId) || string.IsNullOrEmpty(session)
                || !objects.TryGetValue(objectId, out var owner) || owner != session || players.ContainsKey(peer)) return false;
            players.Add(peer, session);
            return true;
        }
    }
}
