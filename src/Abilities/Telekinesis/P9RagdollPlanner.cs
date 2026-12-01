using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // P9 named profiles. Use actual authored hierarchy and bounded geometry;
    // unknown layouts remain on native creature force, with a full diagnostic.
    internal static class P9RagdollPlanner
    {
        internal static bool Eligible(string name) => name=="Gjall" || name=="FrostWisp" || name=="Hen";
        private static string Key(Transform bone) => ProceduralRagdollBuilder.BoneKey(bone.name);
        private static bool Control(string key) => key.Contains("ctrl") || key.Contains("control")
            || key.Contains("target") || key.Contains("pole") || key.Contains("helper") || key.EndsWith("ik");
        internal static bool TentacleRole(string name)
        {
            var key=ProceduralRagdollBuilder.BoneKey(name);
            return key.Contains("tentacle") && !Control(key);
        }
        private static bool Descends(Transform node,Transform parent) =>
            node && parent && node!=parent && node.IsChildOf(parent);
        private static bool Uniform(Transform bone)
        {
            if (!bone) return false;
            var scale=bone.lossyScale;
            if (!TelekinesisThrowMath.Finite(scale)) return false;
            float min=Mathf.Min(scale.x,scale.y,scale.z), max=Mathf.Max(scale.x,scale.y,scale.z);
            return min>.00001f && max/min<1.05f;
        }
        private static Transform Unique(List<Transform> bones,params string[] aliases)
        {
            foreach (var alias in aliases)
            {
                Transform found=null; bool duplicate=false;
                foreach (var bone in bones)
                    if (bone && Key(bone)==alias)
                    { if (found && found!=bone) { duplicate=true; break; } found=bone; }
                if (found && !duplicate) return found;
            }
            return null;
        }
        private static Transform Side(List<Transform> bones,bool left,params string[] roles)
        {
            var aliases=new List<string>();
            string s=left?"l":"r", full=left?"left":"right";
            foreach (var role in roles)
            { aliases.Add(s+role); aliases.Add(role+s); aliases.Add(full+role); aliases.Add(role+full); }
            return Unique(bones,aliases.ToArray());
        }
        private static Transform Common(Transform root,List<Transform> nodes)
        {
            if (nodes.Count==0) return null;
            for (var candidate=nodes[0].parent; candidate; candidate=candidate.parent)
            {
                bool all=true;
                foreach (var node in nodes)
                    if (!Descends(node,candidate)) { all=false; break; }
                if (all) return candidate;
                if (candidate==root) break;
            }
            return null;
        }
        private static bool Add(ProceduralRagdollBuilder.Plan plan,Transform bone,Transform parent,
            Vector3 delta,float mass,float width,float swing,float min,float max)
        {
            if (!Uniform(bone) || !Descends(bone,parent) || !TelekinesisThrowMath.Finite(delta)
                || delta.magnitude<min || delta.magnitude>max
                || (bone.position-parent.position).magnitude>max*2f) return false;
            var local=bone.InverseTransformVector(delta);
            if (!TelekinesisThrowMath.Finite(local)) return false;
            var root=plan.Source.transform.position;
            plan.Extent=Mathf.Max(plan.Extent,(bone.position-root).magnitude,(bone.position+delta-root).magnitude);
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone=bone,Parent=parent,LocalSegment=local,Mass=mass,Width=width,Swing=swing
            });
            return true;
        }
        private static bool Core(ProceduralRagdollBuilder.Plan plan,Transform bone,Vector3 centre,float radius,float mass)
        {
            if (!Uniform(bone) || !TelekinesisThrowMath.Finite(centre) || !TelekinesisBalance.Finite(radius)
                || radius<.025f || radius>8f) return false;
            var local=bone.InverseTransformPoint(centre);
            if (!TelekinesisThrowMath.Finite(local)) return false;
            var root=plan.Source.transform.position;
            plan.Extent=Mathf.Max(plan.Extent,(bone.position-root).magnitude,(centre-root).magnitude+radius);
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone=bone,Core=true,CoreCenter=local,CoreRadius=radius,Mass=mass
            });
            return true;
        }
        private static string Dump(GameObject source,List<Transform> bones)
        {
            var parts=new List<string>();
            foreach (var bone in bones)
            {
                if (!bone || parts.Count>=180) break;
                parts.Add(bone.name+"<-"+(bone.parent?bone.parent.name:"-"));
            }
            if (parts.Count==0)
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                {
                    if (parts.Count>=100) break;
                    parts.Add(node.name+"<-"+(node.parent?node.parent.name:"-"));
                }
            return string.Join(", ",parts);
        }

        internal static bool TrySegments(ProceduralRagdollBuilder.Plan plan,List<Transform> bones,out string reason)
        {
            reason="missing P9 source";
            if (plan==null || !plan.Source || !Eligible(plan.Source.name)) return false;
            bool ok=plan.Source.name=="Gjall"?Gjall(plan,bones,out reason)
                :plan.Source.name=="Hen"?Hen(plan,bones,out reason):Wisp(plan,out reason);
            if (!ok) { reason+="; bones="+Dump(plan.Source,bones); return false; }
            var unique=new HashSet<Transform>();
            foreach (var part in plan.Segments)
                if (!unique.Add(part.Bone)) { reason="P9 duplicate body "+part.Bone.name; return false; }
            if (!TelekinesisBalance.Finite(plan.Extent) || plan.Extent>(plan.IsGjall?30f:4f)
                || plan.BodyCount<(plan.IsWisp?1:3) || plan.BodyCount>40)
            { reason="P9 invalid body count="+plan.BodyCount+"; extent="+plan.Extent; return false; }
            // Deterministic parent-first visual order for network pose application.
            var parts=new List<ProceduralRagdollBuilder.Segment>(plan.Segments);
            plan.Segments.Clear();
            foreach (var node in plan.Source.GetComponentsInChildren<Transform>(true))
                foreach (var part in parts)
                    if (part.Bone==node) { plan.Segments.Add(part); break; }
            if (plan.Segments.Count!=parts.Count) { reason="P9 external physical bone"; return false; }
            reason=null; return true;
        }

        private static bool Gjall(ProceduralRagdollBuilder.Plan plan,List<Transform> bones,out string reason)
        {
            reason="Gjall missing active skin";
            if (plan.Skins.Count==0) return false;
            var root=plan.Source.transform;
            var labelled=new HashSet<Transform>();
            foreach (var bone in bones) if (bone && TentacleRole(bone.name)) labelled.Add(bone);
            var roots=new List<Transform>();
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                if (!labelled.Contains(node)) continue;
                bool nested=false;
                for (var parent=node.parent;parent && parent!=root;parent=parent.parent)
                    if (labelled.Contains(parent)) { nested=true; break; }
                if (!nested) roots.Add(node);
            }
            reason="Gjall independent tentacle roots="+roots.Count;
            if (roots.Count<2 || roots.Count>12) return false;
            var core=Common(root,roots);
            if (!core) { reason="Gjall missing common core"; return false; }
            var centre=Vector3.zero;
            foreach (var node in roots) centre+=node.position;
            centre/=roots.Count;
            float spread=0f;
            foreach (var node in roots) spread=Mathf.Max(spread,(node.position-centre).magnitude);
            // Tentacle attachments are beneath the floating body. Prefer the
            // actual torso bone if it is close; never encompass the long tips.
            float radius=Mathf.Clamp(spread*.85f,.25f,4f);
            var bodyCentre=centre+root.up*radius*.7f;
            if ((bodyCentre-core.position).magnitude>12f || !Core(plan,core,bodyCentre,radius,10f))
            { reason="Gjall invalid core geometry"; return false; }
            foreach (var node in roots)
            {
                var chain=new List<Transform>();
                foreach (var candidate in node.GetComponentsInChildren<Transform>(true))
                    if (labelled.Contains(candidate)) chain.Add(candidate);
                if (chain.Count<2 || chain.Count>12)
                { reason="Gjall unsupported chain "+node.name+"; nodes="+chain.Count; return false; }
                for (int i=1;i<chain.Count;i++)
                    if (!Descends(chain[i],chain[i-1]))
                    { reason="Gjall branched tentacle "+node.name; return false; }
                for (int i=0;i<chain.Count-1;i++)
                {
                    var current=chain[i]; var next=chain[i+1];
                    if (!Add(plan,current,i==0?core:chain[i-1],next.position-current.position,
                        i==0?.8f:.4f,.12f,35f,.015f,6f))
                    { reason="Gjall invalid tentacle segment "+current.name; return false; }
                }
            }
            plan.IsGjall=true;
            return true;
        }

        private static bool Hen(ProceduralRagdollBuilder.Plan plan,List<Transform> bones,out string reason)
        {
            reason="Hen missing active skin";
            if (plan.Skins.Count==0) return false;
            var root=plan.Source.transform;
            var wings=new Transform[2]; var legs=new Transform[2]; var lower=new Transform[2];
            var feet=new Transform[2];
            for (int i=0;i<2;i++)
            {
                bool left=i==0;
                wings[i]=Side(bones,left,"wing","wing1","upperwing","wingupper");
                legs[i]=Side(bones,left,"upperleg","thigh","upleg","leg1","leg");
                lower[i]=Side(bones,left,"lowerleg","shin","calf","leg2","ankle","foot");
                feet[i]=Side(bones,left,"foot","toe","toe1","toes");
                if (!wings[i] || !legs[i] || !Descends(lower[i],legs[i]))
                { reason="Hen missing wing or leg chain side="+i; return false; }
            }
            var attachments=new List<Transform>{wings[0],wings[1],legs[0],legs[1]};
            var distinct=new HashSet<Transform>(attachments);
            var core=Common(root,attachments);
            if (distinct.Count!=4 || !core) { reason="Hen ambiguous core"; return false; }
            foreach (var a in attachments)
                foreach (var b in attachments)
                    if (Descends(a,b)) { reason="Hen nested paired limbs"; return false; }
            var centre=Vector3.zero;
            foreach (var node in attachments) centre+=node.position;
            centre/=attachments.Count;
            float spread=0f;
            foreach (var node in attachments) spread=Mathf.Max(spread,(node.position-centre).magnitude);
            if (!Core(plan,core,centre,Mathf.Clamp(spread*.85f,.045f,.45f),2.5f))
            { reason="Hen invalid core"; return false; }
            for (int i=0;i<2;i++)
            {
                var tip=Side(bones,i==0,"wing2","wingtip","lowerwing","winglower");
                var delta=Descends(tip,wings[i])?tip.position-wings[i].position:wings[i].position-centre;
                if (delta.magnitude<.01f) delta=(i==0?-root.right:root.right)*.12f;
                if (!Add(plan,wings[i],core,delta,.25f,.15f,45f,.005f,1.5f)
                    || !Add(plan,legs[i],core,lower[i].position-legs[i].position,.4f,.16f,40f,.005f,1.5f))
                { reason="Hen invalid wing/upper leg side="+i; return false; }
                var footDelta=Descends(feet[i],lower[i])?feet[i].position-lower[i].position
                    :(lower[i].position-legs[i].position)*.55f;
                if (!Add(plan,lower[i],legs[i],footDelta,.25f,.14f,35f,.005f,1.5f))
                { reason="Hen invalid lower leg side="+i; return false; }
            }
            var head=Unique(bones,"head","head1");
            if (Descends(head,core))
            {
                var neck=Unique(bones,"neck","neck1");
                var delta=Descends(head,neck)?(head.position-neck.position)*.6f:root.up*.08f;
                if (!Add(plan,head,core,delta,.25f,.30f,25f,.005f,1.5f))
                { reason="Hen invalid head"; return false; }
            }
            plan.IsHen=true;
            return true;
        }

        private static bool Wisp(ProceduralRagdollBuilder.Plan plan,out string reason)
        {
            var root=plan.Source.transform;
            // Many wisps are effects rather than a skeletal model. Keep native
            // particle renderers on the authoritative root; clone only safe
            // mesh geometry if it exists. The runtime collider is calibrated
            // from the native live collider using the single-body path.
            if (!plan.Source.GetComponent<Character>())
            { reason="Wisp missing Character"; return false; }
            if (plan.Skins.Count==0 && plan.StaticMeshes.Count==0
                && plan.Source.GetComponentsInChildren<ParticleSystemRenderer>(true).Length==0
                && plan.Source.GetComponentsInChildren<TrailRenderer>(true).Length==0)
            { reason="Wisp has no supported visible geometry/effects"; return false; }
            if (!Core(plan,root,root.position,.15f,1f))
            { reason="Wisp invalid root"; return false; }
            plan.Extent=Mathf.Max(plan.Extent,1f);
            plan.IsWisp=true; plan.IsSoftBody=true; // existing single-body wire format; squash stays zero
            reason=null; return true;
        }
    }
}
