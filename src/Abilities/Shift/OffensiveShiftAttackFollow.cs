using HarmonyLib;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    // Local-only follow window opened right after the offensive-shift auto attack starts.
    // While the native attack animation plays it (1) gently pulls the player toward a
    // moving target through bounded horizontal physics assistance so the target stays in melee reach
    // until the hit lands, and (2) drives a spectral motion trail. The pull is interrupted
    // by player input; the window closes when the attack animation ends or the target is
    // lost. Movement uses the local rigidbody and vanilla ZSyncTransform, so no
    // custom RPC is needed and only the local owner is moved.
    [DefaultExecutionOrder(1000)]
    internal sealed class OffensiveShiftAttackFollow : MonoBehaviour
    {
        private static OffensiveShiftAttackFollow instance;
        private readonly AccessTools.FieldRef<Character, Rigidbody> body =
            AccessTools.FieldRefAccess<Character, Rigidbody>("m_body");
        private static readonly AccessTools.FieldRef<Humanoid, Attack> CurrentAttack =
            AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
        private Attack automaticAttack;
        private Collider[] hitboxes;
        private ManualLogSource diagnostics;
        private bool hitResolved;
        private Player player;
        private Character target;
        private float reach;
        private bool magnet;
        private Vector3 assist;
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
        internal static void Begin(Player owner, Character victim, float attackRange, bool magnetism, bool vfxEnabled, ManualLogSource diagnostics)
        {
            if (!PlayerAuthority.IsLocalOwner(owner) || !PlayerAuthority.IsWorldReady || !victim || victim.IsDead()) return;
            if (!instance) instance = new GameObject("Offensive shift attack follow").AddComponent<OffensiveShiftAttackFollow>();
            instance.BeginInternal(owner, victim, attackRange, magnetism, vfxEnabled, diagnostics);
        }

        private void BeginInternal(Player owner, Character victim, float attackRange, bool magnetism, bool vfxEnabled, ManualLogSource diagnostics)
        {
            player = owner;
            automaticAttack = CurrentAttack(owner);
            hitboxes = OffensiveShiftGeometry.Collect(victim);
            this.diagnostics = diagnostics;
            hitResolved = false;
            target = victim;
            reach = attackRange;
            magnet = magnetism;
            assist = Vector3.zero;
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
        }

        private void FixedUpdate()
        {
            if (!active || !magnet || hitResolved) return;
            if (!PlayerAuthority.IsLocalOwner(player) || !PlayerAuthority.IsWorldReady
                || !target || target.IsDead() || target.IsTeleporting() || player.IsDead()
                || player.IsTeleporting() || player.IsAttached() || player.InCutscene()
                || player.InDodge() || player.IsStaggering() || Time.unscaledTime - started > MaxDuration
                || input.Interrupted(ReadHeldButtons(), ZInput.GetJoyLeftStick()))
            { End(); return; }
            if (!player.InAttack() && (seenAttack || Time.unscaledTime - started > StartGrace)) return;
            // Teleport clears the cached ground contact. Assist only after native
            // grounding, including the short pre-animation windup window.
            if (!player.IsOnGround()) { assist = Vector3.zero; return; }
            var rigidbody = body(player);
            var capsule = player.GetCollider();
            var targetCollider = target.GetCollider();
            if (!rigidbody || !capsule || !capsule.enabled || !targetCollider || !targetCollider.enabled)
            { magnet = false; return; }
            var geometry = new ShiftDestinationValidator(player, 45f);
            var center = geometry.Origin + geometry.CenterOffset;
            var surface = targetCollider.ClosestPoint(center);
            // Use the nearest actual strike-height hitbox for following, but
            // keep the physical collider checks before every movement write.
            var strikeOrigin = geometry.Origin + Vector3.up * (automaticAttack?.m_attackHeight ?? geometry.CenterOffset.y);
            if (OffensiveShiftGeometry.TryAttackPoint(hitboxes, strikeOrigin, out var point)) surface = point;
            if (!OffensiveShiftFollowRules.WithinFollowReach(center, surface, reach))
            { magnet = false; return; }
            assist = OffensiveShiftFollowRules.RampSurfacePull(assist, center, surface, reach, geometry.Radius, Time.fixedDeltaTime);
            var current = rigidbody.linearVelocity;
            var next = OffensiveShiftFollowRules.ApplyRampedAssist(current, assist);
            if ((next - current).sqrMagnitude <= 0.000001f) return;
            var travel = new Vector3(next.x, 0f, next.z) * Time.fixedDeltaTime;
            // Both the world-space step and relative movement of the target must
            // be clear. A blocked correction resets the ramp; the next tick may retry.
            if (!ClearStep(geometry, capsule, travel, null))
            { assist = Vector3.zero; return; }
            var targetBody = body(target);
            if (targetBody && !ClearStep(geometry, capsule, travel - targetBody.linearVelocity * Time.fixedDeltaTime, target))
            { assist = Vector3.zero; return; }
            rigidbody.linearVelocity = next;
        }

        // Called from the existing native melee/area prefix, immediately
        // before hit detection, not from a guessed animation timing.
        internal static void AlignAtHit(Attack attack, Player owner)
        {
            if (!instance || !instance.active || !instance.magnet || instance.hitResolved
                || instance.player != owner || !ReferenceEquals(instance.automaticAttack, attack)) return;
            instance.hitResolved = true;
            if (!PlayerAuthority.IsLocalOwner(owner) || !PlayerAuthority.IsWorldReady
                || !instance.target || instance.target.IsDead() || instance.target.IsTeleporting()
                || owner.IsDead() || owner.IsTeleporting() || owner.IsAttached() || owner.InCutscene()
                || owner.InDodge() || owner.IsStaggering() || Time.unscaledTime - instance.started > MaxDuration
                || instance.input.Interrupted(ReadHeldButtons(), ZInput.GetJoyLeftStick())) return;
            var origin = owner.transform.position + Vector3.up * attack.m_attackHeight;
            if (!OffensiveShiftGeometry.TryAttackPoint(instance.hitboxes, origin, out var point))
            { instance.diagnostics?.LogInfo("[Offensive Shift] no strike-height hitbox at swing"); return; }
            var direction = OffensiveShiftRules.HorizontalAim(origin, point);
            var yaw = Vector3.Angle(owner.transform.forward, direction);
            var distance = Vector3.Distance(origin, point);
            // Do not turn the player around to chase an escaping enemy, or
            // force a hit when the actual native reach/obstructions disallow it.
            var aligned = direction.sqrMagnitude > 0.0001f && yaw <= 75f
                && OffensiveShiftFollowRules.WithinFollowReach(origin, point, instance.reach);
            if (aligned)
            {
                var rigidbody = instance.body(owner);
                if (rigidbody)
                {
                    var rotation = Quaternion.LookRotation(direction);
                    rigidbody.rotation = rotation;
                    owner.transform.rotation = rotation;
                    owner.SetLookDir(direction);
                    OffensiveShiftFacing.RefreshEye(owner);
                }
            }
            instance.diagnostics?.LogInfo($"[Offensive Shift] target={instance.target.gameObject.name}, strike surface={distance:F2}m, weapon reach={instance.reach:F2}m, yaw={yaw:F1}, aligned={aligned}");
        }

        private static bool ClearStep(ShiftDestinationValidator geometry, CapsuleCollider capsule, Vector3 travel, Character onlyTarget)
        {
            var center = geometry.Origin + geometry.CenterOffset;
            var top = center + Vector3.up * geometry.HalfSegment;
            var bottom = center - Vector3.up * geometry.HalfSegment;
            var radius = onlyTarget ? geometry.Radius : Mathf.Max(0.01f, geometry.Radius - geometry.Skin);
            bool Blocks(Collider other) => !geometry.IsSelf(other) && !Physics.GetIgnoreCollision(capsule, other)
                && (!onlyTarget || other.GetComponentInParent<Character>() == onlyTarget);
            if (travel.sqrMagnitude > 0.000001f)
                foreach (var hit in Physics.CapsuleCastAll(top, bottom, radius, travel.normalized, travel.magnitude,
                             geometry.BlockingMask, QueryTriggerInteraction.Ignore))
                    if (Blocks(hit.collider)) return false;
            foreach (var other in Physics.OverlapCapsule(top + travel, bottom + travel, radius,
                         geometry.BlockingMask, QueryTriggerInteraction.Ignore))
                if (Blocks(other)) return false;
            return true;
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
            assist = Vector3.zero;
            player = null;
            target = null;
            automaticAttack = null;
            hitboxes = null;
            diagnostics = null;
            hitResolved = false;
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
