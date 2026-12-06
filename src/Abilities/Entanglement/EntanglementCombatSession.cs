using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    // Runtime owner-only coordinator. Combat casts are separate from world
    // selection sessions, but share the ordinary concentration transaction.
    internal sealed class EntanglementCombatSession : IAbilitySession
    {
        private const float Delay = .2f, MergeSeconds = .12f, MaxSeconds = 12f;
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo CurrentAttack = typeof(Humanoid).GetField("m_currentAttack", Flags);
        private static readonly FieldInfo Chain = typeof(Attack).GetField("m_currentAttackCainLevel", Flags);
        private static readonly FieldInfo AnimEvent = typeof(Attack).GetField("m_animEvent", Flags);
        private static readonly FieldInfo NativeAnimator = typeof(CharacterAnimEvent).GetField("m_animator", Flags);
        private static readonly FieldInfo Character = typeof(Attack).GetField("m_character", Flags);
        private static readonly FieldInfo Secondary = typeof(Humanoid).GetField("m_currentAttackIsSecondary", Flags);
        private static readonly FieldInfo Weapon = typeof(Attack).GetField("m_weapon", Flags);
        private static readonly FieldInfo Aborted = typeof(Attack).GetField("m_abortAttack", Flags);
        private static readonly FieldInfo Done = typeof(Attack).GetField("m_attackDone", Flags);
        private static readonly FieldInfo Hand = typeof(VisEquipment).GetField("m_rightHand", Flags);
        private sealed class Receipt { internal bool Hit, Consumed; internal float FirstHitTime; }
        private static readonly ConditionalWeakTable<Attack, Receipt> Receipts = new ConditionalWeakTable<Attack, Receipt>();
        private static Harmony hooks;
        private static EntanglementCombatSession running;
        private static readonly MethodInfo NativeStart = typeof(Humanoid).GetMethod("StartAttack", Flags, null,
            new[] { typeof(Character), typeof(bool) }, null);
        private static long serial;
        private readonly AbilityContext context;
        private readonly ManualLogSource log;
        private readonly Func<bool> enabled;
        private readonly ItemDrop.ItemData carrier, inactive;
        private string token;
        private bool wearSaved;
        private readonly EntanglementAttackTimeline timeline;
        private readonly EntanglementPhantomVisual visual;
        private readonly EntanglementNativeMelee.Strike strike = new EntanglementNativeMelee.Strike();
        private readonly EntanglementTransformState state = new EntanglementTransformState();
        private readonly Quaternion rotation;
        private readonly Guid id;
        private float elapsed, merged;
        private bool started, ended, phantomFinished, boundaryLogged;
        internal bool Finished { get; private set; }

        internal static bool ContractAvailable => CurrentAttack?.FieldType == typeof(Attack)
            && Secondary?.FieldType == typeof(bool) && Weapon?.FieldType == typeof(ItemDrop.ItemData)
            && Aborted?.FieldType == typeof(bool) && Done?.FieldType == typeof(bool)
            && NativeStart?.ReturnType == typeof(bool) && Hand?.FieldType == typeof(Transform) && Chain?.FieldType == typeof(int) && Character?.FieldType == typeof(Humanoid);

        internal static void Install(ManualLogSource log)
        {
            if (hooks != null || !ContractAvailable) return;
            var method = typeof(Attack).GetMethod("OnAttackTrigger", Flags, null, Type.EmptyTypes, null);
            if (method == null) return;
            var h = new Harmony(ModConstants.PluginGuid + ".entanglement.window");
            try
            {
                h.Patch(method, prefix: new HarmonyMethod(typeof(EntanglementCombatSession), nameof(MarkHit)));
                h.Patch(NativeStart, prefix: new HarmonyMethod(typeof(EntanglementCombatSession), nameof(BeforeStartAttack)));
                hooks = h;
                log.LogInfo("[Entanglement] Independent phantom and combo handover hooks installed.");
            }
            catch (Exception e) { h.UnpatchSelf(); log.LogError("[Entanglement] Attack window unavailable: " + e); }
        }
        internal static void Uninstall()
        {
            running?.End(); running = null;
            hooks?.UnpatchSelf(); hooks = null; EntanglementAttackTimeline.ClearObservations();
        }
        // Allow ordinary chains without interference until the detached
        // attack is fully over. Reserve the next natural equip-safe gap by
        // deferring new native attack starts, never stopping the current one.
        // Held attack input remains entirely native; no release or synthetic
        // attack is required to resume once the form switch is complete.
        internal static bool DeferNextAttack(bool phantomDone, bool ended, bool committed) =>
            phantomDone && !ended && !committed;

        private static bool BeforeStartAttack(Humanoid __instance, ref bool __result)
        {
            var session = running;
            if (session == null || !ReferenceEquals(__instance, session.context.Player)
                || !DeferNextAttack(session.phantomFinished, session.ended, session.Finished)
                || !session.enabled() || !CanContinue(session.context.Player) || !session.ItemValid) return true;
            if (!session.boundaryLogged)
            {
                session.boundaryLogged = true;
                session.log.LogInfo("[Entanglement] Deferring next combo start for pending form handover.");
            }
            __result = false;
            return false;
        }

        private static void MarkHit(Attack __instance)
        {
            if (!(Character.GetValue(__instance) is Player player) || !PlayerAuthority.IsLocalOwner(player)) return;
            var receipt = Receipts.GetValue(__instance, _ => new Receipt());
            if (!receipt.Hit) { receipt.Hit = true; receipt.FirstHitTime = Time.time; }
            if (!ReferenceEquals(Active(player), __instance) || (bool)Secondary.GetValue(player)) return;
            try
            {
                EntanglementAttackTimeline.Observe(AnimatorFor(player, __instance), __instance, (int)Chain.GetValue(__instance), AbilityEffectEvents.Log);
            }
            catch (Exception e) { AbilityEffectEvents.Log?.LogDebug("[Entanglement] Clip observation skipped: " + e.Message); }
        }
        private static Attack Active(Player player) => CurrentAttack?.GetValue(player) as Attack;
        internal static bool CanContinue(Player player) => EntanglementDebugOperations.CanUsePair(player, allowAttack: true)
            && AbilityInputState.CanInteract(player) && !player.InDodge();
        internal static Animator AnimatorFor(Player player, Attack attack = null)
        {
            if (attack != null && AnimEvent?.GetValue(attack) is CharacterAnimEvent events
                && events && NativeAnimator?.GetValue(events) is Animator animator && animator) return animator;
            var native = player ? player.GetComponentInChildren<CharacterAnimEvent>(true) : null;
            if (native && NativeAnimator?.GetValue(native) is Animator fallback && fallback) return fallback;
            var visual = player ? player.GetVisual() : null;
            return visual ? visual.GetComponentInChildren<Animator>(true) : null;
        }

        internal static bool WithinWindow(bool consumed) => !consumed;

        internal static string Rejection(Player player)
        {
            if (hooks == null) return "native attack-window hook unavailable";
            if (EntanglementNativeMelee.Current?.Ready != true) return "native melee hook unavailable";
            if (!CanContinue(player)) return "owner/state/solo gate";
            if (!player.InAttack()) return "not in native attack animation";
            if (player.LeftItem != null) return "off-hand occupied";
            var attack = Active(player);
            if (attack == null) return "no current native attack";
            if ((bool)Aborted.GetValue(attack)) return "native attack aborted";
            if ((bool)Done.GetValue(attack)) return "native attack finished";
            if (!ReferenceEquals(Weapon.GetValue(attack), player.RightItem)) return "native weapon differs from equipped item";
            // The real player executes their attack normally. Permit any
            // ongoing native attack, including recovery and secondary swings.
            var receipt = Receipts.GetValue(attack, _ => new Receipt());
            if (!WithinWindow(receipt.Consumed)) return "this swing was already used";
            return null;
        }

        internal static bool CanBegin(Player player) => Rejection(player) == null;

        internal static EntanglementCombatSession TryCreate(AbilityContext context, ManualLogSource log, Func<bool> enabled)
        {
            var player = context.Player;
            if (!enabled() || (running != null && !running.ended && !running.Finished)) return null;
            var rejection = Rejection(player);
            if (rejection != null) { log.LogInfo("[Entanglement] Combat rejected: " + rejection); return null; }
            var attack = Active(player);
            var carrier = player.RightItem;
            if (!EntanglementItemPreparation.TryPrepareInactive(carrier, EntanglementDebugOperations.ResolvePrefab,
                EntanglementDebugOperations.AllowedPrefab, out var inactive, out var token)
                ) { log.LogInfo("[Entanglement] Combat rejected: missing or invalid pair metadata"); return null; }
            var unsupported = EntanglementNativeMelee.UnsupportedReason(inactive.m_shared.m_attack);
            if (unsupported != null) { log.LogInfo("[Entanglement] Combat rejected: inactive " + inactive.m_dropPrefab.name + ": " + unsupported); return null; }
            if (inactive.m_shared.m_useDurability && inactive.m_durability <= 0f)
            { log.LogInfo("[Entanglement] Combat rejected: inactive weapon broken"); return null; }
            var gear = player.GetComponentInChildren<VisEquipment>(true);
            var animator = AnimatorFor(player, attack);
            var hand = gear ? Hand.GetValue(gear) as Transform : null;
            var model = inactive.m_dropPrefab.transform.Find("attach");
            var timeline = EntanglementAttackTimeline.Resolve(animator, inactive.m_shared.m_attack);
            if (timeline == null || !hand || !model)
            {
                log.LogWarning("[Entanglement] Cannot resolve exact clip/model: "
                    + EntanglementAttackTimeline.Trigger(inactive.m_shared.m_attack) + " / " + inactive.m_dropPrefab.name
                    + "; animator=" + (animator ? animator.name : "(missing)") + "; hand=" + (hand ? hand.name : "(missing)")
                    + "; attach=" + (model ? model.name : "(missing)"));
                EntanglementAttackTimeline.LogCandidates(animator, log);
                return null;
            }
            var visual = EntanglementPhantomVisual.Create(player, animator, hand, model, timeline.Clip);
            if (visual == null) { log.LogInfo("[Entanglement] Combat rejected: isolated visual rig unavailable"); return null; }
            try
            {
                if (!CanBegin(player) || !ReferenceEquals(Active(player), attack)) { visual.Dispose(); return null; }
                var session = new EntanglementCombatSession(context, log, enabled, carrier, inactive, token, timeline, visual);
                Receipts.GetValue(attack, _ => new Receipt()).Consumed = true;
                running = session;
                log.LogInfo("[Entanglement] Combat started: " + carrier.m_dropPrefab.name + " -> " + inactive.m_dropPrefab.name
                    + "; clip=" + timeline.Clip.name + "; hit=" + timeline.HitAt);
                return session;
            }
            catch { visual.Dispose(); throw; }
        }

        private EntanglementCombatSession(AbilityContext context, ManualLogSource log, Func<bool> enabled,
            ItemDrop.ItemData carrier, ItemDrop.ItemData inactive, string token,
            EntanglementAttackTimeline timeline, EntanglementPhantomVisual visual)
        {
            this.context = context; this.log = log; this.enabled = enabled;
            this.carrier = carrier; this.inactive = inactive; this.token = token;
            this.timeline = timeline; this.visual = visual;
            rotation = context.Player.transform.rotation;
            if (!state.TryBegin(true, ++serial, true, out id)) throw new InvalidOperationException("Invalid combat start");
            Place(0);
        }

        public string AbilityId => AbilityIds.Entanglement;
        public bool CapturesScroll => false;
        private bool ItemValid => ReferenceEquals(context.Player.RightItem, carrier)
            && context.Player.LeftItem == null && context.Player.GetInventory().ContainsItem(carrier)
            && EntanglementItemPreparation.MatchesPairToken(carrier, token)
            && (!carrier.m_shared.m_useDurability || carrier.m_durability > 0f);
        private void Place(float merge)
        {
            var player = context.Player;
            var offset = rotation * Vector3.right * .7f * (1f - merge);
            visual.Place(player.transform.position + offset, rotation, merge);
            EntanglementVisualNetwork.Publish(player, id, inactive.m_dropPrefab.name, timeline.Clip.name,
                timeline.Position, merge, rotation.eulerAngles.y);
        }

        public AbilityResult FixedTick(float deltaTime)
        {
            if (ended || !enabled() || !CanContinue(context.Player) || !ItemValid || !visual.Alive
                || elapsed > MaxSeconds)
                return AbilityResult.Failed(AbilityFailure.PlayerUnavailable);
            // The initiating Attack instance is only a one-use receipt.
            // New attacks, combo transitions, or normal Stop() calls on it
            // are NOT lifetime boundaries for the independent phantom.
            elapsed += deltaTime;
            if (state.Phase == EntanglementTransformPhase.PhantomAttack && !phantomFinished)
            {
                Place(0);
                if (elapsed < Delay) return AbilityResult.Succeeded();
                if (!started) { started = state.TryStartPhantom(id); if (!started) return AbilityResult.Failed(AbilityFailure.Rejected); }
                var time = timeline.Advance(Math.Min(deltaTime, elapsed - Delay));
                if (!visual.Sample(time)) return AbilityResult.Failed(AbilityFailure.Rejected);
                if (!strike.Claimed && time >= timeline.HitAt)
                {
                    if (!EntanglementItemPreparation.MatchesPairToken(carrier, token) || !visual.Sample(timeline.HitAt))
                        return AbilityResult.Failed(AbilityFailure.Rejected);
                    var template = inactive.m_shared.m_attack;
                    var origin = visual.Geometry;
                    if (!string.IsNullOrEmpty(template.m_attackOriginJoint))
                    {
                        var originalOrigin = Utils.FindChild(context.Player.GetVisual().transform, template.m_attackOriginJoint);
                        if (originalOrigin) origin = visual.Bone(originalOrigin);
                        else origin = null;
                        if (!origin) return AbilityResult.Failed(AbilityFailure.Rejected);
                    }
                    var applied = false;
                    try { applied = EntanglementNativeMelee.Current?.Execute(strike, context.Player, inactive, visual.Geometry, origin) == true; }
                    finally
                    {
                        if (strike.Claimed)
                        {
                            wearSaved = EntanglementItemPreparation.TryRecordInactiveWear(carrier, inactive, token, out var updated);
                            if (wearSaved)
                            {
                                token = updated;
                                // A hit can change the inactive form even when a
                                // later interruption prevents the weapon swap.
                                EntanglementDebugOperations.NotifyInventory(context.Player, carrier, log);
                            }
                            if (!wearSaved) log.LogError("[Entanglement] Native strike claimed but inactive wear receipt could not be persisted.");
                        }
                    }
                    if (!applied || !wearSaved || !visual.Sample(time)) return AbilityResult.Failed(AbilityFailure.Rejected);
                    log.LogInfo("[Entanglement] Phantom strike resolved; inactive wear=" + inactive.m_durability);
                }
                if (time >= timeline.Clip.length && strike.Claimed)
                {
                    phantomFinished = state.TryFinishPhantomAttack(id);
                    if (phantomFinished) log.LogInfo("[Entanglement] Phantom attack finished; waiting for current player swing to end.");
                }
            }
            if (phantomFinished && state.Phase == EntanglementTransformPhase.PhantomAttack)
            {
                Place(0);
                // Only report the player finished after the phantom is done.
                // A gap earlier in the combo is not permission to switch.
                if (!context.Player.InAttack()) state.TryFinishPlayerAttack(id);
            }
            if (state.Phase == EntanglementTransformPhase.Merging)
            {
                if (context.Player.InAttack()) return AbilityResult.Succeeded();
                merged = Math.Min(MergeSeconds, merged + deltaTime);
                Place(merged / MergeSeconds);
                if (merged >= MergeSeconds)
                {
                    if (!state.TryClaimSwitch(id)) return AbilityResult.Failed(AbilityFailure.Rejected);
                    try
                    {
                        if (!ItemValid || !EntanglementDebugOperations.Swap(context.Player, log, expectedToken: token))
                            return AbilityResult.Failed(AbilityFailure.Rejected);
                        Finished = true;
                        log.LogInfo("[Entanglement] Combo handover committed; native attack input released.");
                    }
                    finally { state.TryComplete(id); }
                }
            }
            return AbilityResult.Succeeded();
        }

        public void Scroll(float direction) { }
        public void End()
        {
            if (ended) return;
            ended = true;
            if (ReferenceEquals(running, this)) running = null;
            EntanglementVisualNetwork.Clear(context.Player, id);
            state.TryCancel(id); visual.Dispose();
            if (!Finished) log.LogInfo("[Entanglement] Combat cancelled; strike claimed=" + strike.Claimed + "; wear saved=" + wearSaved);
        }
    }
}
