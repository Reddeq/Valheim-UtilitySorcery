using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    internal interface ICreatureModifierRuntime : IDisposable
    {
        void Tick(long now);
    }

    // Every modifier is a flag on a normal Character instance. Untagged creatures
    // get no added components, prefab edits, networking messages or combat work.
    internal sealed class CreatureModifierSystem : IDisposable
    {
        private sealed class CreatureState
        {
            internal readonly Character Character;
            internal readonly ZNetView View;
            internal readonly Dictionary<CreatureModifier, ICreatureModifierRuntime> Modifiers =
                new Dictionary<CreatureModifier, ICreatureModifierRuntime>();
            internal CreatureState(Character character, ZNetView view) { Character = character; View = view; }
        }

        private readonly ManualLogSource log;
        private readonly Dictionary<CreatureModifier, Func<Character, ZNetView, ICreatureModifierRuntime>> definitions =
            new Dictionary<CreatureModifier, Func<Character, ZNetView, ICreatureModifierRuntime>>();
        private readonly Dictionary<BaseAI, ShiftedCreature> shiftedRoutes = new Dictionary<BaseAI, ShiftedCreature>();
        private readonly Dictionary<ZDOID, CreatureState> active = new Dictionary<ZDOID, CreatureState>();
        private readonly HashSet<ZDOID> seen = new HashSet<ZDOID>();
        private readonly List<ZDOID> stale = new List<ZDOID>();
        private CreatureShiftMovement movement;
        private readonly CreatureSlowBindingsService slowing;
        private bool movementUnavailable, disposed;
        private ZNetScene scene;
        private float nextTick, nextWarning;

        internal CreatureModifierSystem(ManualLogSource log, ShiftEffectsSystem effects, SorceryEffectRegistry palette)
        {
            this.log = log;
            definitions.Add(CreatureModifier.Shifted, (creature, view) => new ShiftedCreature(creature, view, this, effects));
            slowing = new CreatureSlowBindingsService(log, palette.Resolve(AbilityIds.Telekinesis));
            definitions.Add(CreatureModifier.Slowing, (creature, view) => new SlowingCreature(creature, view, slowing));
            CreaturePathHooks.Install(this, log);
            CreatureNaturalSpawning.Install(log);
        }
        internal void RegisterRoute(BaseAI ai, ShiftedCreature runtime) { if (ai) shiftedRoutes[ai] = runtime; }
        internal void UnregisterRoute(BaseAI ai, ShiftedCreature runtime)
        {
            // Unity's fake-null objects still have a dictionary key on unload.
            if (!ReferenceEquals(ai, null) && shiftedRoutes.TryGetValue(ai, out var existing) && existing == runtime)
                shiftedRoutes.Remove(ai);
        }
        internal bool TryGetShifted(BaseAI ai, out ShiftedCreature runtime)
        {
            runtime = null;
            return !disposed && ai && shiftedRoutes.TryGetValue(ai, out runtime);
        }
        internal static bool ValidCharacter(Character creature) => creature && !(creature is Player) && !creature.IsDead();
        internal static int Flags(Character creature)
        {
            var view = creature ? creature.GetComponent<ZNetView>() : null;
            return view && view.IsValid() ? view.GetZDO().GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0) : 0;
        }
        // Assignment is separate from ability execution. The anomaly spawn policy can
        // call this only on a native owner; remote peers simply observe replicated data.
        internal static bool TrySet(Character creature, CreatureModifier modifier, bool enabled)
            => TrySet(creature, modifier, enabled, null);

        // A planned spawn fixes the exact award before instantiation so later
        // movement/nearby biome boundaries cannot change the hunt budget.
        // Existing persisted rewards are kept, including zero and their receipt.
        internal static bool TrySet(Character creature, CreatureModifier modifier, bool enabled, int frozenReward)
            => TrySet(creature, modifier, enabled, (int?)frozenReward);

        private static bool TrySet(Character creature, CreatureModifier modifier, bool enabled, int? frozenReward)
        {
            if (!ValidCharacter(creature) || !CreatureModifierRules.ValidSingle(modifier)
                || (enabled && frozenReward.HasValue && !CreatureKnowledgeRules.ValidAmount(frozenReward.Value))) return false;
            var view = creature.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner()) return false;
            var zdo = view.GetZDO(); var before = zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0);
            var after = CreatureModifierRules.Set(before, modifier, enabled);
            if (after != before) zdo.Set(SorceryZdoKeys.CreatureModifiers.Flags, after);
            if (enabled && CreatureModifierRules.IsModified(after)) CreatureKnowledgeRewards.EnsureReward(creature, view, frozenReward);
            return true;
        }
        internal void Tick()
        {
            if (disposed || Time.time < nextTick) return;
            nextTick = Time.time + 0.5f;
            if (scene != ZNetScene.instance || !scene || !ZNet.instance || ZDOMan.instance == null)
            {
                Clear(); slowing.Clear(); scene = ZNetScene.instance;
                if (!scene || !ZNet.instance || ZDOMan.instance == null) return;
            }
            var now = ZNet.instance.GetTime().Ticks;
            slowing.Prune(now);
            seen.Clear(); stale.Clear();
            // Scan the native character list twice per second. Only flagged
            // living creatures allocate runtime state or query AI / physics.
            foreach (var creature in Character.GetAllCharacters())
            {
                if (!ValidCharacter(creature)) continue;
                var view = creature.GetComponent<ZNetView>();
                if (!view || !view.IsValid()) continue;
                var zdo = view.GetZDO(); var flags = zdo.GetInt(SorceryZdoKeys.CreatureModifiers.Flags, 0);
                if ((flags & (int)CreatureModifierRules.Known) == 0) continue;
                // Old tagged creatures from the prototype are upgraded once on their owner.
                try { CreatureKnowledgeRewards.EnsureReward(creature, view); }
                catch (Exception error) { Warn(error); }
                var id = zdo.m_uid; seen.Add(id);
                if (active.TryGetValue(id, out var state) && (state.Character != creature || state.View != view))
                { Remove(id); state = null; }
                if (state == null) active[id] = state = new CreatureState(creature, view);
                // Attach/detach each modifier independently. The same ZDO can
                // carry several flags with separate cooldowns and runtime state.
                foreach (var entry in definitions)
                {
                    var exists = state.Modifiers.TryGetValue(entry.Key, out var runtime);
                    try
                    {
                        if (!CreatureModifierRules.Has(flags, entry.Key))
                        {
                            if (exists) { state.Modifiers.Remove(entry.Key); runtime.Dispose(); }
                            continue;
                        }
                        if (!exists) state.Modifiers[entry.Key] = runtime = entry.Value(creature, view);
                        runtime.Tick(now);
                    }
                    catch (Exception error) { Warn(error); }
                }
            }
            foreach (var id in active.Keys) if (!seen.Contains(id)) stale.Add(id);
            foreach (var id in stale) Remove(id);
        }
        private void DisposeState(CreatureState state)
        {
            foreach (var runtime in state.Modifiers.Values)
                try { runtime.Dispose(); } catch (Exception error) { Warn(error); }
            state.Modifiers.Clear();
        }
        private void Remove(ZDOID id)
        { if (active.TryGetValue(id, out var state)) { active.Remove(id); DisposeState(state); } }
        private void Clear()
        { foreach (var state in active.Values) DisposeState(state); active.Clear(); shiftedRoutes.Clear(); seen.Clear(); stale.Clear(); }
        internal bool TryMove(Character creature, ZNetView view, Rigidbody body, Vector3 origin, Vector3 destination)
        {
            if (movementUnavailable) return false;
            if (movement == null)
            {
                try { movement = new CreatureShiftMovement(); }
                catch (Exception error) { movementUnavailable = true; Warn(error); return false; }
            }
            return movement.TryMove(creature, view, body, origin, destination);
        }
        internal void Warn(Exception error)
        {
            if (Time.realtimeSinceStartup < nextWarning) return;
            nextWarning = Time.realtimeSinceStartup + 30f;
            log.LogWarning("Creature modifier unavailable or interrupted; normal AI remains active: " + error);
        }
        public void Dispose()
        {
            disposed = true;
            CreatureNaturalSpawning.Uninstall();
            try { CreaturePathHooks.Uninstall(this); } catch (Exception error) { Warn(error); }
            Clear(); slowing.Dispose();
        }
    }
}
