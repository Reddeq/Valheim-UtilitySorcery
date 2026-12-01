using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // P6: exact axial bone families observed in the world catalogue.
    // The physical graph follows the prefab hierarchy, not numeric order:
    // serpents may have separate headward and tailward branches.
    internal static class SerpentineRagdollPlanner
    {
        internal static bool Eligible(string name) =>
            name == "Serpent" || name == "BonemawSerpent" || name == "Leech" || name == "Leech_cave";

        internal static bool AxisRole(string name, bool leech)
        {
            var key = ProceduralRagdollBuilder.BoneKey(name);
            if (key == "head" || (!leech && key == "main")) return true;
            var prefix = leech ? "spine" : "tail";
            if (!key.StartsWith(prefix,StringComparison.Ordinal)) return false;
            return int.TryParse(key.Substring(prefix.Length),out var number)
                && number >= 1 && number <= (leech ? 5 : 13);
        }

        private static bool Uniform(Transform bone)
        {
            if (!bone) return false;
            var scale=bone.lossyScale;
            if (!TelekinesisThrowMath.Finite(scale)) return false;
            float min=Mathf.Min(scale.x,Mathf.Min(scale.y,scale.z));
            float max=Mathf.Max(scale.x,Mathf.Max(scale.y,scale.z));
            return min>.00001f && max/min<1.05f;
        }

        private static string Dump(List<Transform> bones)
        {
            var output=new StringBuilder();
            int n=0;
            foreach (var bone in bones)
            {
                if (!bone || n++>=160) break;
                if (output.Length>0) output.Append(", ");
                output.Append(bone.name).Append("<-").Append(bone.parent ? bone.parent.name : "-");
            }
            return output.ToString();
        }

        internal static bool TrySegments(ProceduralRagdollBuilder.Plan plan,List<Transform> bones,out string reason)
        {
            reason="invalid serpentine source";
            if (plan==null || !plan.Source || !Eligible(plan.Source.name)) return false;
            bool leech=plan.Source.name=="Leech" || plan.Source.name=="Leech_cave";
            var root=plan.Source.transform;
            var selected=new HashSet<Transform>();
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach (var bone in bones)
            {
                if (!bone || !AxisRole(bone.name,leech)) continue;
                if (!names.Add(ProceduralRagdollBuilder.BoneKey(bone.name)) || !Uniform(bone))
                { reason="duplicate axial role or invalid scale: "+bone.name+"; bones="+Dump(bones); return false; }
                selected.Add(bone);
            }
            int expected=leech?6:15;
            if (selected.Count!=expected || !names.Contains("head") || !leech && !names.Contains("main"))
            { reason="expected "+expected+" axial bones; found="+selected.Count+"; bones="+Dump(bones); return false; }
            var ordered=new List<Transform>();
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
                if (selected.Contains(node)) ordered.Add(node);
            if (ordered.Count!=selected.Count)
            { reason="external axial hierarchy"; return false; }

            var parents=new Dictionary<Transform,Transform>();
            var children=new Dictionary<Transform,List<Transform>>();
            foreach (var node in ordered) children[node]=new List<Transform>();
            Transform axialRoot=null;
            Transform leechHead=null, leechSpine=null;
            if (leech)
            {
                foreach (var node in ordered)
                {
                    var key=ProceduralRagdollBuilder.BoneKey(node.name);
                    if (key=="head") leechHead=node;
                    if (key=="spine1") leechSpine=node;
                }
                // Observed leech rig: Spine1 and Head are siblings under
                // the same root. Connect their physical bodies without
                // reparenting either visual transform.
                if (!leechHead || !leechSpine || !leechHead.parent
                    || leechHead.parent!=leechSpine.parent)
                { reason="unrecognized leech head attachment; bones="+Dump(bones); return false; }
                float separation=(leechHead.position-leechSpine.position).magnitude;
                if (!TelekinesisBalance.Finite(separation) || separation>2f)
                { reason="invalid leech head attachment distance="+separation; return false; }
            }
            foreach (var node in ordered)
            {
                var parent=node.parent;
                while (parent && !selected.Contains(parent)) parent=parent.parent;
                if (leech && node==leechHead && !parent) parent=leechSpine;
                parents[node]=parent;
                if (parent) children[parent].Add(node);
                else
                {
                    if (axialRoot)
                    { reason="multiple axial roots; bones="+Dump(bones); return false; }
                    axialRoot=node;
                }
            }
            if (!axialRoot) return false;
            Transform main=axialRoot;
            foreach (var node in ordered)
                if (ProceduralRagdollBuilder.BoneKey(node.name)=="main") main=node;
            // Each selected bone must have a meaningful segment length. A
            // branching central body may have at most two axial directions.
            // Leaves get a short terminal capsule extrapolated from their
            // incoming segment; fins, jaws and control bones stay visual.
            float extent=0f;
            foreach (var node in ordered)
            {
                var next=children[node];
                if (next.Count>2)
                { reason="branched axial bone "+node.name+"; children="+next.Count+"; bones="+Dump(bones); return false; }
                var parent=parents[node];
                Transform end=null;
                float longest=0;
                foreach (var child in next)
                {
                    float distance=(child.position-node.position).magnitude;
                    bool siblingHead=leech && node==leechSpine && child==leechHead;
                    if (!TelekinesisBalance.Finite(distance) || (!siblingHead && distance<(leech?.008f:.025f)) || distance>(leech?2f:5f))
                    { reason="invalid axial link "+node.name+" -> "+child.name+"; metres="+distance+"; bones="+Dump(bones); return false; }
                    if (distance>longest) { longest=distance; end=child; }
                }
                var delta=end?end.position-node.position:parent?(node.position-parent.position)*.5f:Vector3.zero;
                if (leech && node==leechHead)
                {
                    // Head and Spine1 may share nearly the same origin.
                    // Use the real jaw direction where available, or a
                    // bounded headward vector opposite the first spine link.
                    Transform jaw=null;
                    foreach (var bone in bones)
                        if (bone && bone.parent==node && ProceduralRagdollBuilder.BoneKey(bone.name)=="jaw")
                        { if (jaw) { jaw=null; break; } jaw=bone; }
                    if (jaw)
                    {
                        var jawDelta=jaw.position-node.position;
                        if (TelekinesisThrowMath.Finite(jawDelta) && jawDelta.magnitude>=.004f && jawDelta.magnitude<=2f)
                            delta=jawDelta;
                    }
                    if (!TelekinesisThrowMath.Finite(delta) || delta.magnitude<.004f)
                        foreach (var child in children[leechSpine])
                            if (child!=leechHead)
                            { delta=(leechSpine.position-child.position)*.5f; break; }
                }
                float length=delta.magnitude;
                if (!TelekinesisThrowMath.Finite(delta) || length<(leech?.004f:.0125f) || length>(leech?2f:5f))
                { reason="invalid axial capsule "+node.name+"; metres="+length+"; bones="+Dump(bones); return false; }
                float offset=(node.position-root.position).magnitude;
                float tipOffset=(node.position+delta-root.position).magnitude;
                var local=node.InverseTransformVector(delta);
                if (!TelekinesisBalance.Finite(offset) || !TelekinesisBalance.Finite(tipOffset) || !TelekinesisThrowMath.Finite(local))
                { reason="nonfinite axial geometry "+node.name; return false; }
                extent=Mathf.Max(extent,offset,tipOffset);
                bool isMain=node==main;
                bool head=ProceduralRagdollBuilder.BoneKey(node.name)=="head";
                // Keep adjacent masses comparable; only the main segment is
                // heavier, so the existing service chooses it as anchor.
                float mass=isMain?3f:head?1.4f:1f;
                float width=isMain?.36f:head?.30f:next.Count==0?.17f:.24f;
                plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                    Bone=node,Parent=parent,End=end,LocalSegment=local,
                    Mass=mass,Width=width,Swing=isMain?20f:head?25f:30f
                });
            }
            if (extent>(leech?5f:LivingRagdollRules.MaxSerpentExtent))
            { reason="axial extent exceeds profile limit: "+extent+"; bones="+Dump(bones); return false; }
            plan.Extent=extent;
            plan.IsSerpentine=true;
            reason=null; return true;
        }
    }
}
