using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One tracker for the local player. A small dead band confirms a side change;
    // merely touching the plane or turning around in that band does not explore it.
    internal sealed class DreamPassageTracking
    {
        internal readonly DreamPassageGraph Graph;
        internal int Section { get; private set; } = -1;
        private DreamPoint previous, anchor;
        private bool sampled;
        private readonly HashSet<int> candidates = new HashSet<int>();
        private readonly List<int> ordered = new List<int>();
        private readonly Comparison<int> compare;
        internal DreamPassageTracking(DreamPassageGraph graph) { Graph = graph; compare=Compare; }
        internal void Reset(bool keepSection=false) { sampled = false; if(!keepSection)Section = -1; }
        internal static bool Continuous(DreamPoint before, DreamPoint after, float seconds) => before.Finite && after.Finite
            && seconds > 0 && seconds <= .35f && DreamPassageGraph.Squared(before,after) <= Math.Pow(Math.Max(1.5f,seconds*30),2);
        internal void Tick(DreamPoint feet, float seconds, float radius, float height, Action<DreamPassage,DreamPoint,DreamPoint> crossed)
        {
            if (!sampled || !Continuous(previous,feet,seconds))
            {
                sampled = true; previous = anchor = feet; Section = Graph.Locate(feet,height); return;
            }
            previous = feet;
            candidates.Clear(); ordered.Clear();
            // Swept cells cover fast movement through several small sections. The
            // normal path inspects only the current cell and its incident edges.
            float length = (float)Math.Sqrt(DreamPassageGraph.Squared(anchor,feet));
            if (length > 12) { anchor = feet; Section = Graph.Locate(feet,height); return; }
            int steps = Math.Max(1,(int)Math.Ceiling(length/2));
            for (int step=0;step<=steps;step++)
            {
                float t=(float)step/steps;
                var point=DreamFloorPlanner.P(anchor.x+(feet.x-anchor.x)*t,anchor.y+(feet.y-anchor.y)*t,anchor.z+(feet.z-anchor.z)*t);
                foreach (int section in Graph.Nearby(point)) foreach (int edge in Graph.Adjacent[section]) candidates.Add(edge);
            }
            bool inBand = false;
            foreach (int edge in candidates)
            {
                var passage=Graph.Passages[edge]; var local=passage.Local(feet);
                bool near = Math.Abs(local.x) <= passage.Width/2+radius+.06f && local.y+height > -passage.Height/2 && local.y < passage.Height/2;
                if (near && Math.Abs(local.z) < .12f) { inBand=true; continue; }
                if (passage.Crosses(anchor,feet,radius,height) && Math.Abs(passage.Side(anchor)) >= .12f) ordered.Add(edge);
            }
            // Geometry is cardinal, so segment parameter can be compared without Unity.
            if(ordered.Count>1)ordered.Sort(compare);
            foreach (int edge in ordered)
            {
                var passage=Graph.Passages[edge];
                if (Section == passage.A || Section == passage.B) Section=passage.Side(feet)>0 ? passage.B : passage.A;
                crossed?.Invoke(passage,anchor,feet);
            }
            if (!inBand) anchor=feet;
            int located=Graph.Locate(feet,height,Section);
            if (located>=0 || !inBand) Section=located;
        }
        private static float Fraction(DreamPassage passage,DreamPoint a,DreamPoint b) => -passage.Side(a)/(passage.Side(b)-passage.Side(a));
        private int Compare(int a,int b)=>Fraction(Graph.Passages[a],anchor,previous).CompareTo(Fraction(Graph.Passages[b],anchor,previous));
    }
}
