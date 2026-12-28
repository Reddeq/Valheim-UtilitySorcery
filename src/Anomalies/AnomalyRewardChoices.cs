using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Local presentation of the character's persisted one-use offer. It has
    // no world collider or networked prefab, just like the private anomaly.
    internal sealed class AnomalyRewardChoices : IDisposable
    {
        internal const float HalfSpacing = .92f, InteractionRange = 3f, AimRadius = .53f;
        private const float RenderRange = 35f, RecoveryRange = 200f;
        private static readonly int Obstacles = LayerMask.GetMask("terrain", "static_solid", "piece", "Default");
        private readonly Transform parent;
        private readonly SorceryPersistence persistence;
        private readonly AbilityRegistry abilities;
        private readonly SorceryEffectRegistry effects;
        private readonly TranceAssetRegistry assets;
        private readonly AnomalyRuneStudyFx study;
        private readonly ConfigEntry<bool> reduce;
        private readonly ManualLogSource log;
        private readonly AnomalyRewardRuneVisual[] visuals = new AnomalyRewardRuneVisual[2];
        private readonly bool[] eligible = new bool[2];
        private AnomalyOfferState offer;
        private float revealAt, nextRecovery, nextWarning;
        private bool reveal;
        internal bool HasOffer => offer != null;
        internal AnomalyRewardChoices(Transform parent, SorceryPersistence persistence, AbilityRegistry abilities,
            SorceryEffectRegistry effects, ConfigFile config, ManualLogSource log)
        {
            this.parent = parent; this.persistence = persistence; this.abilities = abilities; this.effects = effects; this.log = log;
            assets = new TranceAssetRegistry(log, effects);
            study = new AnomalyRuneStudyFx(parent, log, config);
            reduce = ConfigBindings.ReduceScreenEffects(config);
        }

        internal static Vector3 Center(AnomalyOfferState value) => new Vector3(value.x, value.y, value.z);
        private static Vector3 Right(AnomalyOfferState value) => new Vector3(value.rightX, 0, value.rightZ);
        internal static Vector3 Side(Vector3 center, Vector3 right, int count, int index)
            => count == 1 ? center : center + right * (index == 0 ? -HalfSpacing : HalfSpacing);

        private static Vector3 Horizontal(Vector3 value, Vector3 fallback)
        {
            value.y = 0;
            return value.sqrMagnitude > .001f && OdinCircleSelection.Finite(value) ? value.normalized : fallback;
        }
        private static bool ClearPoint(Vector3 point)
            => OdinCircleSelection.Finite(point) && !Physics.CheckSphere(point, AnomalyRewardStone.Clearance, Obstacles, QueryTriggerInteraction.Ignore);

        // Orient the pair across the view from the moment of capture. Try
        // alternative angles and a small rise if terrain overlaps the rift.
        // On recovery, use a nearby safe position without creating new offers.
        internal static bool FindPlacement(Player player, Vector3 point, out Vector3 center, out Vector3 right)
        {
            center = point;
            right = Horizontal(GameCamera.instance ? GameCamera.instance.transform.right : player.transform.right, Vector3.right);
            Vector3 initial = right;
            var near = player.transform.position + Vector3.up*1.35f
                + Horizontal(player.transform.forward, Vector3.forward)*1.5f;
            foreach (var basis in new[] { point, near })
                for (int height = 0; height < 3; height++)
                    for (int rotation = 0; rotation < 6; rotation++)
                    {
                        var candidate = basis + Vector3.up*(height*.38f);
                        var axis = Quaternion.Euler(0, rotation*30f, 0)*initial;
                        if (!ClearPoint(candidate) || !ClearPoint(Side(candidate, axis, 2, 0))
                            || !ClearPoint(Side(candidate, axis, 2, 1))) continue;
                        center = candidate; right = axis; return true;
                    }
            return false;
        }

        internal void Refresh(Player player, PlayerSorceryData data)
        {
            var next = data?.pendingAnomalyOffer;
            if (next == null)
            {
                ClearVisuals(); offer = null; return;
            }
            bool first = AnomalyRewardService.Eligible(data, next.options[0]);
            bool second = next.options.Count == 2 && AnomalyRewardService.Eligible(data, next.options[1]);
            if (!first && !second)
            {
                // A debug grant/revoke or catalog change may invalidate both
                // options. Never strand the character behind a dead offer.
                bool discarded = persistence.Update(player, value => AnomalyRewardService.ClearUnavailable(value, next.receipt));
                ClearVisuals(); offer = discarded ? null : next; eligible[0] = eligible[1] = false; return;
            }
            if (offer == null || offer.receipt != next.receipt || offer.world != next.world
                || Center(offer) != Center(next) || Right(offer) != Right(next)
                || eligible[0] != first || eligible[1] != second) ClearVisuals();
            offer = next; eligible[0] = first; eligible[1] = second;
        }

        private Vector3 SlotPosition(int index)
        {
            int count = eligible[0] && eligible[1] ? 2 : 1;
            return Side(Center(offer), Right(offer), count, index);
        }
        private Color Tint(AnomalyOfferOption option) => effects.Resolve(option.ability)?.Primary ?? Color.white;
        private string Name(AnomalyOfferOption option)
        {
            if (abilities.TryGet(option.ability, out var ability))
            {
                if (option.modifier == null) return ability.Definition.NameToken;
                foreach (var parameter in ability.Definition.Parameters)
                    if (parameter.Id == option.modifier) return parameter.NameToken;
            }
            return option.modifier ?? option.ability;
        }

        internal void Tick(Player player, long world, bool canReveal, bool canInteract)
        {
            study.Tick(player);
            reveal = false;
            if (offer == null || !player || player.IsDead() || player.IsTeleporting()
                || player.InCutscene() || OdinAwakeningEncounter.IsEncounterActive || !canReveal)
            { ClearVisuals(); return; }
            try
            {
                float now = Time.unscaledTime;
                if (!eligible[0] && !eligible[1])
                {
                    if (now >= nextRecovery)
                    {
                        nextRecovery=now+1f;
                        if (persistence.Update(player,value=>AnomalyRewardService.ClearUnavailable(value,offer.receipt))) offer=null;
                    }
                    return;
                }
                float distance = OdinCircleSelection.Distance(player.transform.position, Center(offer));
                // Keep the offer at its original site. Recover the exact same
                // choices if the player switches worlds, dies far away or leaves.
                // No reroll and no additional hunt on relocation.
                if (offer.world != world || distance > RecoveryRange
                    || distance < 8f && ((eligible[0] && !ClearPoint(SlotPosition(0))) || (eligible[1] && !ClearPoint(SlotPosition(1)))))
                {
                    ClearVisuals();
                    if (now >= nextRecovery)
                    {
                        nextRecovery = now + 1f;
                        var near = player.transform.position + Vector3.up*1.35f
                            + Horizontal(player.transform.forward, Vector3.forward)*1.5f;
                        var origin = offer.world == world && distance < 8f ? Center(offer) : near;
                        if (FindPlacement(player, origin, out var center, out var right))
                        {
                            var receipt = offer.receipt;
                            if (persistence.Update(player, value => AnomalyRewardService.Relocate(value, receipt, world, center, right)))
                                Refresh(player, persistence.Snapshot(player));
                        }
                    }
                    return;
                }
                if (distance > RenderRange) { ClearVisuals(); return; }
                if (revealAt <= 0f) revealAt = now;
                float age = Mathf.Max(0f, now-revealAt);
                for (int index = 0; index < visuals.Length; index++)
                {
                    if (!eligible[index]) continue;
                    if (visuals[index] == null)
                    {
                        var option = offer.options[index];
                        var icon = option.modifier == null ? assets.Rune(option.ability)
                            : assets.Modifier(option.ability, option.modifier) ?? assets.Rune(option.ability);
                        visuals[index] = new AnomalyRewardRuneVisual(parent, log, icon, Tint(option), index);
                    }
                }
                reveal = canInteract && age >= .32f;
                int hovered = Target(player);
                for (int index = 0; index < visuals.Length; index++)
                    visuals[index]?.Tick(SlotPosition(index), age, hovered == index, reduce.Value);
            }
            catch (Exception error)
            {
                ClearVisuals();
                if (Time.unscaledTime >= nextWarning)
                {
                    nextWarning = Time.unscaledTime + 10f;
                    log.LogWarning("Anomaly rune presentation interrupted; saved offer retained: " + error);
                }
            }
        }

        // Target exactly one rune, using the same real center for prompt and
        // Use input. No invisible interaction through walls, no collider.
        private int Target(Player player)
        {
            if (!reveal || offer == null || !player || !GameCamera.instance || player.IsTeleporting()
                || player.InCutscene() || !Input.SorceryInput.AllowsWorldInteraction || Input.SorceryInput.CapturesHeldInteraction) return -1;
            int best = -1;
            float bestDistance = AimRadius;
            var camera = GameCamera.instance.transform;
            for (int i = 0; i < visuals.Length; i++)
            {
                if (!eligible[i] || visuals[i] == null || !visuals[i].Visible) continue;
                var point = visuals[i].Position;
                if (!OdinCircleSelection.Finite(point)
                    || Vector3.Distance(player.transform.position + Vector3.up, point) > InteractionRange) continue;
                var delta = point-camera.position;
                float depth = Vector3.Dot(delta, camera.forward);
                if (depth <= 0f) continue;
                float distance = (delta-camera.forward*depth).magnitude;
                if (distance >= bestDistance || Physics.Linecast(camera.position, point, Obstacles, QueryTriggerInteraction.Ignore)) continue;
                best = i; bestDistance = distance;
            }
            return best;
        }

        internal bool TryHover(Player player, out string name)
        {
            name = null;
            int slot = Target(player);
            if (slot < 0) return false;
            name = Name(offer.options[slot]);
            return true;
        }

        internal bool TryLearn(Player player)
        {
            int slot = Target(player);
            if (slot < 0) return false;
            var receipt = offer.receipt;
            var from = visuals[slot].Position;
            int other = 1 - slot;
            // Capture both actual floating positions BEFORE consuming the offer.
            // A single eligible rune has no rejected apparition to disperse.
            Vector3? rejected = eligible[other] && visuals[other]?.Visible == true ? visuals[other].Position : (Vector3?)null;
            Color rejectedTint = rejected.HasValue ? Tint(offer.options[other]) : Color.white;
            AnomalyOfferOption option = null;
            if (!persistence.Update(player, value => AnomalyRewardService.Learn(value, receipt, slot, out option)))
                return true; // Consume the targeted press but keep the choices on a failed write.
            ClearVisuals(); offer = null;
            // Presentation follows the successful transaction; it cannot grant
            // another ability, suppress receipt persistence or resurrect runes.
            try
            {
                study.Play(player, from, Tint(option), rejected, rejectedTint);
                if (MessageHud.instance)
                    player.Message(MessageHud.MessageType.Center,
                        SorceryLocalization.Format(SorceryLocalizationKeys.Messages.AnomalyDiscovery, SorceryLocalization.Translate(Name(option))));
            }
            catch (Exception error) { log.LogWarning("Anomaly study presentation failed: " + error); }
            return true;
        }

        private void ClearVisuals()
        {
            reveal = false; revealAt = 0f;
            for (int i = 0; i < visuals.Length; i++) { visuals[i]?.Dispose(); visuals[i] = null; }
        }
        internal void Suspend() { ClearVisuals(); offer = null; nextRecovery = 0f; study.Tick(null); }
        public void Dispose() { Suspend(); study.Dispose(); assets.Dispose(); }
    }
}
