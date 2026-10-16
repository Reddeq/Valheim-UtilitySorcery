using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class TelekinesisLease
    {
        internal string Id;
        internal ZDOID Object, Character;
        internal long Peer, PlayerId, PreviousOwner;
        internal TelekinesisNetworkState State = new TelekinesisNetworkState();
        internal TelekinesisPhase Phase;
        internal float Updated, Started, LaunchRequestedAt, Launched, Skill, Radius, Mass, LastPositionAt, HeldSeconds, EitrSpent;
        internal int Revision, ImpactSequence;
        internal Vector3 LastPosition, Origin;
        internal bool Item, Releasing;
        internal bool Prepared, DamageSent, Destroyed;
        internal uint PreparedRevision, MinimumRevision;
        internal int ItemStack, ItemQuality;
        internal float ItemDurability;
        internal byte[] ItemBytes;
        internal void Write(ZPackage package)
        {
            package.Write(Id); package.Write(Object); package.Write(Character); package.Write(Peer); package.Write(PlayerId);
            package.Write((int)Phase); package.Write(Revision); package.Write(Radius); package.Write(Mass); package.Write(Item);
            package.Write(HeldSeconds); package.Write(EitrSpent);
            package.Write((long)MinimumRevision);
        }
        internal static TelekinesisLease Read(ZPackage p) => new TelekinesisLease
        {
            Id = p.ReadString(), Object = p.ReadZDOID(), Character = p.ReadZDOID(), Peer = p.ReadLong(), PlayerId = p.ReadLong(),
            Phase = (TelekinesisPhase)p.ReadInt(), Revision = p.ReadInt(), Radius = p.ReadSingle(), Mass = p.ReadSingle(), Item = p.ReadBool(),
            HeldSeconds = p.ReadSingle(), EitrSpent = p.ReadSingle(),
            MinimumRevision = (uint)p.ReadLong(),
            Updated = Time.realtimeSinceStartup
        };
    }
}
