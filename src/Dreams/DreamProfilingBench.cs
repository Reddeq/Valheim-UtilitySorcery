using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using UnityEngine;
using Debug = UnityEngine.Debug;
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
            layouts.Add(DreamFloorPlanner.Generate(294140637,2));
            foreach (int count in new[] { 6, 10 })
                for (int seed = 0; seed < 1000; seed++)
                { var layout = DreamFloorPlanner.Generate(seed, 1); if (layout.rooms.Count == count) { layouts.Add(layout); break; } }
            layouts.Add(DreamFloorPlanner.MeasurementLayout(77, 20)); layouts.Add(DreamFloorPlanner.MeasurementLayout(77, 40));
            // A bounded native-physics acceptance pass covers every catalog template,
            // including rare terminal branches. No gallery or persisted run is created.
            var eligible=new HashSet<string>(Array.ConvertAll(DreamFloorPlanner.Catalog,d=>d.id));
            var eligibleCaps=new HashSet<string>(Array.ConvertAll(DreamEndCaps.Catalog,d=>d.id));
            var seen=new HashSet<string>();var seenCaps=new HashSet<string>();
            void Remember(DreamFloorLayout layout)
            {
                foreach(var room in layout.rooms)if(eligible.Contains(room.room))seen.Add(room.room);
                foreach(var cap in layout.caps)
                {
                    var id=DreamEndCaps.Placement(layout.rooms[cap.room],cap.port,layout.catalog,cap.template).room;
                    if(eligibleCaps.Contains(id))seenCaps.Add(id);
                }
            }
            foreach(var layout in layouts)Remember(layout);
            for(int seed=0;(seen.Count<eligible.Count || seenCaps.Count<eligibleCaps.Count) && seed<4096;seed++)
            {
                var layout=DreamFloorPlanner.Generate(seed,1);
                if(!layout.rooms.Exists(r=>!seen.Contains(r.room)) && !layout.caps.Exists(c=>!seenCaps.Contains(c.template)))continue;
                layouts.Add(layout);Remember(layout);
            }
            Debug.Log("[DreamProfile] catalog coverage="+seen.Count+"/"+eligible.Count+" cap coverage="+seenCaps.Count+"/"+eligibleCaps.Count+" layouts="+layouts.Count);
            optimizedFirst = !optimizedFirst;
            foreach (var layout in layouts)
            {
                (bool valid, string failure, int queries, double ms) Measure(bool traversal)
                {
                    DreamRoom room=null;bool valid=false;string failure=null;
                    var profile=new DreamPreparationProfile(layout,traversal?"with-traversal":"without-traversal",true);
                    var clock=Stopwatch.StartNew();
                    try
                    {
                        room=DreamRoom.Measurement(layout,region.position,profile);
                        using(profile.Measure(DreamStage.Sync)) Physics.SyncTransforms();
                        using(profile.Measure(DreamStage.Colliders)) room.DiagnoseGeometry();
                        profile.ObserveGeometry(room.gameObject);
                        valid=!traversal || DreamFloorTraversal.Validate(room,out failure,profile);
                        if(valid)using(profile.Measure(DreamStage.Atmosphere))room.gameObject.AddComponent<DreamAtmosphereController>().Prepare(room);
                        clock.Stop();profile.Finish(valid);
                        return(valid,failure,profile.Queries,clock.Elapsed.TotalMilliseconds);
                    }
                    finally
                    {
                        // Identical cold geometry for each variant; teardown is outside
                        // the measured interval. No root, checkpoint or ZDO is saved.
                        if(room)UnityEngine.Object.DestroyImmediate(room.gameObject);
                        Physics.SyncTransforms();
                    }
                }
                for(int repeat=0;repeat<3;repeat++)
                {
                    optimizedFirst=!optimizedFirst;
                    var first=Measure(!optimizedFirst);var second=Measure(optimizedFirst);
                    var before=optimizedFirst?second:first;var after=optimizedFirst?first:second;
                    string Number(double value)=>value.ToString("0.###",CultureInfo.InvariantCulture);
                    Debug.Log("[DreamProfile] preparation comparison seed="+layout.seed+" floor="+layout.floor+" rooms="+layout.rooms.Count+" repeat="+repeat
                        +" with_traversal_ms="+Number(before.ms)+" without_traversal_ms="+Number(after.ms)+" delta_ms="+Number(before.ms-after.ms)
                        +" with_queries="+before.queries+" without_queries="+after.queries+" diagnostic_valid="+before.valid+" diagnostic_failure="+before.failure);
                }
            }
        }
    }
}
