using System;using System.Linq;using System.Collections.Generic;using ReddeqsUtilitySorcery.Dreams;
internal static class DreamGeneratorV4Checks
{
    internal static void Run(Action<bool,string> check)
    {
        var zero=new DreamRandom(0);check(zero.Next64()==0xE220A8397B1DCDAFUL && zero.Next64()==0x6E789E6AA1B965F4UL,"SplitMix64 matches the published zero-seed reference vector");
        for(uint seed=0;seed<2000;seed+=2)
            check(new DreamRandom(seed).Next64()!=new DreamRandom(seed+1).Next64(),"Low-bit seed distinction retained: "+seed);
        var themes=new Dictionary<Room.Theme,int>();var templates=new Dictionary<string,int>();var depths=new HashSet<int>();var leaves=new HashSet<int>();int maxRetry=0,repeat=0,edges=0;
        for(int seed=0;seed<1000;seed++)
        {
            var layout=DreamFloorPlanner.Generate(seed,1);maxRetry=Math.Max(maxRetry,layout.attempt);
            var theme=DreamFloorPlanner.Definition(layout.rooms[0].room).theme;themes[theme]=themes.GetValueOrDefault(theme)+1;
            int depth=DreamFloorPlanner.Depth(layout,layout.exit);depths.Add(depth);
            leaves.Add(layout.rooms.Count(r=>!layout.rooms.Any(c=>c.parent==layout.rooms.IndexOf(r))));
            check(depth>=12 && depth<=18 && layout.exit>=12 && Enumerable.Range(1,layout.exit).All(i=>layout.rooms[i].parent==i-1),"Seed "+seed+": main route is built first with 12-18 transitions");
            check(layout.rooms.Count>layout.exit+1 && Enumerable.Range(layout.exit+1,layout.rooms.Count-layout.exit-1).All(i=>DreamFloorPlanner.Depth(layout,i)<depth),"Seed "+seed+": side branches preserve the unique distant exit");
            foreach(var room in layout.rooms){templates[room.room]=templates.GetValueOrDefault(room.room)+1;if(room.parent>=0){edges++;if(room.room==layout.rooms[room.parent].room)repeat++;}}
        }
        check(themes.Count==1 && themes.ContainsKey(Room.Theme.ForestCrypt),"1000 new dungeon seeds respect the temporary ForestCrypt theme policy");
        check(templates.Count==DreamFloorPlanner.Catalog.Count(d=>!d.sunken) && templates.Values.All(n=>n>0),"All enabled ForestCrypt room templates participate across 1000 seeds");
        check(depths.Count==7 && leaves.Count>1 && repeat/(double)edges<.48,"Topology varies and consecutive repetition drops below the v3 baseline");
#if DREAM_DIAGNOSTICS
        foreach(int count in new[]{20,40})
        {
            var measurement=DreamFloorPlanner.MeasurementLayout(77,count);
            check(measurement.rooms.Count==count,"Future profiling layout prepares "+count+" native rooms");
            try {DreamFloorPlanner.Validate(measurement);throw new Exception("Measurement layout entered persistence");}
            catch(System.IO.InvalidDataException){check(true,"Production validation rejects "+count+"-room diagnostic layouts");}
        }
#endif
        System.Console.WriteLine("Generator4: max retry="+maxRetry+" themes="+string.Join(",",themes.Select(p=>p.Key+":"+p.Value))+" templates="+string.Join(",",templates.Select(p=>p.Key+":"+p.Value))+" repeat="+repeat/(double)edges);
    }
}
