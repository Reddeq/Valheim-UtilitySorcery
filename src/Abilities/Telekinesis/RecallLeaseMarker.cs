using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public enum RecallObjectKind { Projectile = 1, LandedItem = 2, ReturningItem = 3 }
    public readonly struct RecallLeaseMarker
    {
        public readonly Guid Throw;
        public readonly ZDOID Object, Character;
        public readonly long Owner, Until;
        public readonly int Prefab;
        public readonly RecallObjectKind Kind;
        public RecallLeaseMarker(Guid shot, ZDOID obj, ZDOID character, long owner, int prefab, RecallObjectKind kind, long until)
        { Throw=shot; Object=obj; Character=character; Owner=owner; Prefab=prefab; Kind=kind; Until=until; }
        public string Encode() => string.Join("|", "1", Throw.ToString("N"), Object.UserID.ToString(CultureInfo.InvariantCulture), Object.ID.ToString(CultureInfo.InvariantCulture),
            Character.UserID.ToString(CultureInfo.InvariantCulture), Character.ID.ToString(CultureInfo.InvariantCulture), Owner.ToString(CultureInfo.InvariantCulture),
            Prefab.ToString(CultureInfo.InvariantCulture), ((int)Kind).ToString(CultureInfo.InvariantCulture), Until.ToString(CultureInfo.InvariantCulture));
        public static bool TryParse(string text, out RecallLeaseMarker marker)
        {
            marker=default;
            if(string.IsNullOrEmpty(text)||text.Length>512)return false;
            var p=text.Split('|');
            if(p.Length!=10||p[0]!="1"||!Guid.TryParseExact(p[1],"N",out var shot)||shot==Guid.Empty
                ||!long.TryParse(p[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out var objectUser)
                ||!uint.TryParse(p[3],NumberStyles.Integer,CultureInfo.InvariantCulture,out var objectId)
                ||!long.TryParse(p[4],NumberStyles.Integer,CultureInfo.InvariantCulture,out var characterUser)
                ||!uint.TryParse(p[5],NumberStyles.Integer,CultureInfo.InvariantCulture,out var characterId)
                ||!long.TryParse(p[6],NumberStyles.Integer,CultureInfo.InvariantCulture,out var owner)
                ||!int.TryParse(p[7],NumberStyles.Integer,CultureInfo.InvariantCulture,out var prefab)
                ||!int.TryParse(p[8],NumberStyles.Integer,CultureInfo.InvariantCulture,out var kind)
                ||!long.TryParse(p[9],NumberStyles.Integer,CultureInfo.InvariantCulture,out var until)
                ||objectUser==0||objectId==0||characterUser==0||characterId==0||owner==0||prefab==0||kind<1||kind>3)return false;
            marker=new RecallLeaseMarker(shot,new ZDOID(objectUser,objectId),new ZDOID(characterUser,characterId),owner,prefab,(RecallObjectKind)kind,until);
            return true;
        }
        public bool BoundTo(ZDOID id, long owner, int prefab, long now) => Throw!=Guid.Empty && Object==id && Owner==owner && owner!=0
            && Character!=ZDOID.None && Kind>=RecallObjectKind.Projectile && Kind<=RecallObjectKind.ReturningItem
            && Prefab==prefab && Until>now && Until-now<=TimeSpan.FromSeconds(8).Ticks;
        public bool SameIdentity(RecallLeaseMarker verified) => Throw==verified.Throw && Object==verified.Object
            && Character==verified.Character && Owner==verified.Owner && Prefab==verified.Prefab;
        public bool CharacterAuthorized(bool present,bool valid,ZDOID peerCharacter,RecallLeaseMarker verified,long now) =>
            present ? valid : peerCharacter==Character || SameIdentity(verified)&&verified.Until>now;
    }
    internal static class RecallLease
    {
        private sealed class Cached { public Cached() { } internal string Text; internal bool Valid; internal RecallLeaseMarker Marker, Verified; }
        private static readonly ConditionalWeakTable<ZDO,Cached> Cache=new ConditionalWeakTable<ZDO,Cached>();
        internal static bool Read(ZDO zdo, out RecallLeaseMarker marker, bool requireCharacter = true)
        {
            marker=default;
            if(zdo==null||!zdo.IsValid())return false;
            var text=zdo.GetString(SorceryZdoKeys.Recall.OwnershipLease, "");
            if(string.IsNullOrEmpty(text))return false;
            var cached=Cache.GetOrCreateValue(zdo);
            if(cached.Text!=text) { cached.Text=text; cached.Valid=RecallLeaseMarker.TryParse(text,out cached.Marker); }
            if(!cached.Valid||!cached.Marker.BoundTo(zdo.m_uid,zdo.GetOwner(),zdo.GetPrefab(),RecallFlight.Now))return false;
            var value=cached.Marker;
            var character=ZDOMan.instance?.GetZDO(value.Character);
            var characterPrefab=TelekinesisNetworkObject.Prefab(character);
            var prefab=TelekinesisNetworkObject.Prefab(zdo);
            if(!prefab || (value.Kind==RecallObjectKind.Projectile ? !prefab.GetComponent<Projectile>() : !prefab.GetComponent<ItemDrop>()))return false;
            var validCharacter=character!=null&&character.GetOwner()==value.Owner&&characterPrefab&&characterPrefab.GetComponent<Player>();
            var peerCharacter=ZDOID.None;
            if(character==null && requireCharacter && ZNet.instance)
            {
                // RPC_CharacterID stores the character ID on the authenticated
                // native peer. In particular, the dedicated server has this even
                // before that player's ZDO has arrived; no new Recall RPC needed.
                var peer=ZNet.instance.GetPeer(value.Owner);
                if(peer!=null&&peer.IsReady())peerCharacter=peer.m_characterID;
                else if(ZNet.GetUID()==value.Owner)peerCharacter=ZNet.instance.LocalPlayerCharacterID;
            }
            if(character!=null&&!validCharacter)return false;
            if(requireCharacter&&!value.CharacterAuthorized(character!=null,validCharacter,peerCharacter,cached.Verified,RecallFlight.Now))return false;
            // Missing-character reads never extend cached proof from marker renewals.
            if(validCharacter||peerCharacter==value.Character)cached.Verified=value;
            marker=value; return true;
        }
        internal static bool ProtectsOwner(ZDO zdo) => Read(zdo,out var marker) && marker.Kind!=RecallObjectKind.LandedItem;
        internal static bool Returning(ZDO zdo) => Read(zdo,out var marker) && marker.Kind==RecallObjectKind.ReturningItem;
        internal static bool ReturningVisual(ZDO zdo) => Read(zdo,out var marker,false) && marker.Kind==RecallObjectKind.ReturningItem;
    }
    public static class SorceryOwnershipRules
    {
        public static bool Allow(long current,long requested,bool telekinesisLease,bool authorizedTelekinesisTransfer,bool recallLease)
        {
            if(current==requested)return true;
            // The existing, object-specific server lease takes priority over Recall.
            // ChangingOwner alone never authorizes an unrelated object.
            if(telekinesisLease)return authorizedTelekinesisTransfer;
            return current==0||!recallLease;
        }
    }
}
