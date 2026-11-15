using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamRunState { Preparing, Entering, Active, Suspended, Returning, RewardPending, DeathPending, Completed }
    [Serializable, DataContract]
    internal sealed class DreamRun
    {
        [DataMember] public int version = 1;
        [DataMember] public long world, player;
        [DataMember] public string id;
        [DataMember] public DreamRunState state;
        [DataMember] public int slot = -1, floor = 1, seed, revision = 1;
        [DataMember] public long checkpoint;
        // A settlement receipt amount, populated only by the accepted wake transaction.
        [DataMember] public long rewardFragments;
        [DataMember] public bool confirmed;
        // Absent in historical runs; only a newly created weak-potion run requires
        // an empty first checkpoint. Resuming always retains accepted inventory.
        [DataMember(EmitDefaultValue = false)] public bool noEntryItems;
        [DataMember(EmitDefaultValue = false)] public List<DreamBossReward> bossVictories;
        [DataMember] public DreamPoint origin, destination;
        [DataMember] public float heading;
        [DataMember] public DreamPoint region;
        [DataMember] public DreamFloorLayout layout;
        [DataMember(EmitDefaultValue = false)] public DreamFloorContent content;
        [DataMember(EmitDefaultValue = false)] public List<string> exploredPassages;
        [DataMember(EmitDefaultValue = false)] public DreamFloorKind nextFloorKind;
        [DataMember(EmitDefaultValue = false)] public bool hasFloorOverride;
        [DataMember(EmitDefaultValue = false)] public DreamEncounterSchedule encounters;
        [DataMember] public DreamRun previousFloor;
        [DataMember] public DreamCharacterState character;
        [DataMember] public List<DreamObjectState> objects = new List<DreamObjectState>();
        [DataMember] public long peer;
        [DataMember] public string request;
        [DataMember] public float started;
        public bool potion;
    }
    [Serializable, DataContract]
    internal sealed class DreamRunJournal
    {
        [DataMember] public int version = 2;
        [DataMember] public long world;
        [DataMember] public List<DreamRun> runs = new List<DreamRun>();
        [DataMember] public List<DreamAssignment> assignments = new List<DreamAssignment>();
        [DataMember(EmitDefaultValue = false)] public List<DreamBossReward> bossRewards;
    }
    [Serializable, DataContract]
    internal sealed class DreamAssignment
    {
        [DataMember] public int slot;
        [DataMember] public long player;
        [DataMember] public DreamPoint position;
    }
    [Serializable, DataContract]
    internal sealed class DreamObjectState
    {
        [DataMember] public string data;
        [DataMember] public DreamPoint position;
        [DataMember] public int prefab;
        [DataMember(EmitDefaultValue = false)] public string enemy;
    }
    [DataContract]
    internal sealed class DreamArchive
    {
        [DataMember] public int version = 1;
        [DataMember] public long player;
        [DataMember] public List<DreamRun> runs = new List<DreamRun>();
    }
}
