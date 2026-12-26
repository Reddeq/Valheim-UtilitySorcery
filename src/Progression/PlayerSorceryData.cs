using System;
using System.Runtime.Serialization;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Progression
{
    [Serializable, DataContract]
    public sealed class PlayerSorceryData
    {
        public const int CurrentVersion = 7;
        // Zero (also absent in older saves) enables both detector channels.
        [DataMember] public int anomalyDetectorMode;
        [DataMember] public int? perceptionCategories;
        [DataMember] public long anomaliesCompleted;
        [DataMember] public string lastAnomalyReceipt;
        // Additive v7 receipt; one pending private choice, stored before showing runes.
        [DataMember(EmitDefaultValue = false)] public AnomalyOfferState pendingAnomalyOffer;
        [DataMember(EmitDefaultValue = false)] public List<AnomalyHuntState> pendingAnomalyHunts;
        // Additive field in v7. Missing in older saves; allocated on first hunt.
        [DataMember(EmitDefaultValue = false)] public List<string> creatureKnowledgeReceipts;
        [DataMember] public long slotFragmentsSpent;
        [DataMember] public int capacityUpgrades;
        [DataMember] public int regenUpgrades;
        [DataMember] public long fragments;
        [DataMember] public long capacityFragmentsSpent;
        [DataMember] public long regenFragmentsSpent;
        // Additive v3 fields; absent in older saves means no previous cooldown.
        [DataMember] public double passiveDefensiveShiftCooldownUntil;
        [DataMember] public long passiveDefensiveShiftCooldownWorld;
        [DataMember]
        public bool TranceUnlocked;
        [DataMember]
        public bool FirstAwakeningCompleted;
        // Additive v6 receipt: absent in pre-Odin character saves. The Mark
        // and the personal encounter are independent permanent milestones.
        [DataMember] public bool OdinEncounterCompleted;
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
    public sealed class AnomalyHuntState
    {
        [DataMember] public string receipt;
        [DataMember] public long world;
        [DataMember] public float x, y, z;
        [DataMember] public int remaining;
        [DataMember] public int budget;
        [DataMember] public int biome;
        [DataMember] public List<HuntSpawnPoint> spawned = new List<HuntSpawnPoint>();
    }
    [Serializable, DataContract]
    public sealed class HuntSpawnPoint
    {
        [DataMember] public float x, y, z;
    }
    [Serializable, DataContract]
    public sealed class AnomalyOfferState
    {
        [DataMember] public string receipt;
        [DataMember] public long world;
        [DataMember] public float x, y, z, rightX, rightZ;
        [DataMember] public List<AnomalyOfferOption> options;
    }
    [Serializable, DataContract]
    public sealed class AnomalyOfferOption
    {
        [DataMember] public string ability;
        [DataMember(EmitDefaultValue = false)] public string modifier;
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
