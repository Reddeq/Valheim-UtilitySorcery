using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static partial class DreamEndCaps
    {
        // Native endcaps close ports; their interior need not be walkable.
        internal static DreamRoomDefinition[] Catalog => DreamCatalogData.Current.EndCaps;
        internal static bool Matches(DreamRoomDefinition cap,DreamRoomDefinition room,int port)
        {
            var a=cap.ports[0];var b=room.ports[port];
            return cap.theme==room.theme && a.type==b.type && a.width==b.width && a.height==b.height;
        }
        internal static DreamPlacement Placement(DreamPlacement room,int port,int catalog=DreamFloorPlanner.CatalogVersion,string template=null)
        {
            var definition=DreamFloorPlanner.Definition(room.room);
            var choices=DreamCatalogData.ForVersion(catalog).EndCaps;
            var cap=template==null ? choices.Single(d=>Matches(d,definition,port) && (d.size.x==0 || d.size.z==0))
                : choices.SingleOrDefault(d=>d.id==template && Matches(d,definition,port));
            if(cap==null) throw new InvalidDataException("Unavailable/incompatible endcap: "+template);
            int direction=(room.turn+definition.ports[port].outward)%4;
            int turn=(direction+2-cap.ports[0].outward+4)%4;
            if(!cap.Allows(turn)) throw new InvalidDataException("Unsupported endcap rotation: "+cap.id);
            return new DreamPlacement {room=cap.id,turn=turn,
                position=DreamFloorPlanner.Sub(DreamFloorPlanner.Port(room,port),DreamFloorPlanner.Rotate(cap.ports[0].point,turn))};
        }
        internal static bool Choose(DreamFloorLayout layout,DreamRandom random)
        {
            var occupied=layout.rooms.Select(DreamFloorPlanner.Box).ToList();
            foreach(var saved in layout.caps)
            {
                var room=layout.rooms[saved.room];var definition=DreamFloorPlanner.Definition(room.room);
                var choices=Catalog.Where(d=>Matches(d,definition,saved.port)).Where(d=>
                {
                    var box=DreamFloorPlanner.Box(Placement(room,saved.port,layout.catalog,d.id));
                    return DreamFloorPlanner.InRegion(box) && !occupied.Any(b=>b.Intersects(box));
                }).ToArray();
                if(choices.Length==0) return false;
                double ticket=random.Next(1000000)/1000000d*choices.Sum(d=>d.weight);
                var chosen=choices[0];
                foreach(var choice in choices) {ticket-=choice.weight;if(ticket<0) {chosen=choice;break;}}
                saved.template=chosen.id;
                occupied.Add(DreamFloorPlanner.Box(Placement(room,saved.port,layout.catalog,saved.template)));
            }
            return true;
        }
    }
}
