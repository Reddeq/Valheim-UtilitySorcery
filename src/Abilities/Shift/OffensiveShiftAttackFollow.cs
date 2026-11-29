using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Local-only follow window opened right after the offensive-shift auto attack starts.
    // While the native attack animation plays it (1) gently pulls the player toward a
    // moving target through Character.AddRootMotion so the target stays in melee reach
    // until the hit lands, and (2) drives a spectral motion trail. The pull is interrupted
    // by player input; the window closes when the attack animation ends or the target is
    // lost. Movement uses the native root-motion channel and vanilla ZSyncTransform, so no
    // custom RPC is needed and only the local owner is moved.
    internal sealed class OffensiveShiftAttackFollow : MonoBehaviour
    {
        private static OffensiveShiftAttackFollow instance;
        private readonly AccessTools.FieldRef<Character, Rigidbody> body =
            AccessTools.FieldRefAccess<Character, Rigidbody>("m_body");
        private Player player;
        private Character target;
        private float reach;
        private bool magnet;
        private bool active;
        private bool seenAttack;
        private float started;
        private OffensiveShiftFollowInput input;
        private SpectralShiftTrail trail;
        // The animator needs a moment to enter the attack tag after StartAttack; do not
        // treat that startup gap as "attack finished".
        private const float StartGrace = 0.4f;
        private const float MaxDuration = 4f;

        // Lazily created on the local client only; a dedicated server never opens a window.
        internal static void Begin(Player owner, Character victim, float attackRange, bool magnetism, bool vfxEnabled)
        {
            if (!PlayerAuthority.IsLocalOwner(owner) || !PlayerAuthority.IsWorldReady || !victim || victim.IsDead()) return;
            if (!instance) instance = new GameObject("Offensive shift attack follow").AddComponent<OffensiveShiftAttackFollow>();
            instance.BeginInternal(owner, victim, attackRange, magnetism, vfxEnabled);
        }

        private void BeginInternal(Player owner, Character victim, float attackRange, bool magnetism, bool vfxEnabled)
        {
            player = owner;
            target = victim;
            reach = attackRange;
            magnet = magnetism;
            active = true;
            seenAttack = false;
            started = Time.unscaledTime;
            input = new OffensiveShiftFollowInput(ReadHeldButtons(), ZInput.GetJoyLeftStick());
            if (vfxEnabled && !ShiftVfxSystem.Headless)
            {
                if (!trail) trail = SpectralShiftTrail.Create();
                trail.Begin(owner);
            }
        }

        private void Update()
        {
            if (!active) return;
            float elapsed = Time.unscaledTime - started;
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || !target || target.IsDead() || player.IsDead() || player.IsTeleporting()
                || player.IsAttached() || player.InCutscene() || elapsed > MaxDuration)
            {
                End();
                return;
            }
            bool inAttack = player.InAttack();
            if (inAttack) seenAttack = true;
            if ((seenAttack && !inAttack) || (!seenAttack && elapsed > StartGrace))
            {
                End();
                return;
            }
            // Watch input even before the animator enters the attack tag.
            if (player.InDodge() || player.IsStaggering() || input.Interrupted(ReadHeldButtons(), ZInput.GetJoyLeftStick()))
            {
                End();
                return;
            }
            if (!inAttack || !magnet) return;
            var velocity = OffensiveShiftFollowRules.PullVelocity(player.transform.position, target.transform.position, reach);
            if (velocity.sqrMagnitude <= 0.0001f) return;
            var rigidbody = body(player);
            float vertical = rigidbody ? rigidbody.linearVelocity.y : 0f;
            player.AddRootMotion(OffensiveShiftFollowRules.RootMotionDelta(velocity, vertical));
        }

        // These are native bindings, not world-space movement (which also includes autorun
        // and rotates with the camera). GetButtonDown repeats for held direction keys.
        private static int ReadHeldButtons() =>
            (ZInput.GetButton("Forward") ? 1 << 0 : 0) |
            (ZInput.GetButton("Backward") ? 1 << 1 : 0) |
            (ZInput.GetButton("Left") ? 1 << 2 : 0) |
            (ZInput.GetButton("Right") ? 1 << 3 : 0) |
            (ZInput.GetButton("AutoRun") ? 1 << 4 : 0) |
            (ZInput.GetButton("Jump") ? 1 << 5 : 0) |
            (ZInput.GetButton("JoyJump") ? 1 << 6 : 0) |
            (ZInput.GetButton("Block") ? 1 << 7 : 0) |
            (ZInput.GetButton("JoyBlock") ? 1 << 8 : 0);

        private void End()
        {
            active = false;
            player = null;
            target = null;
            if (trail) trail.End();
        }

        private void OnDisable() => End();

        private void OnDestroy()
        {
            End();
            if (trail) { trail.Dispose(); trail = null; }
            instance = null;
        }

        internal static void Shutdown()
        {
            if (instance) { Destroy(instance.gameObject); instance = null; }
        }
    }
}
