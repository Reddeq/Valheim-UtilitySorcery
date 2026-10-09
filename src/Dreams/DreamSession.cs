using System;
using System.Collections.Generic;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamState { None, Preparing, Entering, Active, Returning, Failed }
    [Serializable]
    internal sealed class DreamSession
    {
        public int version = 1;
        public long world, player, peer;
        public string id, request;
        public string dreamType = DreamIds.TestType;
        public DreamState state;
        public int slot = -1;
        public Vector3 origin, fallback, destination;
        public Quaternion rotation;
        public float started;
        public bool potion;
    }
    [Serializable]
    internal sealed class DreamJournal
    {
        public int version = 1;
        public long world;
        public List<DreamSession> sessions = new List<DreamSession>();
    }
    internal sealed class DreamInstance
    {
        internal int Id;
        internal Vector3 Position;
        internal float Size;
        internal ZDO Room;
        internal string Session = "";
        internal long Owner;
    }
}

