using System;
using System.Collections.Generic;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamRegionUnavailableException : InvalidOperationException
    {
        internal DreamRegionUnavailableException():base("No free dream region remains in the safe world grid; capacity="+DreamRegionAllocator.Capacity){}
    }
    internal static class DreamRegionAllocator
    {
        internal const float Spacing=1024,WorldRadius=9500,Height=5000;
        private static readonly DreamPoint[] positions=BuildGrid();
        internal static int Capacity=>positions.Length;
        internal static DreamPoint Position(int slot)=>positions[slot];
        private static DreamPoint[] BuildGrid()
        {
            var result=new List<DreamPoint>();
            double radius=WorldRadius-DreamFloorPlanner.RegionHalfSize*Math.Sqrt(2)-40;
            void Add(int x,int z)
            {
                var p=DreamFloorPlanner.P(32+x*Spacing,Height,32+z*Spacing);
                if((double)p.x*p.x+(double)p.z*p.z<=radius*radius)result.Add(p);
            }
            Add(0,0);
            int rings=(int)Math.Ceiling(WorldRadius/Spacing);
            for(int ring=1;ring<=rings;ring++)
            {
                Add(ring,0);
                for(int z=1;z<=ring;z++)Add(ring,z);
                for(int x=ring-1;x>=-ring;x--)Add(x,ring);
                for(int z=ring-1;z>=-ring;z--)Add(-ring,z);
                for(int x=-ring+1;x<=ring;x++)Add(x,-ring);
                for(int z=-ring+1;z<0;z++)Add(ring,z);
            }
            return result.ToArray();
        }
        internal static DreamAssignment Find(long player,IReadOnlyList<DreamAssignment> assignments,Func<DreamAssignment,bool> vacant)
        {
            if(player==0)throw new ArgumentOutOfRangeException(nameof(player));
            var existing=assignments.FirstOrDefault(a=>a.player==player);
            if(existing!=null)return existing;
            var used=new HashSet<int>(assignments.Select(a=>a.slot));
            for(int slot=0;slot<Capacity;slot++)
            {
                if(used.Contains(slot))continue;
                var candidate=new DreamAssignment {player=player,slot=slot,position=positions[slot]};
                if(assignments.Any(a=>DistanceSquared(a.position,candidate.position)<Spacing*Spacing) || !vacant(candidate))continue;
                return candidate;
            }
            throw new DreamRegionUnavailableException();
        }
        internal static double DistanceSquared(DreamPoint a,DreamPoint b)
        {double x=(double)a.x-b.x,z=(double)a.z-b.z;return x*x+z*z;}
    }
}
