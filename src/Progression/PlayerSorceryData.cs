using System;
using System.Runtime.Serialization;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Progression
{
    [Serializable, DataContract]
    public sealed class PlayerSorceryData
    {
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
        [DataMember]
        public bool firstMarkClaimed;
        // Additive v3 field. The legacy boolean remains the tier-1 compatibility flag.
        [DataMember] public List<int> claimedMarkTiers = new List<int>();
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
    public sealed class LearnedModifierState
    {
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
