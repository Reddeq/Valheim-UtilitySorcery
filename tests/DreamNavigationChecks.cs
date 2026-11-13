using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamNavigationChecks
{
    private static DreamPoint P(float x,float y,float z)=>DreamFloorPlanner.P(x,y,z);
    private static DreamPoint At(DreamPassage passage,float side,float x=0,float lift=.15f)=>DreamFloorPlanner.Add(passage.Center,
        DreamFloorPlanner.Rotate(P(x,-passage.Height/2+lift,side),passage.Turn));
    internal static void Run(Action<bool,string> check)
    {
        var timer=Stopwatch.StartNew();int minimum=int.MaxValue,maximum=0,edges=0,caps=0;
        DreamFloorLayout sample=null;
        for(int seed=0;seed<1000;seed++)
        {
            var layout=DreamFloorPlanner.Generate(seed,new[]{1,3,10,30}[seed%4]);
            var graph=new DreamPassageGraph(layout);
            var copy=new DreamPassageGraph(DreamCodec.Copy(layout));
            var regenerated=new DreamPassageGraph(DreamFloorPlanner.Generate(seed,layout.floor));
            void Require(bool condition,string message){if(!condition)throw new Exception("seed="+seed+" "+message);}
            int realCaps=layout.caps.Count(c=> {var size=DreamFloorPlanner.Definition(DreamEndCaps.Placement(layout.rooms[c.room],c.port,layout.catalog,c.template).room).size;return size.x>.05f && size.z>.05f;});
            Require(graph.Sections.Count==layout.rooms.Count+realCaps && graph.Passages.Count==layout.rooms.Count-1+realCaps,"all and only real connections");
            Require(graph.ById.Count==graph.Passages.Count,"unique physical IDs");
            Require(graph.Locate(layout.spawn,1.8f)==layout.spawnRoom,"saved spawn bounds identify the actual starting section");
            Require(graph.Passages.Count==copy.Passages.Count && graph.Passages.Count==regenerated.Passages.Count,"deterministic count");
            for(int i=0;i<graph.Passages.Count;i++)
            {
                var p=graph.Passages[i];var q=copy.Passages[i];var r=regenerated.Passages[i];
                Require(p.Id==q.Id && p.Id==r.Id && p.A==r.A && p.B==r.B && p.Center.Equals(r.Center) && p.Center.Equals(q.Center)
                    && p.Turn==r.Turn && p.Width==r.Width && p.Height==r.Height,"stable saved geometry");
                Require(p.Crosses(At(p,-.4f),At(p,.4f),.35f,1.8f) && p.Crosses(At(p,.4f),At(p,-.4f),.35f,1.8f),"bidirectional bounded plane");
                Require(!p.Crosses(At(p,-.4f),At(p,-.02f),.35f,1.8f)
                    && !p.Crosses(At(p,-.4f,p.Width/2+1),At(p,.4f,p.Width/2+1),.35f,1.8f),"approach and wall excluded");
            }
            // Independent reverse BFS is the shortest-distance oracle for every section.
            var distance=Enumerable.Repeat(-1,graph.Sections.Count).ToArray();distance[graph.Target]=0;
            var queue=new Queue<int>();queue.Enqueue(graph.Target);
            while(queue.Count>0)
            {
                int node=queue.Dequeue();
                foreach(var edge in graph.Passages.Where(p=>p.A==node || p.B==node))
                {int other=edge.Other(node);if(distance[other]>=0)continue;distance[other]=distance[node]+1;queue.Enqueue(other);}
            }
            for(int section=0;section<distance.Length;section++)
            {
                int next=graph.Next(section);
                Require(distance[section]>=0 && graph.Distance(section)==distance[section],"BFS reaches all sections");
                Require(section==graph.Target ? next==-1 : next>=0 && distance[graph.Passages[next].Other(section)]==distance[section]-1,"one shortest first passage, including dead ends");
            }
            Require(graph.Sections[graph.Target].Contains(layout.next,.1f),"candle belongs to routed section");
            minimum=Math.Min(minimum,graph.Sections.Count);maximum=Math.Max(maximum,graph.Sections.Count);edges+=graph.Passages.Count;caps+=realCaps;sample??=layout;
        }
        check(true,"1000 regenerated and serialized seeds: deterministic physical passages, cap filtering, bounded crossings and independent shortest-path BFS; nodes="+minimum+".."+maximum+" edges="+edges+" walkableCaps="+caps+" elapsed_ms="+timer.ElapsedMilliseconds);
        Historical(check);
        Caps(check);
        Routing(check);
        Tracking(check);
        Persistence(check,sample);
        var world=new DreamPassageGraph(sample,P(128,5000,-128));var local=new DreamPassageGraph(sample);
        check(world.Passages.Select((p,i)=>p.WorldCenter.Equals(DreamFloorPlanner.Add(P(128,5000,-128),local.Passages[i].Center))).All(v=>v),"Registry carries world centers without changing local crossing geometry");
        Cost(check);
    }
    private static void Historical(Action<bool,string> check)
    {
        foreach(string name in typeof(DreamNavigationChecks).Assembly.GetManifestResourceNames().Where(n=>n.StartsWith("DreamFloor-v",StringComparison.Ordinal)))
        {
            using var stream=typeof(DreamNavigationChecks).Assembly.GetManifestResourceStream(name);
            var layout=(DreamFloorLayout)new DataContractJsonSerializer(typeof(DreamFloorLayout)).ReadObject(stream);
            var graph=new DreamPassageGraph(layout);
            check(Enumerable.Range(0,graph.Sections.Count).All(s=>graph.Distance(s)>=0) && graph.Sections[graph.Target].Contains(layout.next,.2f),name+": saved geometry routes to historical next-floor anchor");
            if(layout.generator<3)check(graph.Passages.Count==2*(layout.rooms.Count-1) && graph.Sections.Count==2*layout.rooms.Count-1,name+": adapters have two physical passages and their own section");
        }
    }
    private static DreamPassageGraph Pair()
    {
        var graph=new DreamPassageGraph();
        graph.AddSection(new DreamVolume {min=P(-3,-1,-3),max=P(3,4,0)});
        graph.AddSection(new DreamVolume {min=P(-3,-1,0),max=P(3,4,3)});
        graph.Add("door",0,1,P(0,0,0),0,2,3);graph.Route(1);return graph;
    }
    internal static void Caps(Action<bool,string> check)
    {
        // Catalog geometry fixtures: only the closure under test is attached.
        // No generated floor, save or catalog is altered to manufacture a passage.
        foreach(var cap in DreamEndCaps.Catalog)
        {
            var parent=DreamFloorPlanner.Catalog.First(r=>Enumerable.Range(0,r.ports.Length).Any(p=>DreamEndCaps.Matches(cap,r,p)));
            int port=Enumerable.Range(0,parent.ports.Length).First(p=>DreamEndCaps.Matches(cap,parent,p));
            var layout=new DreamFloorLayout {generator=14,catalog=3,rooms=new List<DreamPlacement>{new DreamPlacement {room=parent.id}},
                caps=new List<DreamCap>{new DreamCap {room=0,port=port,template=cap.id}}};
            var graph=new DreamPassageGraph(layout);
            check(graph.Passages.All(p=>!p.VeilAllowed),"No veil on native closure regardless of footprint: "+cap.id);
            if(cap.size.x<=.05f || cap.size.z<=.05f)
                check(graph.Passages.Count==0,"Thin wall cap still has no physical transition: "+cap.id);
            else
            {
                layout.nextRoom=1;var routed=new DreamPassageGraph(layout);
                check(routed.Target==1 && routed.Next(0)==0 && !routed.Passages[0].VeilAllowed,
                    "Volumetric cap keeps candle routing without fog: "+cap.id);
                var run=new DreamRun {layout=layout,exploredPassages=new List<string>{routed.Passages[0].Id}};
                DreamPassageState.Validate(run);
                check(true,"Existing explored closure ID remains save-compatible: "+cap.id);
            }
        }
        var floor=DreamFloorPlanner.Generate(7,1);var real=new DreamPassageGraph(floor);
        check(real.Passages.Where(p=>p.B<floor.rooms.Count).All(p=>p.VeilAllowed)
            && real.Passages.Where(p=>p.B>=floor.rooms.Count).All(p=>!p.VeilAllowed),
            "Generated floor keeps veils on room connections and excludes all cap connections");
    }
    private static void Routing(Action<bool,string> check)
    {
        var graph=Pair();graph.AddSection(new DreamVolume {min=P(8,0,0),max=P(12,4,4)});
        graph.AddSection(new DreamVolume {min=P(14,0,0),max=P(18,4,4)});
        graph.Add("alternate",0,2,P(0,0,0),0,2,3);graph.Add("cycle",2,1,P(0,0,0),0,2,3);
        graph.Add("dead-end",2,3,P(0,0,0),0,2,3);graph.Add("door-parallel",0,1,P(2,0,0),0,2,3);
        graph.Route(1);
        check(graph.Passages.Count==5 && graph.Next(0)==0 && graph.Next(1)==-1 && graph.Passages[graph.Next(3)].Id=="dead-end",
            "Cycle, parallel physical doors, deterministic tie, dead-end return and candle-room off");
        var selected=graph.Next(0);for(int i=0;i<100;i++)graph.Route(1);
        check(graph.Next(0)==selected && graph.Distance(3)==2,"Repeated BFS preserves deterministic equal-length route");
    }
    internal static void Tracking(Action<bool,string> check)
    {
        for(int turn=0;turn<4;turn++)
        {
            var p=new DreamPassage {Id="rotation",Turn=turn,Width=2,Height=3,Center=P(8,1.5f,-4)};
            check(p.Crosses(At(p,-.5f),At(p,.5f),.35f,1.8f) && !p.Crosses(At(p,-.5f,2),At(p,.5f,2),.35f,1.8f),"Cardinal rotated aperture "+turn);
            check(p.Crosses(At(p,-.5f,1.25f),At(p,.5f,1.25f),.35f,1.8f)
                && p.Crosses(At(p,-.5f,0,1),At(p,.5f,0,1),.35f,1.8f)
                && !p.Crosses(At(p,-.5f,0,3.5f),At(p,.5f,0,3.5f),.35f,1.8f),"Capsule sides, jump and above-ceiling rejection "+turn);
        }
        var graph=Pair();var tracker=new DreamPassageTracking(graph);int crosses=0;
        Action<DreamPassage,DreamPoint,DreamPoint> crossed=(p,a,b)=>crosses++;
        void Tick(float z)=>tracker.Tick(P(0,.15f,z),.02f,.35f,1.8f,crossed);
        Tick(-.5f);Tick(-.05f);Tick(0);Tick(.04f);Tick(-.06f);Tick(-.3f);
        check(crosses==0 && tracker.Section==0 && graph.Next(tracker.Section)==0,"Approach, touch, boundary jitter and turn back do not explore or switch section");
        Tick(.05f);Tick(.3f);
        check(crosses==1 && tracker.Section==1 && graph.Next(tracker.Section)==-1,"Confirmed first crossing changes section and turns guidance off at candle");
        Tick(.05f);Tick(-.05f);Tick(.04f);Tick(.3f);
        check(crosses==1 && tracker.Section==1,"Dead band preserves confirmed room at doorway");
        Tick(-.3f);
        check(crosses==2 && tracker.Section==0 && graph.Next(tracker.Section)==0,"Crossing back restores correct direction");
        tracker.Reset();Tick(.4f);
        check(crosses==2 && tracker.Section==1,"Restored position initializes current room without crossing");
        Tick(-2.8f);
        check(crosses==2,"Sudden displacement never sweeps intervening portals");
        tracker.Reset();Tick(-.3f);tracker.Reset();Tick(.3f);
        check(crosses==2,"Explicit Shift invalidation prevents even a short teleport crossing");
        check(!DreamPassageTracking.Continuous(P(0,0,0),P(0,0,1),.6f),"Loading/frame gaps invalidate movement samples");
        tracker.Reset(true);
        check(tracker.Section==1,"Pausing content interaction preserves confirmed section and guidance");
        Tick(-.3f);
        check(tracker.Section==0 && crosses==2,"Resuming samples current position without treating a paused move as a crossing");
        var portal=graph.Passages[0];var before=At(portal,-.4f);var after=At(portal,.4f);
        check(DreamPassageState.Accept(graph,"door",before,after,after,.35f,1.8f)
            && !DreamPassageState.Accept(graph,"foreign",before,after,after,.35f,1.8f)
            && !DreamPassageState.Accept(graph,"door",before,after,P(10,0,0),.35f,1.8f)
            && !DreamPassageState.Accept(graph,"door",At(portal,-.02f),after,after,.35f,1.8f),"Authority rejects unknown, remote and unconfirmed crossings");
        var run=new DreamRun {id="session",player=3,peer=7,revision=2,floor=4,state=DreamRunState.Active,layout=new DreamFloorLayout()};
        check(DreamPassageState.CanExplore(run,7,3,"session",2,4)
            && !DreamPassageState.CanExplore(run,8,3,"session",2,4) && !DreamPassageState.CanExplore(run,7,4,"session",2,4)
            && !DreamPassageState.CanExplore(run,7,3,"foreign",2,4) && !DreamPassageState.CanExplore(run,7,3,"session",1,4)
            && !DreamPassageState.CanExplore(run,7,3,"session",2,3),"Exploration authority isolates peer, player, run, revision and floor");
        run.state=DreamRunState.Suspended;
        check(!DreamPassageState.CanExplore(run,7,3,"session",2,4),"Suspended sessions reject new exploration");
    }
    private static void Persistence(Action<bool,string> check,DreamFloorLayout layout)
    {
        var graph=new DreamPassageGraph(layout);
        var run=new DreamRun {id=Guid.NewGuid().ToString("N"),world=123,player=456,slot=0,seed=layout.seed,floor=layout.floor,
            layout=layout,content=DreamLootPlanner.Generate(layout),state=DreamRunState.Active,confirmed=true,checkpoint=3,
            character=new DreamCharacterState {inventory="AQID",health=25,maxHealth=25,stamina=50,maxStamina=50}};
        run.exploredPassages=new List<string> {graph.Passages[0].Id,graph.Passages[1].Id};
        run.destination=layout.spawn;run.character.position=layout.spawn;
        var journal=new DreamRunJournal {world=run.world};journal.runs.Add(run);
        journal.assignments.Add(new DreamAssignment {player=run.player,slot=0,position=P(32,5000,32)});
        string path=Path.Combine(Path.GetTempPath(),"dream-navigation-"+Guid.NewGuid().ToString("N"));
        try
        {
            DreamCodec.AtomicWrite(path,journal,DreamWorldStore.Validate);
            var restored=DreamCodec.Decode<DreamRunJournal>(File.ReadAllText(path));DreamWorldStore.Validate(restored);
            DreamRunRules.RecoverAfterRestart(restored.runs[0]);
            check(restored.runs[0].exploredPassages.SequenceEqual(run.exploredPassages) && restored.runs[0].state==DreamRunState.Suspended,"Atomic server journal restart preserves only explored passage IDs");
        }
        finally {foreach(string suffix in new[]{"",".tmp",".bak"})if(File.Exists(path+suffix))File.Delete(path+suffix);}
        var archive=new DreamArchive {player=run.player};archive.runs.Add(run);
        var encoded=DreamPersistence.PrepareArchive(archive,run);
        check(DreamCodec.Decode<DreamArchive>(encoded).runs[0].exploredPassages.SequenceEqual(run.exploredPassages),"Character archive retains explored IDs");
        var unrelated=DreamCodec.Copy(run);unrelated.id=Guid.NewGuid().ToString("N");unrelated.player++;
        unrelated.exploredPassages.Clear();check(run.exploredPassages.Count==2,"Other player's exploration is isolated");
        var previous=DreamCodec.Copy(run);DreamRunRules.Advance(run,DreamCodec.Copy(run.character),run.checkpoint+1);run.previousFloor=previous;
        check(run.exploredPassages==null && run.previousFloor.exploredPassages.Count==2,"New floor starts unexplored and retains rollback state");
        DreamRunRules.RecoverAfterRestart(run);
        check(run.exploredPassages.SequenceEqual(previous.exploredPassages),"Interrupted floor transition restores previous exploration");
        run.exploredPassages.Add(run.exploredPassages[0]);
        try {DreamPassageState.Validate(run);throw new Exception("duplicate accepted");}catch(InvalidDataException){check(true,"Duplicate explored IDs rejected");}
        run.exploredPassages=new List<string>{"foreign"};
        try {DreamPassageState.Validate(run);throw new Exception("foreign accepted");}catch(InvalidDataException){check(true,"Unknown explored IDs rejected");}
        run.exploredPassages=null;DreamPassageState.Validate(run);check(true,"Historical missing exploration field starts empty");
    }
    private static void Cost(Action<bool,string> check)
    {
        foreach(int count in new[]{2,40,256})
        {
            var graph=new DreamPassageGraph();
            for(int i=0;i<count;i++)
            {
                graph.AddSection(new DreamVolume {min=P(-2,-1,i*4-4),max=P(2,4,i*4)});
                if(i>0)graph.Add("cost-"+i,i-1,i,P(0,0,i*4-4),0,2,3);
            }
            graph.Route(count-1);var tracker=new DreamPassageTracking(graph);
            for(int i=0;i<100;i++)tracker.Tick(P(0,.15f,-2),.02f,.35f,1.8f,null);
            long allocated=GC.GetAllocatedBytesForCurrentThread();var watch=Stopwatch.StartNew();
            for(int i=0;i<10000;i++)tracker.Tick(P(0,.15f,-2+(i%2)*.01f),.02f,.35f,1.8f,null);
            watch.Stop();allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
            check(allocated<1024,"Idle tracker for "+count+" sections: 10000 samples, allocated="+allocated+" bytes elapsed_ms="+watch.ElapsedMilliseconds);
        }
    }
}
