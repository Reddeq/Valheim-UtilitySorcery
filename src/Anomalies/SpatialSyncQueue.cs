using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Predict movement locally, but send only the oldest unacknowledged
    // operation. A duplicate ACK never advances an unissued ordinal.
    internal sealed class SpatialSyncQueue
    {
        internal readonly struct Report
        {
            internal readonly int Ordinal;
            internal readonly Vector3 Origin,Destination;
            internal Report(int ordinal,Vector3 origin,Vector3 destination)
            {Ordinal=ordinal;Origin=origin;Destination=destination;}
        }
        private readonly Queue<Report> shifts=new Queue<Report>();
        private Report bind;
        private bool begun,confirmed;
        private int lastQueued,lastSent=-1;
        private float pendingSince,nextSend;
        internal bool Pending=>begun && (!confirmed || shifts.Count>0);
        internal bool Expired(float now)=>Pending && now-pendingSince>=8f;
        internal void Begin(Vector3 origin,float now)
        {
            Reset();begun=true;bind=new Report(0,origin,origin);
            pendingSince=nextSend=now;
        }
        internal void Enqueue(int ordinal,Vector3 origin,Vector3 destination,float now)
        {
            if(!begun || ordinal!=lastQueued+1)return;
            if(!Pending)pendingSince=nextSend=now;
            shifts.Enqueue(new Report(ordinal,origin,destination));lastQueued=ordinal;
        }
        internal bool TryNext(float now,out Report report)
        {
            report=default;
            if(!Pending || Expired(now) || now<nextSend)return false;
            report=!confirmed?bind:shifts.Peek();
            lastSent=report.Ordinal;nextSend=now+.4f;return true;
        }
        internal void Acknowledge(int ordinal,float now)
        {
            if(!Pending || ordinal<0 || ordinal>lastSent)return;
            bool advanced=false;
            if(!confirmed){confirmed=true;advanced=true;}
            while(shifts.Count>0 && shifts.Peek().Ordinal<=ordinal)
            {shifts.Dequeue();advanced=true;}
            if(advanced){pendingSince=nextSend=now;}
        }
        internal void Reset()
        {
            shifts.Clear();begun=confirmed=false;lastQueued=0;lastSent=-1;
            pendingSince=nextSend=0f;
        }
    }
}
