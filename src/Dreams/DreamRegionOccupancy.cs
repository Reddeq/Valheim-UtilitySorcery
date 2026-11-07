using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamRegionOccupancy
    {
        internal static bool LocalGeometryClear(DreamRoom room)
        {
            // A native location proxy can have an ordinary-world ZDO while its
            // local-only interior is at dream height. Reservation ZDO scans alone
            // cannot detect that geometry. Inspect it once when accepting a floor.
            var min=(Vector3)room.Layout.bounds.min; var max=(Vector3)room.Layout.bounds.max;
            foreach (var overlap in Physics.OverlapBox(room.transform.position+(min+max)*.5f,(max-min)*.5f,Quaternion.identity,
                LayerMask.GetMask("Default","static_solid","Default_small","piece","terrain"),QueryTriggerInteraction.Ignore))
            {
                if (overlap.GetComponentInParent<DreamRoom>()==room || overlap.GetComponentInParent<Character>()) continue;
                var owned=overlap.GetComponentInParent<ZNetView>();
                if (!owned || !owned.IsValid() || string.IsNullOrEmpty(room.Data.GetString(DreamFloorManager.RunTag,""))
                    || owned.GetZDO().GetString(DreamFloorManager.RunTag,"")!=room.Data.GetString(DreamFloorManager.RunTag,"")) return false;
            }
            return true;
        }
        private static readonly HashSet<Type> PresentationScripts = new HashSet<Type>
        {
            typeof(ZNetView),typeof(ZSyncTransform),typeof(TimedDestruction),
            typeof(EffectFade),typeof(LightFlicker),typeof(Billboard),typeof(ZSFX),typeof(CamShaker)
        };

        internal static bool IsTransientEffect(ZDO data,GameObject prefab)
        {
            if(data.Persistent || !prefab)return false;
            var view=prefab.GetComponent<ZNetView>();
            if(!view || view.m_persistent)return false;
            // Native status effects such as vfx_Cold have their own untagged ZDO.
            // Classify their components, never names or proximity to the player.
            return PresentationOnly(false,
                prefab.GetComponentsInChildren<Collider>(true).Length>0 || prefab.GetComponentsInChildren<Rigidbody>(true).Length>0,
                prefab.GetComponentsInChildren<Renderer>(true).Length>0 || prefab.GetComponentsInChildren<AudioSource>(true).Length>0
                    || prefab.GetComponentsInChildren<Light>(true).Length>0,
                prefab.GetComponentsInChildren<MonoBehaviour>(true).Select(script=>script?script.GetType():null));
        }

        internal static bool PresentationOnly(bool persistent,bool physics,bool presentation,IEnumerable<Type> scripts)
            => !persistent && !physics && presentation && scripts.All(type=>type!=null && PresentationScripts.Contains(type));
    }
}
