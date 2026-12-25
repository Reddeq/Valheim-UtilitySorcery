using System;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // A receipt is cosmetic only. It conveys no force, damage, permissions or resource state.
    // Native object ownership and the existing lease/Impulse receipt authorize observation.
    internal static class ShockwaveLaunch
    {
        private static bool warned;
        internal static void Publish(ZNetView view, Guid operation, Vector3 position, Vector3 velocity, ShockwaveAction action)
        {
            try
            {
                var message = new ShockwaveEvent(operation, position, velocity, action);
                if (!ShockwaveState.Valid(message) || !view || !view.IsValid() || !view.IsOwner() || !ZNet.instance) return;
                var zdo = view.GetZDO();
                if (zdo.GetString(SorceryZdoKeys.Shockwave.Operation, "") == operation.ToString("N")) return;
                zdo.Set(SorceryZdoKeys.Shockwave.Position, position);
                zdo.Set(SorceryZdoKeys.Shockwave.Direction, velocity.normalized);
                zdo.Set(SorceryZdoKeys.Shockwave.Action, (int)action);
                zdo.Set(SorceryZdoKeys.Shockwave.Timestamp, ZNet.instance.GetTime().Ticks);
                zdo.Set(SorceryZdoKeys.Shockwave.Operation, operation.ToString("N"));
                TelekinesisShockwaveVfx.Current?.Play(message);
            }
            catch (Exception error) { Failure(error); }
        }
        internal static bool Observe(ZDO zdo, string operation, ShockwaveAction action)
        {
            if (zdo == null || !ZNet.instance) return false;
            var id = zdo.GetString(SorceryZdoKeys.Shockwave.Operation, "");
            if (!Matches(operation, id, action, zdo.GetInt(SorceryZdoKeys.Shockwave.Action, -1),
                zdo.GetLong(SorceryZdoKeys.Shockwave.Timestamp, 0), ZNet.instance.GetTime().Ticks, out var guid)) return false;
            var message = new ShockwaveEvent(guid, zdo.GetVec3(SorceryZdoKeys.Shockwave.Position, Vector3.zero),
                zdo.GetVec3(SorceryZdoKeys.Shockwave.Direction, Vector3.zero), action);
            if (!ShockwaveState.Valid(message)) return false;
            TelekinesisShockwaveVfx.Current?.Play(message);
            return true;
        }
        internal static bool Matches(string expected, string recorded, ShockwaveAction action, int recordedAction,
            long timestamp, long now, out Guid operation)
        {
            operation = Guid.Empty;
            return (expected == null || expected == recorded) && recordedAction == (int)action
                && Guid.TryParseExact(recorded, "N", out operation) && operation != Guid.Empty && ShockwaveState.Fresh(timestamp, now);
        }
        internal static void Failure(Exception error)
        {
            if (warned) return;
            warned = true;
            AbilityEffectEvents.Log?.LogWarning("Shockwave presentation failed; gameplay continues: " + error);
        }
        internal static void Reset() => warned = false;
    }
}
