using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    internal static class OffensiveShiftFacing
    {
        private static readonly AccessTools.FieldRef<Character, Transform> EyeRef = AccessTools.FieldRefAccess<Character, Transform>("m_eye");
        private static readonly Action<Player> UpdateEye = (Action<Player>)Delegate.CreateDelegate(
            typeof(Action<Player>), AccessTools.Method(typeof(Player), "UpdateEyeRotation"));
        private static Player owner;
        private static Quaternion from;
        private static float began;
        internal static Quaternion CameraRotation(Player player)
        {
            // Capture the displayed pose, including an unfinished previous ease,
            // so rapid repeated casts do not snap back to the prior gameplay yaw.
            var camera = Utils.GetMainCamera();
            return camera ? camera.transform.rotation : EyeRef(player).rotation;
        }
        internal static void RefreshEye(Player player) => UpdateEye(player);
        internal static void Begin(Player player, Quaternion previousCamera)
        { owner = player; from = previousCamera; began = Time.time; }
        internal static void Clear() => owner = null;

        // Camera and combat share m_eye. SetLookDir alone would snap the camera;
        // leaving look yaw untouched would turn a blocking player back immediately.
        // Scope a cosmetic eye rotation to the native camera calculation only, so
        // native collision/position logic sees the eased pose, then restore gameplay
        // facing even on exceptions. No input, attacks or target state are modified.
        [HarmonyPatch(typeof(GameCamera), "GetCameraPosition")]
        private static class CameraPose
        {
            private static void Prefix(out EyeState __state)
            {
                __state = default;
                if (!owner) return;
                var progress = (Time.time - began) / 0.18f;
                if (!PlayerAuthority.IsLocalOwner(owner) || !PlayerAuthority.IsWorldReady || owner.IsDead()
                    || owner.IsTeleporting() || owner.IsAttached() || owner.InCutscene() || progress >= 1) { Clear(); return; }
                var eye = EyeRef(owner);
                if (!eye) { Clear(); return; }
                __state = new EyeState { Eye = eye, Rotation = eye.rotation };
                eye.rotation = Quaternion.Slerp(from, eye.rotation, Mathf.SmoothStep(0, 1, progress));
            }
            private static Exception Finalizer(EyeState __state, Exception __exception)
            {
                if (__state.Eye) __state.Eye.rotation = __state.Rotation;
                return __exception;
            }
        }
        private struct EyeState { internal Transform Eye; internal Quaternion Rotation; }
    }
}
