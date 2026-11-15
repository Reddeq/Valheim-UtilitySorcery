using System;
using System.Runtime.Serialization;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Progression
{
    [Serializable, DataContract]
    public sealed class PlayerSorceryData
    {
        public const int CurrentVersion = 6;
        [DataMember] public bool DreamAwakeningCompleted, DreamEikthyrDefeated;
        [DataMember] public long slotFragmentsSpent;
        [DataMember] public List<DreamBossReceipt> dreamBossReceipts;
        [DataMember] public int capacityUpgrades;
        [DataMember] public int regenUpgrades;
        [DataMember] public long fragments;
        // Additive v5 field: balance and payout receipt are one progression transaction.
        [DataMember] public List<string> dreamRewardReceipts;
        [DataMember] public long capacityFragmentsSpent;
        [DataMember] public long regenFragmentsSpent;
        // Additive v3 fields; absent in older saves means no previous cooldown.
        [DataMember] public double passiveDefensiveShiftCooldownUntil;
        [DataMember] public long passiveDefensiveShiftCooldownWorld;
        [DataMember]
        public bool TranceUnlocked;
        [DataMember]
        public bool FirstAwakeningCompleted;
        [DataMember]
        public List<LearnedModifierState> learnedModifiers = new List<LearnedModifierState>();
        [DataMember]
        public int version;
        [DataMember]
        public bool initiated;
        // Nullable so absent fields in the framework serializer mean visible, too.
        [DataMember] public bool? MarkVisible;
        [DataMember]
        public int highestUnlockedMarkTier;
        [DataMember]
        public int activeSlot = 1;
        [DataMember]
        public List<AbilitySlotState> slots = new List<AbilitySlotState>();
        [DataMember]
        public List<LearnedAbilityState> learnedAbilities = new List<LearnedAbilityState>();
        // The versioned schema retains the early boolean separately from learned modifier IDs.
        [DataMember]
        public AbilityModifiers abilities = new AbilityModifiers();
    }
    [Serializable, DataContract]
    public sealed class DreamBossReceipt
    {
        [DataMember] public string id;
        [DataMember] public int skill;
        [DataMember] public float from, target;
        [DataMember] public bool unlock;
        [DataMember] public bool completed;
    }
    [Serializable, DataContract]
    public sealed class LearnedModifierState
    {
        [DataMember] public int level;
        [DataMember] public int power;
        [DataMember] public long fragmentsSpent;
        [DataMember] public string abilityId;
        [DataMember] public string id;
    }
    [Serializable, DataContract]
    public sealed class AbilitySlotState
    {
        [DataMember]
        public int id;
        [DataMember]
        public string abilityId;
    }
    [Serializable, DataContract]
    public sealed class LearnedAbilityState
    {
        [DataMember] public int level;
        [DataMember] public int power;
        [DataMember] public long fragmentsSpent;
        [DataMember]
        public string id;
        [DataMember]
        public List<AbilityParameterState> parameters = new List<AbilityParameterState>();
    }
    [Serializable, DataContract]
    public sealed class AbilityParameterState
    {
        [DataMember]
        public string id;
        [DataMember]
        public bool enabled;
    }
    [Serializable, DataContract]
    public sealed class AbilityModifiers
    {
        [DataMember]
        public ShiftModifierState shift = new ShiftModifierState();
    }
    [Serializable, DataContract]
    public sealed class ShiftModifierState
    {
        [DataMember]
        public bool airShiftEnabled;
    }
}
