using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    internal enum AbilityEffectKind { Selected, Failed, Activated, Deactivated, Grabbed, Released, Thrown, Interrupted, QuickThrown, QuickPreparing,
        ImpulseCommitted, RecallReturnStarted, RecallCaught, RecallCancelled, TelekinesisStateChanged }
    internal readonly struct AbilityEffectEvent
    {
        internal readonly AbilityEffectKind Kind;
        internal readonly Player Player;
        internal readonly string AbilityId;
        internal readonly Rigidbody Body;
        internal readonly Guid OperationId;
        internal readonly float DurationHint;
        internal AbilityEffectEvent(AbilityEffectKind kind, Player player, string id, Rigidbody body, Guid operationId, float durationHint)
        { Kind = kind; Player = player; AbilityId = id; Body = body; OperationId = operationId; DurationHint = durationHint; }
    }

    // A cosmetic subscriber can never reject a cast or interfere with resource refunds.
    internal static class AbilityEffectEvents
    {
        internal static event Action<AbilityEffectEvent> Raised;
        internal static ManualLogSource Log;
        internal static void Emit(AbilityEffectKind kind, Player player, string id, Rigidbody body = null, Guid operationId = default, float durationHint = 0)
        {
            if (Raised == null) return;
            var message = new AbilityEffectEvent(kind, player, id, body, operationId, durationHint);
            foreach (Action<AbilityEffectEvent> subscriber in Raised.GetInvocationList())
                try { subscriber(message); }
                catch (Exception error) { Log?.LogWarning("Sorcery cosmetic event failed: " + error); }
        }
        internal static void Failure(Player player, string id, AbilityResult result)
        {
            // Pending is a transition acknowledgement, not a cast failure.
            if (result.Success || result.Failure == AbilityFailure.Pending) return;
            Log?.LogDebug("Ability rejected: " + id + "; " + result.Failure + "; " + result.MessageToken);
            if (player && player == Player.m_localPlayer) Emit(AbilityEffectKind.Failed, player, id);
        }
    }
}
