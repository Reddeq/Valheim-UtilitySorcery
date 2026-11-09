using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    [Serializable, DataContract]
    internal struct DreamPoint
    {
        [DataMember] public float x, y, z;
        public static implicit operator Vector3(DreamPoint p) => new Vector3(p.x, p.y, p.z);
        public static implicit operator DreamPoint(Vector3 p) => new DreamPoint { x = p.x, y = p.y, z = p.z };
        internal bool Finite => FiniteValue(x) && FiniteValue(y) && FiniteValue(z);
        internal static bool FiniteValue(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    [Serializable, DataContract]
    internal sealed class DreamCharacterState
    {
        [DataMember] public string inventory;
        [DataMember(EmitDefaultValue = false)] public int inventoryWidth, inventoryHeight;
        [DataMember(EmitDefaultValue = false)] public int inventoryLootRows;
        [DataMember] public float health, maxHealth, stamina, maxStamina, eitr, maxEitr, concentration, guardianCooldown;
        [DataMember] public float staminaTimer, eitrTimer, foodTimer, foodRegenTimer;
        [DataMember] public float adrenaline, adrenalineTimer, adrenalinePower;
        [DataMember] public double passiveCooldown;
        [DataMember] public Dictionary<string, float> cooldowns = new Dictionary<string, float>();
        [DataMember] public DreamPoint position;
        [DataMember] public DreamSlot hiddenLeft, hiddenRight, ammo;
        [DataMember] public List<DreamFood> foods = new List<DreamFood>();
        [DataMember] public List<DreamEffect> effects = new List<DreamEffect>();
    }
    [Serializable, DataContract]
    internal struct DreamSlot
    {
        [DataMember] public bool present;
        [DataMember] public int x, y;
    }
    [Serializable, DataContract]
    internal sealed class DreamFood
    {
        [DataMember] public string name;
        [DataMember] public float time, health, stamina, eitr;
    }
    [Serializable, DataContract]
    internal sealed class DreamEffect
    {
        [DataMember] public string name;
        [DataMember] public float time, duration;
        [DataMember] public List<DreamScalar> fields = new List<DreamScalar>();
    }
    [Serializable, DataContract]
    internal sealed class DreamScalar
    {
        [DataMember] public string owner, name, value;
    }
}
