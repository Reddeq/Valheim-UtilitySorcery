using System;using System.Linq;using System.Collections.Generic;using ReddeqsUtilitySorcery.Dreams;
internal static class DreamRegionAllocatorChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var zero=DreamRegionAllocator.Position(0);var one=DreamRegionAllocator.Position(1);
        check(zero.x==32 && zero.y==5000 && zero.z==32 && one.x==1056 && one.y==5000 && one.z==32,"Legacy slots 0 and 1 keep their exact positions");
        var list=new List<DreamAssignment>();for(int i=1;i<=24;i++)list.Add(DreamRegionAllocator.Find(i,list,_=>true));
        check(list.Select(a=>a.slot).Distinct().Count()==24 && list.Select(a=>a.player).Distinct().Count()==24,"More than three owners receive separate reserved regions");
        var saved=DreamCodec.Copy(new DreamRunJournal {world=123,assignments=list});DreamWorldStore.Validate(saved);
        var first=saved.assignments[0];var expected=DreamCodec.Encode(saved);
        check(ReferenceEquals(first,DreamRegionAllocator.Find(first.player,saved.assignments,_=>throw new Exception("Existing assignment was rechecked"))),"Journal reload returns the exact pre-existing owner assignment");
        DreamRegionAllocator.Find(90000,saved.assignments,_=>true);check(saved.assignments.Count==24 && DreamCodec.Encode(saved)==expected,"Finding another region never rewrites existing journal reservations");
        check(list.Skip(1).All(a=>a.player!=first.player && a.slot!=first.slot),"Another owner cannot receive the first player's assignment");
        var blocked=DreamRegionAllocator.Find(1234,new List<DreamAssignment>(),a=>a.slot>2);
        check(blocked.slot==3,"Foreign objects skip occupied candidate positions without moving existing reservations");
        var legacy=new DreamAssignment {player=700,slot=999,position=DreamFloorPlanner.P(-4000,6000,4000)};
        check(ReferenceEquals(legacy,DreamRegionAllocator.Find(700,new[]{legacy},_=>false)),"Legacy non-grid slot/coordinate data is returned without reassignment");
        var all=Enumerable.Range(0,DreamRegionAllocator.Capacity).Select(i=>new DreamAssignment {player=i+1,slot=i,position=DreamRegionAllocator.Position(i)}).ToList();
        double limit=DreamRegionAllocator.WorldRadius;
        check(all.All(a=>Math.Sqrt((double)a.position.x*a.position.x+(double)a.position.z*a.position.z)+128*Math.Sqrt(2)+40<=limit),"Every candidate reserves its full footprint inside the safe radial world limit");
        check(all.All(a=>all.All(b=>a==b || DreamRegionAllocator.DistanceSquared(a.position,b.position)>=1024d*1024)),"Every grid pair preserves at least 1024m horizontal separation");
        var full=DreamCodec.Encode(new DreamRunJournal {world=123,assignments=all});
        try {DreamRegionAllocator.Find(90000,all,_=>true);throw new Exception("Exhausted allocator succeeded");}
        catch(DreamRegionUnavailableException){check(true,"Exhausted finite coordinate space returns an explicit safe failure");}
        check(DreamCodec.Encode(new DreamRunJournal {world=123,assignments=all})==full,"Exhaustion never reclaims disconnected owners or changes persisted assignments");
        System.Console.WriteLine("Dream region capacity="+DreamRegionAllocator.Capacity);
    }
}