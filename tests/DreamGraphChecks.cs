using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamGraphChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var seen=new HashSet<string>();bool terminal=false,multilevel=false;int lastSeed=0;
        // Check actual planner output and its persisted copy independently by BFS,
        // including each new template; no Unity samples define graph connectivity.
        for(int seed=0;seed<512;seed++)
        {
            var layout=DreamCodec.Copy(DreamFloorPlanner.Generate(seed,2));
            if(layout.rooms.All(p=>seen.Contains(p.room)))continue;
            lastSeed=seed;DreamFloorPlanner.Validate(layout);
            var graph=Enumerable.Range(0,layout.rooms.Count).Select(_=>new List<int>()).ToArray();
            var consumed=new HashSet<(int,int)>();
            for(int i=1;i<layout.rooms.Count;i++)
            {
                var child=layout.rooms[i];var parent=layout.rooms[child.parent];
                var a=DreamFloorPlanner.Definition(parent.room).ports[child.parentPort];var b=DreamFloorPlanner.Definition(child.room).ports[child.port];
                graph[i].Add(child.parent);graph[child.parent].Add(i);
                var delta=DreamFloorPlanner.Sub(DreamFloorPlanner.Port(parent,child.parentPort),DreamFloorPlanner.Port(child,child.port));
                check(delta.x*delta.x+delta.y*delta.y+delta.z*delta.z<.000001f && a.connectable && b.connectable
                    && a.type==b.type && a.width==b.width && a.height==b.height
                    && (parent.turn+a.outward+2)%4==(child.turn+b.outward)%4,"Exact matching, opposite native ports at seed="+seed+" room="+i);
                check(consumed.Add((child.parent,child.parentPort)) && consumed.Add((i,child.port)),"Graph ports are consumed exactly once seed="+seed+" room="+i);
            }
            foreach(var cap in layout.caps)check(consumed.Add((cap.room,cap.port)),"Caps close only unused graph ports seed="+seed);
            check(consumed.Count==layout.rooms.Sum(p=>DreamFloorPlanner.Definition(p.room).ports.Length),"All native ports are linked or capped seed="+seed);
            var reached=new HashSet<int>{0};var queue=new Queue<int>();queue.Enqueue(0);
            while(queue.Count>0)foreach(var next in graph[queue.Dequeue()])if(reached.Add(next))queue.Enqueue(next);
            check(reached.Count==layout.rooms.Count && reached.Contains(layout.exit),"BFS reaches every room and the exit seed="+seed);
            for(int i=0;i<layout.rooms.Count;i++)
            {
                var room=layout.rooms[i];var definition=DreamFloorPlanner.Definition(room.room);seen.Add(room.room);
                if(definition.ports.Length==1)
                {terminal=true;check(graph[i].Count==1 && !layout.rooms.Any(p=>p.parent==i),"One-port burial room is reachable and terminal: "+room.room);}
                if(definition.ports.Select(p=>p.point.y).Distinct().Count()>1)
                {
                    multilevel=true;
                    foreach(int p in Enumerable.Range(0,definition.ports.Length).Where(p=>!definition.ports[p].connectable))
                        check(layout.caps.Any(c=>c.room==i && c.port==p),"Lower water portal stays capped in multilevel room "+room.room);
                }
            }
            void Reject(Action<DreamFloorLayout> mutate,string label)
            {
                var bad=DreamCodec.Copy(layout);mutate(bad);
                try {DreamFloorPlanner.Validate(bad);}
                catch(InvalidDataException) {check(true,label+" seed="+seed);return;}
                throw new Exception("Invalid graph accepted: "+label);
            }
            Reject(l=>l.rooms[1].parent=-1,"Disconnected room rejected");
            Reject(l=>l.rooms[1].parent=1,"Cyclic room rejected");
            Reject(l=>{l.rooms[2].parent=l.rooms[1].parent;l.rooms[2].parentPort=l.rooms[1].parentPort;},"Reused parent portal rejected");
            Reject(l=>l.rooms[1].turn=(l.rooms[1].turn+2)%4,"Reversed native portal rejected");
            Reject(l=>l.rooms[1].position.y+=.25f,"Vertical portal mismatch rejected");
            Reject(l=>l.caps.RemoveAt(0),"Unclosed native portal rejected");
            var water=lIndex(layout,"sunkencrypt_new_Room4");
            if(water>0)Reject(l=>l.rooms[water].port=1,"Sealed lower water port cannot become a graph edge");
        }
        check(seen.SetEquals(DreamFloorPlanner.Catalog.Select(d=>d.id)) && terminal && multilevel,"Graph coverage includes every new room, dead ends and multilevel Room4");
        var reported=DreamFloorPlanner.Generate(294140637,2);DreamFloorPlanner.Validate(reported);
        check(reported.rooms[2].room=="forestcrypt_room_16" && reported.rooms[2].parent==1
            && DreamFloorPlanner.Port(reported.rooms[2],reported.rooms[2].port).y==0,"Reported failing physical scan has a valid, preserved mathematical graph");
        System.Console.WriteLine("Graph coverage="+seen.Count+" last new-template seed="+lastSeed);
    }
    private static int lIndex(DreamFloorLayout layout,string id)=>layout.rooms.FindIndex(p=>p.room==id);
}
