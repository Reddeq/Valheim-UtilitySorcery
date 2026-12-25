using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisImpactStop
    {
        internal static bool Apply(TelekinesisTargetAdapter source,Vector3? center=null)
        {
            if(source==null||!source.Body||!source.View||!source.View.IsValid()||!source.View.IsOwner()
                ||center.HasValue&&!TelekinesisThrowMath.Finite(center.Value))return false;
            try
            {
                var body=source.Body;
                if(center.HasValue)body.position+=center.Value-body.worldCenterOfMass;
                body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
                // Publish physics, not an interpolated Transform. Native OwnerSync
                // restores these keys when item settlement transfers ownership.
                var zdo=source.View.GetZDO();
                zdo.SetPosition(body.position);zdo.SetRotation(body.rotation);
                zdo.Set(ZDOVars.s_bodyVelHash,Vector3.zero);zdo.Set(ZDOVars.s_bodyAVelHash,Vector3.zero);
                zdo.Set(ZDOVars.s_velHash,Vector3.zero);
                ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
                return true;
            }
            catch(Exception error)
            {
                // A cosmetic/physics response must never interrupt the existing
                // damage receipt or the one-time inventory/item settlement.
                TelekinesisNetworkManager.Current?.Log?.LogError("Quick Throw could not stop the hit body: "+error);
                return false;
            }
        }
    }
}
