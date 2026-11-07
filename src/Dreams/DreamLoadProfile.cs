using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Separate elapsed waits from measured CPU work; no changes to saved data.
    internal sealed class DreamLoadProfile
    {
        private readonly long started = Stopwatch.GetTimestamp();
        private long phaseStarted = Stopwatch.GetTimestamp();
        private string phase = "request";
        private double worstFrame;
        private static readonly List<DreamLoadProfile> pending = new List<DreamLoadProfile>();
        private double elapsed;
        private int finishedFrame;
        private bool success;
        internal static double Elapsed(long start) => (Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
        internal static string Number(double value) => value.ToString("0.###",CultureInfo.InvariantCulture);
        internal void ObserveFrame() => worstFrame = Math.Max(worstFrame, Time.unscaledDeltaTime*1000d);
        internal void Phase(string next)
        {
            UnityEngine.Debug.Log("[DreamTransition] phase="+phase+" elapsed_ms="+Number(Elapsed(phaseStarted)));
            phase=next;phaseStarted=Stopwatch.GetTimestamp();
        }
        internal void Finish(bool success)
        {
            Phase("finished");
            elapsed=Elapsed(started);this.success=success;finishedFrame=Time.frameCount;pending.Add(this);
        }
        internal static void Flush()
        {
            for(int i=pending.Count-1;i>=0;i--)
            {
                var sample=pending[i]; if(Time.frameCount<=sample.finishedFrame) continue;
                sample.ObserveFrame();pending.RemoveAt(i);
                UnityEngine.Debug.Log("[DreamTransition] ok="+sample.success+" total_to_control_ms="+Number(sample.elapsed)+" worst_frame_ms="+Number(sample.worstFrame));
            }
        }
        internal static Scope Measure(string stage, bool force = false) => new Scope(stage,force);
        internal readonly struct Scope : IDisposable
        {
            private readonly string stage;
            private readonly long started;
            internal Scope(string stage,bool force) {this.stage=stage;started=force || DreamPreparationProfile.Enabled?Stopwatch.GetTimestamp():0;}
            public void Dispose()
            {
                if(started!=0) UnityEngine.Debug.Log("[DreamLoad] stage="+stage+" work_ms="+Number(Elapsed(started)));
            }
        }
    }
}
