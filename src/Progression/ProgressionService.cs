using System;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Progression
{
    internal enum DebugProgressionOperation { UnlockAbility, RevokeAbility, UnlockModifier, RevokeModifier, AddSlot, RemoveSlot }

    internal sealed class ProgressionService
    {
        private readonly SorceryPersistence persistence;
        private readonly AbilityRegistry registry;
        private readonly ModConfig config;
        internal ProgressionDebugNetwork DebugNetwork;
        internal event Action<Player, bool> DebugCompleted;
        internal ProgressionService(SorceryPersistence persistence, AbilityRegistry registry, ModConfig config)
        { this.persistence = persistence; this.registry = registry; this.config = config; }
        internal bool CanDebug(Player player) => config.DebugMode.Value && PlayerAuthority.IsLocalOwner(player)
            && PlayerAuthority.IsWorldReady && ZNet.instance
            && (ZNet.instance.IsServer() || SynchronizationManager.Instance.PlayerIsAdmin)
            && persistence.CanWrite(player);
        internal bool ValidOperation(DebugProgressionOperation operation, string abilityId, string modifierId)
        {
            if (operation == DebugProgressionOperation.AddSlot || operation == DebugProgressionOperation.RemoveSlot)
                return string.IsNullOrEmpty(abilityId) && string.IsNullOrEmpty(modifierId);
            if (!registry.TryGet(abilityId, out var ability)) return false;
            if (operation == DebugProgressionOperation.UnlockAbility || operation == DebugProgressionOperation.RevokeAbility)
                return string.IsNullOrEmpty(modifierId);
            if (operation != DebugProgressionOperation.UnlockModifier && operation != DebugProgressionOperation.RevokeModifier) return false;
            foreach (var parameter in ability.Definition.Parameters) if (parameter.Id == modifierId) return true;
            return false;
        }
        internal bool RequestDebug(Player player, DebugProgressionOperation operation, string abilityId = "", string modifierId = "") =>
            CanDebug(player) && ValidOperation(operation, abilityId, modifierId)
            && DebugNetwork && DebugNetwork.Request(player, operation, abilityId, modifierId);
        internal void CompleteDebug(Player player, DebugProgressionOperation operation, string abilityId, string modifierId, bool authorized)
        {
            var success = authorized && CanDebug(player) && Apply(player, operation, abilityId, modifierId);
            DebugCompleted?.Invoke(player, success);
        }
        private bool Apply(Player player, DebugProgressionOperation operation, string abilityId, string modifierId)
        {
            if (!ValidOperation(operation, abilityId, modifierId)) return false;
            return persistence.Update(player, data =>
            {
                switch (operation)
                {
                    case DebugProgressionOperation.UnlockAbility:
                        if (SorceryProgression.FindAbility(data, abilityId) != null) return false;
                        // Learning no longer manufactures slots. Initiation metadata is independent.
                        data.initiated = true;
                        data.highestUnlockedMarkTier = Math.Max(1, data.highestUnlockedMarkTier);
                        return SorceryProgression.Learn(data, abilityId);
                    case DebugProgressionOperation.RevokeAbility: return SorceryProgression.Revoke(data, abilityId);
                    case DebugProgressionOperation.UnlockModifier: return SorceryProgression.LearnModifier(data, abilityId, modifierId);
                    case DebugProgressionOperation.RevokeModifier: return SorceryProgression.RevokeModifier(data, abilityId, modifierId);
                    case DebugProgressionOperation.AddSlot: return SorceryProgression.AddSlot(data);
                    case DebugProgressionOperation.RemoveSlot: return SorceryProgression.RemoveSlot(data);
                    default: return false;
                }
            });
        }
        // Trusted future gameplay code calls these only AFTER verifying its own condition/reward.
        // They are internal, have no client-selectable source, and are never dispatched by RPC.
        internal bool UnlockAbility(Player player, string id) => Apply(player, DebugProgressionOperation.UnlockAbility, id, "");
        internal bool RevokeAbility(Player player, string id) => Apply(player, DebugProgressionOperation.RevokeAbility, id, "");
        internal bool UnlockModifier(Player player, string abilityId, string id) => Apply(player, DebugProgressionOperation.UnlockModifier, abilityId, id);
        internal bool RevokeModifier(Player player, string abilityId, string id) => Apply(player, DebugProgressionOperation.RevokeModifier, abilityId, id);
        internal bool AddAbilitySlot(Player player) => Apply(player, DebugProgressionOperation.AddSlot, "", "");
        internal bool RemoveAbilitySlot(Player player) => Apply(player, DebugProgressionOperation.RemoveSlot, "", "");
        internal bool AssignSlot(Player player, int slotId, string abilityId) =>
            PlayerAuthority.IsLocalOwner(player) && persistence.CanWrite(player)
            && (abilityId == null || registry.TryGet(abilityId, out _))
            && persistence.Update(player, data => SorceryProgression.Assign(data, slotId, abilityId));
        internal bool SetModifier(Player player, string abilityId, string id, bool enabled) =>
            ValidOperation(DebugProgressionOperation.UnlockModifier, abilityId, id)
            && persistence.Update(player, data => SorceryProgression.SetParameter(data, abilityId, id, enabled));
    }
}
