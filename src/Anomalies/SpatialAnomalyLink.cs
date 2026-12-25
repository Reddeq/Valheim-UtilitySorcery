using UnityEngine;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // One deterministic spatial relationship, used by owner presentation and
    // server ticket validation alike. No integration drift, physics, navmesh,
    // collision avoidance or corrective teleport of the anomaly.
    internal sealed class SpatialAnomalyLink
    {
        internal const float Radius=8f, Lifetime=60f, ClientReach=3f, ServerReach=3.25f;
        // Generous replication tolerance; the actual cast is validated and
        // paid for by ShiftTeleport before the owning client reports it.
        internal const float ReplicationTolerance=8f, MaximumShift=13f;
        private Vector3 offset,lastShiftDestination;
        private Vector3 repulsionInitialOffset, repulsionLastPoint;
        private float repulsionTravel;
        // Both client and authority use the local simulation clock for the
        // bond lifetime. A real single-player pause freezes it; network
        // retransmission/receipt clocks are deliberately independent.
        internal static float GameplayNow => Time.time;
        private float expires;
        internal bool Bound {get;private set;}
        internal int Shifts {get;private set;}
        internal bool TryBind(Vector3 anomaly,Vector3 player,float now)
        {
            if(Bound || !OdinCircleSelection.Finite(anomaly) || !OdinCircleSelection.Finite(player)
                || Vector3.Distance(anomaly,player+Vector3.up)>Radius)return false;
            offset=anomaly-player;expires=now+Lifetime;Shifts=0;Bound=true;
            return true;
        }
        internal Vector3 Position(Vector3 player)=>player+offset;
        internal void BeginRepulsion(Vector3 replicated)
        {
            repulsionInitialOffset = offset;
            repulsionLastPoint = replicated;
            repulsionTravel = 0f;
        }
        internal Vector3 RepulsionPosition(Vector3 replicated)
        {
            // Shift reports can be chained before ZDO replication catches up. Don't
            // let that unverified displacement move a zone shared with other players.
            repulsionTravel += Vector3.Distance(replicated, repulsionLastPoint);
            repulsionLastPoint = replicated;
            var adjustment = offset - repulsionInitialOffset;
            var distance = adjustment.magnitude;
            if (distance > repulsionTravel) adjustment *= repulsionTravel / distance;
            return replicated + repulsionInitialOffset + adjustment;
        }
        internal bool Expired(float now)=>Bound && now>=expires;
        internal float Remaining(float now)=>Bound?Mathf.Max(0f,expires-now):Lifetime;
        internal static bool NearReportedPoint(Vector3 replicated,Vector3 reported)=>
            OdinCircleSelection.Finite(reported) && Vector3.Distance(replicated,reported)<=ReplicationTolerance;
        // Allow the server's own recent heartbeat position, not arbitrary
        // client history, when the current transform has already advanced.
        internal static bool NearRecentPoint(Vector3 observed,float observedAt,Vector3 reported,float now)=>
            now>=observedAt && now-observedAt<=2.5f && NearReportedPoint(observed,reported);
        // Back-to-back casts may arrive before the character's next ZDO
        // position update. Use the last accepted destination as an additional
        // bounded reference, never a client-supplied anomaly position.
        internal bool NearLastShift(Vector3 origin)=>Bound && Shifts>0 && NearReportedPoint(lastShiftDestination,origin);
        internal bool TryShift(Vector3 origin,Vector3 destination,int ordinal,float now)
        {
            if(!Bound || Expired(now) || ordinal!=Shifts+1 || !OdinCircleSelection.Finite(origin)
                || !OdinCircleSelection.Finite(destination))return false;
            var delta=destination-origin;
            if(delta.sqrMagnitude<=.000001f || delta.sqrMagnitude>MaximumShift*MaximumShift)return false;
            offset-=delta;Shifts=ordinal;lastShiftDestination=destination;return true;
        }
        internal bool CanCapture(float now,float reach)=>
            Bound && !Expired(now) && Shifts>0 && (offset-Vector3.up).sqrMagnitude<=reach*reach;
        internal void Reset(){Bound=false;Shifts=0;offset=lastShiftDestination=Vector3.zero;expires=0f;}
    }
}
