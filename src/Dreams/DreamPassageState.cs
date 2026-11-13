using System;
using System.Collections.Generic;
using System.IO;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamPassageState
    {
        internal static bool CanExplore(DreamRun run,long sender,long player,string id,int revision,int floor)
            => run!=null && run.player==player && run.id==id && run.peer==sender && run.revision==revision && run.floor==floor
                && run.state==DreamRunState.Active && run.layout?.kind==DreamFloorKind.Dungeon;
        internal static void Validate(DreamRun run)
        {
            if (run.exploredPassages == null) return; // Historical saves start unexplored.
            if (run.layout == null || run.layout.kind != DreamFloorKind.Dungeon)
            {
                if (run.exploredPassages.Count != 0) throw new InvalidDataException("Passages on a non-dungeon floor.");
                return;
            }
            var layout=run.layout;
            if (run.exploredPassages.Count > layout.rooms.Count*2+layout.caps.Count) throw new InvalidDataException("Too many explored passages.");
            // Validate persisted IDs without constructing routing/spatial data at every checkpoint.
            var valid=new HashSet<string>(StringComparer.Ordinal);
            for(int i=1;i<layout.rooms.Count;i++)
            {
                var child=layout.rooms[i]; string id="r"+child.parent+"p"+child.parentPort+"-r"+i+"p"+child.port;
                if(layout.generator>=3)valid.Add(id);else {valid.Add(id+"-a");valid.Add(id+"-b");}
            }
            for(int i=0;i<layout.caps.Count;i++)
            {
                var cap=layout.caps[i];
                var placed=DreamEndCaps.Placement(layout.rooms[cap.room],cap.port,layout.catalog,cap.template);
                var size=DreamFloorPlanner.Definition(placed.room).size;
                if(size.x>.05f && size.z>.05f)valid.Add("r"+cap.room+"p"+cap.port+"-cap"+i);
            }
            foreach(var id in run.exploredPassages)
                if(id==null || !valid.Remove(id))throw new InvalidDataException("Unknown/duplicate explored passage: "+id);
        }
        internal static bool Accept(DreamPassageGraph graph, string id, DreamPoint before, DreamPoint after,
            DreamPoint authoritativePosition, float radius, float height)
            => graph.ById.TryGetValue(id,out int edge) && before.Finite && after.Finite && authoritativePosition.Finite
                && DreamPassageGraph.Squared(before,after) <= 144 && DreamPassageGraph.Squared(after,authoritativePosition) <= 16
                && Math.Abs(graph.Passages[edge].Side(before)) >= .12f && Math.Abs(graph.Passages[edge].Side(after)) >= .12f
                && graph.Passages[edge].Crosses(before,after,radius,height);
    }
}
