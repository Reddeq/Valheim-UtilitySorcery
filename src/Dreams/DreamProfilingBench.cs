using System;
using System.Collections.Generic;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamProfilingBench
    {
        private static bool optimizedFirst;
        internal static void Run(DreamWorldStore store, DreamFloorLayout saved)
        {
            if (!ZNet.instance || !ZNet.instance.IsServer() || ZNet.instance.IsDedicated() || store == null || DreamRoomCatalog.Current?.Ready != true)
            { Debug.LogWarning("[DreamProfile] Benchmarks require a local host with the catalog ready."); return; }
            // No assignment is saved. Synchronous execution cannot race a server entry
            // on Unity's main thread; the local-only geometry is removed before returning.
            DreamAssignment region;
            try { region = DreamRegionAllocator.Find(long.MinValue, store.Journal.assignments, a => store.Floors.IsVacant(a)); }
            catch (DreamRegionUnavailableException e) { Debug.LogWarning("[DreamProfile] " + e.Message); return; }
            var layouts = new List<DreamFloorLayout>(); if (saved != null) layouts.Add(saved);
            foreach (int count in new[] { 6, 10 })
                for (int seed = 0; seed < 1000; seed++)
                { var layout = DreamFloorPlanner.Generate(seed, 1); if (layout.rooms.Count == count) { layouts.Add(layout); break; } }
            layouts.Add(DreamFloorPlanner.MeasurementLayout(77, 20)); layouts.Add(DreamFloorPlanner.MeasurementLayout(77, 40));
            // A bounded native-physics acceptance pass covers every catalog template,
            // including rare terminal branches. No gallery or persisted run is created.
            var eligible=new HashSet<string>(Array.ConvertAll(DreamFloorPlanner.Catalog,d=>d.id));
            var seen = new HashSet<string>();
            foreach(var layout in layouts) foreach(var room in layout.rooms) if(eligible.Contains(room.room)) seen.Add(room.room);
            for(int seed=0;seen.Count<DreamFloorPlanner.Catalog.Length && seed<4096;seed++)
            {
                var layout=DreamFloorPlanner.Generate(seed,1);
                if(!layout.rooms.Exists(r=>!seen.Contains(r.room))) continue;
                layouts.Add(layout);foreach(var room in layout.rooms)seen.Add(room.room);
            }
            Debug.Log("[DreamProfile] catalog coverage="+seen.Count+"/"+DreamFloorPlanner.Catalog.Length+" layouts="+layouts.Count);
            optimizedFirst = !optimizedFirst;
            foreach (var layout in layouts)
            {
                DreamRoom room = null;
                try
                {
                    var geometry = new DreamPreparationProfile(layout, "geometry", true);
                    room = DreamRoom.Measurement(layout, region.position, geometry);
                    using (geometry.Measure(DreamStage.Sync)) Physics.SyncTransforms(); geometry.Finish(true);
                    (bool valid, string failure, int queries) Measure(bool reference)
                    {
                        var profile = new DreamPreparationProfile(layout, reference ? "baseline-0.10.7" : "optimized", true);
                        string failure;
                        bool valid = reference ? DreamTraversalReference.Validate(room, out failure, profile) : DreamFloorTraversal.Validate(room, out failure, profile);
                        profile.Finish(valid); return (valid, failure, profile.Queries);
                    }
                    var first = Measure(!optimizedFirst); var second = Measure(optimizedFirst);
                    var baseline = optimizedFirst ? second : first; var optimized = optimizedFirst ? first : second;
                    Debug.Log("[DreamProfile] comparison rooms=" + layout.rooms.Count + " same_result=" + (baseline.valid == optimized.valid) + " same_query_count=" + (baseline.queries == optimized.queries)
                        + " baseline_failure=" + baseline.failure + " optimized_failure=" + optimized.failure);
                }
                finally
                {
                    // Explicit benchmark teardown, never an OnDisable/OnDestroy callback.
                    if (room) UnityEngine.Object.DestroyImmediate(room.gameObject);
                    Physics.SyncTransforms();
                }
            }
        }
    }
}