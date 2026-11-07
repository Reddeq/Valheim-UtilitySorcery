using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal enum DreamStage { Rooms, Caps, Exits, Sync, CapsValidation, Grid, Physics, Connectivity, ExitValidation, Terrain, Decorations, Colliders, ArenaValidation, Atmosphere, ArenaCatalog, Region }
    internal sealed class DreamPreparationProfile
    {
        internal static bool Enabled;
        private static readonly List<DreamPreparationProfile> pending = new List<DreamPreparationProfile>();
        private static readonly Dictionary<string, Queue<(double work, double frame)>> history = new Dictionary<string, Queue<(double work, double frame)>>();
        internal readonly bool Capture;
        private readonly long[] ticks = new long[Enum.GetValues(typeof(DreamStage)).Length]; private readonly long started;
        private readonly long readyStarted;
        private readonly DreamFloorLayout layout; private readonly string mode;
        private double total, readyElapsed; private int frame; private bool success;
        private double worstFrame;
        private int objects,meshRenderers,colliders,lights;
        private bool geometryObserved;
        internal int Queries { get; private set; }
        internal DreamPreparationProfile(DreamFloorLayout layout, string mode = "floor", bool force = false, long readyStarted = 0)
        { this.layout = layout; this.mode = layout.kind == DreamFloorKind.Arena ? "arena" : mode; Capture = force || Enabled || layout.kind == DreamFloorKind.Arena; started = Capture ? Stopwatch.GetTimestamp() : 0; this.readyStarted = readyStarted > 0 ? readyStarted : started; }
        internal readonly struct Scope : IDisposable
        {
            private readonly DreamPreparationProfile owner; private readonly DreamStage stage; private readonly long start, physics;
            internal Scope(DreamPreparationProfile owner, DreamStage stage)
            { this.owner = owner; this.stage = stage; start = owner.Capture ? Stopwatch.GetTimestamp() : 0; physics = owner.ticks[(int)DreamStage.Physics]; }
            public void Dispose()
            { if (owner.Capture) owner.ticks[(int)stage] += Stopwatch.GetTimestamp() - start - (stage == DreamStage.Grid || stage == DreamStage.ArenaValidation ? owner.ticks[(int)DreamStage.Physics] - physics : 0); }
        }
        internal Scope Measure(DreamStage stage) => new Scope(this, stage);
        private long StartQuery() => Capture ? Stopwatch.GetTimestamp() : 0;
        private void EndQuery(long start) { if (Capture) { ticks[(int)DreamStage.Physics] += Stopwatch.GetTimestamp() - start; Queries++; } }
        internal bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance, int mask, QueryTriggerInteraction trigger)
        { long start = StartQuery(); bool result = Physics.Raycast(origin, direction, out hit, distance, mask, trigger); EndQuery(start); return result; }
        internal bool CheckCapsule(Vector3 a, Vector3 b, float radius, int mask, QueryTriggerInteraction trigger)
        { long start = StartQuery(); bool result = Physics.CheckCapsule(a, b, radius, mask, trigger); EndQuery(start); return result; }
#if DREAM_DIAGNOSTICS
        internal RaycastHit[] CapsuleCastAll(Vector3 a,Vector3 b,float radius,Vector3 direction,float distance,int mask)
        {long start=StartQuery();var result=Physics.CapsuleCastAll(a,b,radius,direction,distance,mask,QueryTriggerInteraction.Ignore);EndQuery(start);return result;}
#endif
        internal bool ColliderRaycast(Collider collider, Ray ray, float distance)
        { long start = StartQuery(); bool result = collider.Raycast(ray, out _, distance); EndQuery(start); return result; }
        internal void ObserveGeometry(GameObject root)
        {
            if(!Capture) return;
            geometryObserved=true;objects=root.GetComponentsInChildren<Transform>(true).Length;
            meshRenderers=root.GetComponentsInChildren<MeshRenderer>(true).Length;
            colliders=root.GetComponentsInChildren<Collider>(true).Length;
            lights=root.GetComponentsInChildren<Light>(true).Length;
        }
        internal void ObserveFrame() { if (Capture) worstFrame = Math.Max(worstFrame, Time.unscaledDeltaTime * 1000d); }
        internal void Finish(bool success)
        { if (!Capture) return; total = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency; readyElapsed = (Stopwatch.GetTimestamp() - readyStarted) * 1000d / Stopwatch.Frequency; this.success = success; frame = Time.frameCount; pending.Add(this); }
        internal static void Flush()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var p = pending[i]; if (Time.frameCount <= p.frame) continue; pending.RemoveAt(i);
                string key = p.mode + ":" + (p.layout.rooms?.Count ?? 0);
                if (!history.TryGetValue(key, out var samples)) history[key] = samples = new Queue<(double work, double frame)>();
                samples.Enqueue((p.total, Time.unscaledDeltaTime * 1000d)); if (samples.Count > 64) samples.Dequeue();
                string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
                var stages = string.Join(" ", Enumerable.Range(0, p.ticks.Length).Select(n => ((DreamStage)n).ToString().ToLowerInvariant() + "_ms=" + Number(p.ticks[n] * 1000d / Stopwatch.Frequency)));
                var catalog = DreamRoomCatalog.Current;
                UnityEngine.Debug.Log("[DreamProfile] mode=" + p.mode + " seed=" + p.layout.seed + " rooms=" + (p.layout.rooms?.Count ?? 0) + " ok=" + p.success + " queries=" + p.Queries
                    + (p.geometryObserved ? " objects="+p.objects+" meshes="+p.meshRenderers+" colliders="+p.colliders+" lights="+p.lights : "")
                    + " " + stages + " work_ms=" + Number(p.ticks.Sum() * 1000d / Stopwatch.Frequency) + " ready_elapsed_ms=" + Number(p.readyElapsed) + " total_ms=" + Number(p.total) + " average_ms=" + Number(samples.Average(s => s.work)) + " worst_ms=" + Number(samples.Max(s => s.work))
                    + " staged_worst_frame_ms=" + Number(p.worstFrame) + " worst_observed_frame_ms=" + Number(samples.Max(s => s.frame)) + " observed_frame_ms=" + Number(Time.unscaledDeltaTime * 1000d) + " catalog_load_wait_ms=" + Number(catalog?.LoadWaitMs ?? 0) + " catalog_prepare_ms=" + Number(catalog?.PreparationMs ?? 0) + " catalog_total_ms=" + Number(catalog?.TotalMs ?? 0) + " catalog_worst_frame_ms=" + Number(catalog?.WorstFrameMs ?? 0));
            }
        }
    }
}
