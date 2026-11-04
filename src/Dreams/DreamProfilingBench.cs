using System;
using System.Collections.Generic;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamProfilingBench
    {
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
            foreach (var layout in layouts)
            {
                DreamRoom room = null;
                try
                {
                    var geometry = new DreamPreparationProfile(layout, "geometry", true);
                    room = DreamRoom.Measurement(layout, region.position, geometry);
                    using (geometry.Measure(DreamStage.Sync)) Physics.SyncTransforms(); geometry.Finish(true);
                    var baseline = new DreamPreparationProfile(layout, "baseline-0.10.7", true);
                    bool before = DreamTraversalReference.Validate(room, out var previousFailure, baseline); baseline.Finish(before);
                    var optimized = new DreamPreparationProfile(layout, "optimized", true);
                    bool after = DreamFloorTraversal.Validate(room, out var currentFailure, optimized); optimized.Finish(after);
                    Debug.Log("[DreamProfile] comparison rooms=" + layout.rooms.Count + " same_result=" + (before == after) + " same_query_count=" + (baseline.Queries == optimized.Queries)
                        + " baseline_failure=" + previousFailure + " optimized_failure=" + currentFailure);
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