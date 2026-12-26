using System;
using BepInEx.Logging;

using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private presentation only: discovery, ticket, reach and networking unchanged.
    internal sealed class HiddenAnomaly : IDisposable
    {
        internal HiddenAnomalyRift Rift {get;}
        internal HiddenAnomaly(Transform root, ManualLogSource log)
        { Rift=new HiddenAnomalyRift(root,log); }

        internal const float SightRadius=30f;
        internal static bool VisibleAt(bool sight,float distance)=>sight && distance>=0f && distance<=SightRadius;
        internal void Tick(Vector3 center,bool visible,float distance)
        {
            if(!VisibleAt(visible,distance)){Hide();return;}
            Rift.Tick(center,distance);
        }
        internal void Hide()=>Rift.Hide();
        public void Dispose()=>Rift.Dispose();
    }
}
