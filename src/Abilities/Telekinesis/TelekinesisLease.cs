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
        internal float Updated, Started, LaunchRequestedAt, Launched, Skill, Radius, Mass, LastPositionAt, HeldSeconds, ConcentrationSpent;
        internal int Revision, ImpactSequence, Power;
        internal Vector3 LastPosition, Origin;
        internal bool Item, Releasing;
        internal float SuspendedAt, OutsideSince = -1;
        // Local request correlation, deliberately not part of the replicated lease.
        internal long ResumeOrder;
        internal bool ResumeRejected;
        internal void ReceiveResumeResult(long order, bool accepted)
        {
            if (order > 0 && ResumeOrder == order) ResumeRejected = !accepted;
        }
        internal bool Prepared, DamageSent, Destroyed;
        internal uint PreparedRevision, MinimumRevision;
        internal int ItemStack, ItemQuality;
        internal float ItemDurability;
        internal byte[] ItemBytes;
        internal bool Quick;
        internal int QuickLevel;
        internal HitData.DamageTypes ThrowDamage;
        internal bool LaunchConfirmed,LaunchChargeSent,LaunchChargeAck,DestroyAfterFlight;
        internal uint LaunchChargeRevision;
        internal int LaunchCount;
        internal float LaunchDurability;
        internal byte[] QueuedImpact;
        internal int QueuedImpactPosition;
        internal float LaunchEvidenceDeadline;
        internal uint LaunchMotionRevision;
        internal Vector3 LaunchMotionOrigin;
        internal bool SplitPending,SplitAcknowledged;
        internal ZDOID SplitChild;
        internal int SplitCount;
        internal uint SplitSourceRevision,SplitChildRevision;
        // Server-only inventory permit metadata.
        internal bool InventoryQuickThrow, InventoryRecall, InventoryImpactSettled;
        internal float QuickRadius,QuickPower,QuickSpeed,QuickCost;
        internal Vector3 QuickAim;
        internal QuickThrowCombatSettings Combat;
        internal ZDOID QuickTarget;
        internal Vector3 QuickViewOrigin,QuickViewDirection,QuickPrepareOrigin,QuickMotionVelocity;
        internal Vector3 QuickMotionPosition;
        internal float QuickMotionSampleAt;
        internal float QuickPrepareStarted,QuickMotionAt,QuickObservedTurn;
        internal uint QuickMotionRevision;
        internal bool QuickLaunchPending;
        internal string QuickTargetReason="NoTarget";
        internal QuickThrowDiagnostics Diagnostics;
        internal QuickThrowTargetMotion Motion;
        // At most four native samples and one bounded pending contact per operation.
        internal QuickThrowPathSample[] NearSamples;
        internal int NearCount,NearSequence;
        internal float NearRequestedAt;
        internal bool NearAttempted,NearPending,NearAuthorized;
        internal bool HealthInitialLogged,HealthLaunchLogged;
        internal string HealthLastDecision;
        internal string FlightRejection;
        // Server authorizes these values at the launch transition. Optional
        // trailing wire fields preserve the original unboosted lease layout.
        internal bool ImpulseRequested;
        internal float ImpulseCost,ImpulseSpeed=1f,ImpulseDamage=1f;
        internal void ClearImpulse(){ImpulseCost=0f;ImpulseSpeed=1f;ImpulseDamage=1f;}
        internal float EffectiveQuickSpeed=>QuickSpeed*ImpulseSpeed;
        internal float SpeedLimit(TelekinesisConfig config)=>(Quick?QuickSpeed:config.ThrowSpeedLimit(Power))*ImpulseSpeed;
        internal void Write(ZPackage package)
        {
            package.Write(Id); package.Write(Object); package.Write(Character); package.Write(Peer); package.Write(PlayerId);
            package.Write(Power); package.Write((int)Phase); package.Write(Revision); package.Write(Radius); package.Write(Mass); package.Write(Item);
            package.Write(HeldSeconds); package.Write(ConcentrationSpent);
            package.Write((long)MinimumRevision);
            package.Write(LaunchConfirmed);package.Write(LaunchCount);package.Write(LaunchDurability);
            package.Write(Quick);package.Write(QuickRadius);package.Write(QuickPower);package.Write(QuickSpeed);package.Write(QuickCost);package.Write(QuickAim);
            if(Quick){Combat.Write(package);package.Write(QuickTarget);package.Write(QuickPrepareOrigin);package.Write(QuickTargetReason);}
            package.Write(ImpulseCost);package.Write(ImpulseSpeed);
        }
        internal static TelekinesisLease Read(ZPackage p)
        { var lease=new TelekinesisLease
        {
            Id = p.ReadString(), Object = p.ReadZDOID(), Character = p.ReadZDOID(), Peer = p.ReadLong(), PlayerId = p.ReadLong(),
            Power = p.ReadInt(), Phase = (TelekinesisPhase)p.ReadInt(), Revision = p.ReadInt(), Radius = p.ReadSingle(), Mass = p.ReadSingle(), Item = p.ReadBool(),
            HeldSeconds = p.ReadSingle(), ConcentrationSpent = p.ReadSingle(),
            MinimumRevision = (uint)p.ReadLong(),
            LaunchConfirmed=p.ReadBool(),LaunchCount=p.ReadInt(),LaunchDurability=p.ReadSingle(),
            Quick=p.ReadBool(),QuickRadius=p.ReadSingle(),QuickPower=p.ReadSingle(),QuickSpeed=p.ReadSingle(),QuickCost=p.ReadSingle(),QuickAim=p.ReadVector3(),
            Updated = Time.realtimeSinceStartup
        };
            if(lease.Quick){lease.Combat=QuickThrowCombatSettings.Read(p);lease.QuickTarget=p.ReadZDOID();lease.QuickPrepareOrigin=p.ReadVector3();lease.QuickTargetReason=p.ReadString();}
            if(p.GetPos()<p.Size())
            {
                var cost=p.ReadSingle();var speed=p.ReadSingle();
                if(ImpulseRules.ValidBalance(cost,speed,1f)&&cost>0f&&speed>=1f)
                {lease.ImpulseCost=cost;lease.ImpulseSpeed=speed;}
            }
            return lease;
        }
    }
}
