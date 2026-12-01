using System;
using System.Collections.Generic;
using BepInEx.Logging;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class LivingRagdollProfile
    {
        internal readonly GameObject Prefab;
        internal readonly int LimbCount;
        internal readonly float Scale, MaxOffset, RecoveryDuration, KnockdownDuration;
        internal readonly string Source;
        internal readonly ProceduralRagdollBuilder.Plan Procedural;
        internal LivingRagdollProfile(GameObject prefab, int limbs, float extent, string source, ProceduralRagdollBuilder.Plan procedural = null)
        {
            Prefab = prefab; LimbCount = limbs; Source = source; Procedural = procedural;
            Scale = LivingRagdollRules.SizeScale(extent);
            MaxOffset = LivingRagdollRules.ProfileOffset(extent, procedural?.IsSerpentine == true
                || procedural?.IsFrostTroll == true || procedural?.IsGjall == true);
            RecoveryDuration = LivingRagdollRules.RecoverySeconds(Scale);
            KnockdownDuration = LivingRagdollRules.KnockdownSeconds(procedural?.IsFrostTroll == true || procedural?.IsGjall == true);
        }
    }

    // One deterministic, world-scoped resolver shared by server, owner and
    // observer. Never invoke death effects or instantiate candidates to inspect them.
    internal static class LivingRagdollRegistry
    {
        private sealed class Entry
        {
            internal LivingRagdollProfile Profile;
            internal string Reason;
        }
        private static readonly Dictionary<GameObject, Entry> entries = new Dictionary<GameObject, Entry>();
        private static ZNetScene scene;
        private static ManualLogSource log;
        private static bool scanned;
        internal static void Clear() { entries.Clear(); scene = null; log = null; scanned = false; }

        internal static void Scan(ManualLogSource logger)
        {
            if (!ZNetScene.instance) return;
            if (scene != ZNetScene.instance) { Clear(); scene = ZNetScene.instance; }
            log = logger;
            if (scanned) return;
            scanned = true;
            var count = 0; var native = 0; var procedural = 0;
            foreach (var prefab in scene.m_prefabs)
            {
                if (!prefab) continue;
                var character = prefab.GetComponent<Character>();
                if (!character || character is Player || character.m_faction == Character.Faction.Boss
                    || !prefab.GetComponent<MonsterAI>()) continue;
                count++;
                var profile = Resolve(prefab);
                if (profile != null)
                {
                    if (profile.Procedural != null) procedural++;
                    else native++;
                }
            }
            log?.LogInfo("[LivingRagdollRegistry] catalogue: " + (native + procedural) + "/" + count
                + " potential hostile MonsterAI prefabs compatible; native=" + native
                + "; procedural=" + procedural + "; fallback=" + (count - native - procedural)
                + " (actual cast restrictions unchanged)");
        }

        internal static LivingRagdollProfile Resolve(GameObject creature)
        {
            if (!creature || !ZNetScene.instance) return null;
            if (scene != ZNetScene.instance) { var logger = log; Clear(); scene = ZNetScene.instance; log = logger; }
            if (!entries.TryGetValue(creature, out var entry))
            {
                try { entry = Discover(creature); }
                catch (Exception error) { entry = new Entry { Reason = "inspection failed: " + error.Message }; }
                entries.Add(creature, entry);
                var profile = entry.Profile;
                log?.LogInfo("[LivingRagdollRegistry] " + creature.name + " -> "
                    + (profile == null ? "fallback: " + entry.Reason
                        : profile.Prefab.name + "; source=" + profile.Source + "; limbs=" + profile.LimbCount
                        + "; scale=" + profile.Scale + "; recovery=" + profile.RecoveryDuration));
                if (profile?.Procedural != null)
                {
                    var roles = new List<string>();
                    foreach (var segment in profile.Procedural.Segments) roles.Add(segment.Bone.name);
                    log?.LogInfo("[LivingRagdollRegistry] procedural anatomy " + creature.name + ": " + string.Join(", ", roles));
                }
            }
            return entry.Profile;
        }

        private static Entry Discover(GameObject creature)
        {
            // Hen is domesticated livestock, not a supported ragdoll target.
            // Keep the catalogue denominator stable and report intentional exclusion.
            if (creature.name == "Hen")
                return new Entry { Reason = "domesticated Hen intentionally excluded" };
            var character = creature.GetComponent<Character>();
            if (!character || character is Player || character.m_faction == Character.Faction.Boss
                || !creature.GetComponent<MonsterAI>())
                return new Entry { Reason = "not eligible MonsterAI" };
            var candidates = new List<GameObject>();
            var known = LivingRagdollRules.Prefab(creature.name);
            if (known != null)
            {
                var explicitPrefab = scene.GetPrefab(known);
                if (TryProfile(explicitPrefab, "tested mapping", out var explicitProfile, out _))
                    return new Entry { Profile = explicitProfile };
            }
            var effects = character.m_deathEffects;
            if (effects != null && effects.m_effectPrefabs != null)
                foreach (var effect in effects.m_effectPrefabs)
                {
                    if (!effect.m_enabled || !effect.m_prefab) continue;
                    // Use the registered native prefab, not a nested FX object.
                    var prefab = scene.GetPrefab(effect.m_prefab.name);
                    if (prefab && prefab.GetComponentInChildren<Ragdoll>(true) && !candidates.Contains(prefab))
                        candidates.Add(prefab);
                }
            if (candidates.Count > 1) return TryProcedural(creature, "ambiguous native death ragdolls");
            if (candidates.Count == 1)
            {
                if (TryProfile(candidates[0], "death effect", out var profile, out var reason))
                    return new Entry { Profile = profile };
                return TryProcedural(creature, reason);
            }
            foreach (var name in new[] { creature.name + "_ragdoll", creature.name + "_Ragdoll" })
            {
                var prefab = scene.GetPrefab(name);
                if (prefab && prefab.GetComponentInChildren<Ragdoll>(true) && !candidates.Contains(prefab))
                    candidates.Add(prefab);
            }
            if (candidates.Count == 0) return TryProcedural(creature, "no registered native ragdoll");
            if (candidates.Count != 1) return TryProcedural(creature, "ambiguous named ragdolls");
            return TryProfile(candidates[0], "name convention", out var named, out var why)
                ? new Entry { Profile = named } : TryProcedural(creature, why);
        }

        private static Entry TryProcedural(GameObject creature, string nativeReason)
        {
            if (!ProceduralRagdollBuilder.Eligible(creature.name))
                return new Entry { Reason = nativeReason + "; procedural excluded" };
            if (ProceduralRagdollBuilder.TryPlan(creature, out var plan, out var diagnostic))
                return new Entry { Profile = new LivingRagdollProfile(creature, plan.BodyCount, plan.Extent,
                    "procedural " + plan.Kind, plan) };
            return new Entry { Reason = nativeReason + "; procedural "
                + (P9RagdollPlanner.Eligible(creature.name) ? "P9 special creature"
                    : ProceduralRagdollBuilder.SpecialHumanoidEligible(creature.name) ? "special humanoid"
                    : SoftBodyRagdollPlanner.Eligible(creature.name) ? "soft body"
                    : SerpentineRagdollPlanner.Eligible(creature.name) ? "serpentine"
                    : SmallCreatureRagdollPlanner.Eligible(creature.name) ? "small creature"
                    : ArthropodRagdollPlanner.Eligible(creature.name) ? "arthropod" : "humanoid") + ": " + diagnostic };
        }

        private static bool TryProfile(GameObject prefab, string source, out LivingRagdollProfile profile, out string reason)
        {
            profile = null; reason = "missing native Ragdoll";
            if (!prefab || !prefab.GetComponentInChildren<Ragdoll>(true) || prefab.GetComponentInChildren<Character>(true)) return false;
            var limbs = prefab.GetComponentsInChildren<Rigidbody>(true);
            var joints = prefab.GetComponentsInChildren<Joint>(true);
            reason = "invalid physical body/joint count";
            if (limbs.Length < 3 || limbs.Length > LivingRagdollRules.MaxLimbs || joints.Length < 2) return false;
            reason = "no skinned mesh or physical collider";
            if (prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 0
                || prefab.GetComponentsInChildren<Collider>(true).Length == 0) return false;
            var bodySet = new HashSet<Rigidbody>(limbs);
            reason = "joint attached to world or external rigidbody";
            foreach (var joint in joints)
                if (!joint || !joint.connectedBody || !bodySet.Contains(joint.connectedBody)) return false;
            float extent = 0;
            reason = "invalid mass or authored rig extent";
            foreach (var limb in limbs)
            {
                if (!limb || !TelekinesisBalance.Finite(limb.mass) || limb.mass <= 0) return false;
                var offset = limb.transform.position - prefab.transform.position;
                if (!TelekinesisThrowMath.Finite(offset)) return false;
                extent = Mathf.Max(extent, offset.magnitude);
            }
            if (!TelekinesisBalance.Finite(extent) || extent > 8f) return false;
            profile = new LivingRagdollProfile(prefab, limbs.Length, extent, source);
            reason = null; return true;
        }
    }
}
