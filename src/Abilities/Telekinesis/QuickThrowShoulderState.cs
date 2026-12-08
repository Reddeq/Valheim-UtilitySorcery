using System;
using System.Globalization;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Cosmetic only: a single atomic ZDO record, never used as a throw permit
    // or as proof that the advertised item is in any inventory.
    internal static class QuickThrowShoulderState
    {
        internal const float RefreshSeconds=1f;
        internal const float AimUpdateSeconds=0.1f;
        internal const long Lifetime=4*TimeSpan.TicksPerSecond;
        internal const long FutureTolerance=TimeSpan.TicksPerSecond;
        internal static string Encode(string operation,int prefab,long peer,long timestamp,Vector3? aim=null)
        {
            var record=string.Join("|",operation,prefab.ToString(CultureInfo.InvariantCulture),
                peer.ToString(CultureInfo.InvariantCulture),timestamp.ToString(CultureInfo.InvariantCulture));
            if(!aim.HasValue||!TelekinesisThrowMath.Finite(aim.Value))return record;
            var point=aim.Value;
            return record+"|"+point.x.ToString("R",CultureInfo.InvariantCulture)+"|"
                +point.y.ToString("R",CultureInfo.InvariantCulture)+"|"+point.z.ToString("R",CultureInfo.InvariantCulture);
        }
        internal static bool AimChanged(Vector3? previous,Vector3? current)
            => previous.HasValue!=current.HasValue || previous.HasValue&&current.HasValue
                &&(current.Value-previous.Value).sqrMagnitude>0.01f;
        internal static bool TryDecode(string value,long owner,long now,out string operation,out int prefab,out Vector3? aim)
        {
            operation=null;prefab=0;aim=null;
            if(string.IsNullOrEmpty(value)||value.Length>160||owner==0||now<=0)return false;
            var parts=value.Split('|');
            if((parts.Length!=4&&parts.Length!=7) || !Guid.TryParseExact(parts[0],"N",out var id)||id==Guid.Empty
                ||!int.TryParse(parts[1],NumberStyles.Integer,CultureInfo.InvariantCulture,out var hash)||hash==0
                ||!long.TryParse(parts[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out var peer)||peer!=owner
                ||!long.TryParse(parts[3],NumberStyles.Integer,CultureInfo.InvariantCulture,out var stamp)
                ||stamp<=0||stamp<now-Lifetime||stamp>now+FutureTolerance)return false;
            if(parts.Length==7)
            {
                if(!float.TryParse(parts[4],NumberStyles.Float,CultureInfo.InvariantCulture,out var x)
                    ||!float.TryParse(parts[5],NumberStyles.Float,CultureInfo.InvariantCulture,out var y)
                    ||!float.TryParse(parts[6],NumberStyles.Float,CultureInfo.InvariantCulture,out var z))return false;
                var point=new Vector3(x,y,z);
                if(!TelekinesisThrowMath.Finite(point))return false;
                aim=point;
            }
            operation=parts[0];prefab=hash;return true;
        }
        internal static bool MatchesOperation(string record,string operation)
            => !string.IsNullOrEmpty(operation)&&record!=null&&record.StartsWith(operation+"|",StringComparison.Ordinal);
        internal static void Publish(Player player,string operation,int prefab,Vector3? aim)
        {
            try
            {
                if(!PlayerAuthority.IsLocalOwner(player)||!PlayerAuthority.IsWorldReady||!ZNet.instance||ZDOMan.instance==null)return;
                var zdo=player.GetComponent<ZNetView>().GetZDO();
                var value=Encode(operation,prefab,zdo.GetOwner(),ZNet.instance.GetTime().Ticks,aim);
                zdo.Set(SorceryZdoKeys.Telekinesis.ShoulderPreview,value);
                ZDOMan.instance.ForceSendZDO(zdo.m_uid);
            }
            catch(Exception error)
            {TelekinesisNetworkManager.Current?.Log.LogDebug("Quick Throw shoulder publish: "+error.Message);}
        }
        internal static void Clear(Player player,string operation)
        {
            try
            {
                if(!PlayerAuthority.IsLocalOwner(player))return;
                var zdo=player.GetComponent<ZNetView>().GetZDO();
                if(!MatchesOperation(zdo.GetString(SorceryZdoKeys.Telekinesis.ShoulderPreview,""),operation))return;
                zdo.Set(SorceryZdoKeys.Telekinesis.ShoulderPreview,"");
                ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
            }
            catch(Exception error)
            {TelekinesisNetworkManager.Current?.Log.LogDebug("Quick Throw shoulder clear: "+error.Message);}
        }
    }
}
