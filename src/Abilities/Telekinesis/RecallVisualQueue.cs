using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Only exact IDs announced by RPC or received Returning markers enter here.
    public sealed class RecallVisualQueue
    {
        private struct Pending { internal long Sender; internal float Until; }
        private readonly Dictionary<ZDOID,Pending> pending = new Dictionary<ZDOID,Pending>();
        private readonly List<ZDOID> completed = new List<ZDOID>();
        public int Count => pending.Count;
        public void Clear() => pending.Clear();
        public void Announce(ZDOID id,long sender,float now)
        {
            if(id==ZDOID.None||sender==0||pending.Count>=128&&!pending.ContainsKey(id))return;
            pending[id]=new Pending{Sender=sender,Until=now+3};
        }
        public void Poll(float now,Func<ZDOID,long,bool> attach)
        {
            completed.Clear();
            foreach(var pair in pending)
            {
                if(now>=pair.Value.Until||attach(pair.Key,pair.Value.Sender))completed.Add(pair.Key);
            }
            foreach(var id in completed)pending.Remove(id);
        }
    }
}
