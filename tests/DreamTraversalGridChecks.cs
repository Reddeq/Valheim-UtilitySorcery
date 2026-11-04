using System;using System.Linq;using System.Diagnostics;using System.IO;using System.Runtime.Serialization.Json;using ReddeqsUtilitySorcery.Dreams;
internal static class DreamTraversalGridChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var name in new[]{"DreamFloor-v1","DreamFloor-v2","DreamFloor-v3-ForestCrypt","DreamFloor-v3-SunkenCrypt"})
        {
            using var stream=typeof(DreamTraversalGridChecks).Assembly.GetManifestResourceStream(name+".json");
            var layout=(DreamFloorLayout)new DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(stream);
            check(new DreamTraversalGrid(layout).Points().SequenceEqual(DreamTraversalGrid.Baseline(layout)),"Exact 0.325m candidate grid retained for "+name);
        }
        for(int seed=0;seed<1000;seed++)
        {
            var layout=DreamFloorPlanner.Generate(seed,1);var actual=new DreamTraversalGrid(layout).Points().ToArray();
            check(actual.SequenceEqual(DreamTraversalGrid.Baseline(layout)) && actual.Distinct().Count()==actual.Length,"Grid seed "+seed+": identical ordered samples with no duplicate physics queries");
        }
        foreach(int count in new[]{6,10,20,40})
        {
            DreamFloorLayout layout=null;
            if(count>10)layout=DreamFloorPlanner.MeasurementLayout(77,count);
            else for(int seed=0;seed<1000;seed++){var candidate=DreamFloorPlanner.Generate(seed,1);if(candidate.rooms.Count==count){layout=candidate;break;}}
            // This measures managed candidate filtering only, never Unity Physics.
            int observed=0;double Run(bool optimized)
            {
                var clock=Stopwatch.StartNew();for(int repeat=0;repeat<10;repeat++)
                    observed=optimized?new DreamTraversalGrid(layout).Points().Count():DreamTraversalGrid.Baseline(layout).Count();
                return clock.Elapsed.TotalMilliseconds/10;
            }
            Run(false);Run(true);double baseline=Run(false),current=Run(true);
            check(new DreamTraversalGrid(layout).Points().SequenceEqual(DreamTraversalGrid.Baseline(layout)),"Measurement grid parity: "+count+" rooms");
            System.Console.WriteLine("Managed grid only: rooms="+count+" candidates="+observed+" baseline_ms="+baseline.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" optimized_ms="+current.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}