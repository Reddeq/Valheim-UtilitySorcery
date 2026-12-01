using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // P5.2: small grounded/flying creatures. Bat bone names were observed
    // in the P4 logs; Tick and Deathsquito still require in-game validation.
    // No original NPC, flight controller or gameplay collider is altered.
    internal static class SmallCreatureRagdollPlanner
    {
        internal static bool Eligible(string name) =>
            name == "Bat" || name == "Bat_Swamp" || name == "Deathsquito" || name == "Tick";

        private static string Key(Transform bone) => ProceduralRagdollBuilder.BoneKey(bone.name);
        private static bool Descends(Transform child, Transform parent) =>
            child && parent && child != parent && child.IsChildOf(parent);

        private static bool Uniform(Transform bone)
        {
            if (!bone) return false;
            var scale = bone.lossyScale;
            if (!TelekinesisThrowMath.Finite(scale)) return false;
            float min = Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z));
            float max = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
            return min > .00001f && max/min < 1.05f;
        }

        private static bool Control(string key) =>
            key.Contains("ctrl") || key.Contains("control") || key.Contains("ik")
            || key.Contains("target") || key.Contains("pole") || key.Contains("helper");

        internal static bool TickLeg(string name)
        {
            var key = ProceduralRagdollBuilder.BoneKey(name);
            if (Control(key) || key.Contains("mandible") || key.Contains("pincer") || key.Contains("wing")
                || key == "legs" || key == "legroot") return false;
            return key.Contains("leg") || key.Contains("foot") || key.Contains("tibia")
                || key.Contains("femur") || key.Contains("coxa") || key.Contains("tarsus")
                || key.Contains("thigh") || key.Contains("calf");
        }

        private static Transform Unique(List<Transform> bones, params string[] aliases)
        {
            foreach (var alias in aliases)
            {
                Transform found = null;
                bool duplicate = false;
                foreach (var bone in bones)
                    if (bone && Key(bone) == alias)
                    {
                        if (found && found != bone) { duplicate = true; break; }
                        found = bone;
                    }
                if (found && !duplicate) return found;
            }
            return null;
        }

        private static string Dump(List<Transform> bones)
        {
            var output = new StringBuilder();
            int n = 0;
            foreach (var bone in bones)
            {
                if (!bone || n++ >= 160) break;
                if (output.Length > 0) output.Append(", ");
                output.Append(bone.name).Append("<-").Append(bone.parent ? bone.parent.name : "-");
            }
            return output.ToString();
        }

        private static Transform Common(Transform root, List<Transform> limbs)
        {
            if (limbs.Count == 0) return null;
            for (var parent = limbs[0].parent; parent && parent != root; parent = parent.parent)
            {
                bool match = true;
                foreach (var limb in limbs)
                    if (!Descends(limb,parent)) { match = false; break; }
                if (match) return parent;
            }
            return null;
        }

        // All lengths are world metres. Keep these profiles small so a badly
        // named control chain can never produce huge physics colliders.
        private static bool Add(ProceduralRagdollBuilder.Plan plan, Transform bone, Transform parent,
            Transform end, Vector3 delta, float mass, float width, float swing, out string reason)
        {
            reason = "invalid small limb " + (bone ? bone.name : "<missing>");
            if (!Uniform(bone) || !Descends(bone,parent) || !TelekinesisThrowMath.Finite(delta)
                || delta.magnitude < .005f || delta.magnitude > 2f) return false;
            var local = bone.InverseTransformVector(delta);
            if (!TelekinesisThrowMath.Finite(local)) return false;
            var root = plan.Source.transform;
            float offset = (bone.position-root.position).magnitude;
            float tipOffset = (bone.position+delta-root.position).magnitude;
            if (!TelekinesisBalance.Finite(offset) || !TelekinesisBalance.Finite(tipOffset)) return false;
            plan.Extent = Mathf.Max(plan.Extent, offset, tipOffset);
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone=bone, Parent=parent, End=end, LocalSegment=local, Mass=mass, Width=width, Swing=swing
            });
            reason = null; return true;
        }

        private static bool AddCore(ProceduralRagdollBuilder.Plan plan, Transform core,
            List<Transform> roots, float maxRadius, out string reason)
        {
            reason = "invalid small creature core";
            if (!Uniform(core) || roots.Count < 2) return false;
            var centre = Vector3.zero;
            foreach (var limb in roots) centre += limb.position;
            centre /= roots.Count;
            float spread = 0;
            foreach (var limb in roots) spread = Mathf.Max(spread, (limb.position-centre).magnitude);
            if (!TelekinesisThrowMath.Finite(centre) || !TelekinesisBalance.Finite(spread)
                || (centre-core.position).magnitude > 1.5f) return false;
            // A compact body collider, not one sphere encompassing the wings.
            float radius = Mathf.Clamp(spread*.65f, .025f, maxRadius);
            var local = core.InverseTransformPoint(centre);
            if (!TelekinesisThrowMath.Finite(local)) return false;
            plan.Extent = Mathf.Max((core.position-plan.Source.transform.position).magnitude,
                (centre-plan.Source.transform.position).magnitude+radius);
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone=core, Core=true, CoreCenter=local, CoreRadius=radius, Mass=2f
            });
            reason = null; return true;
        }

        internal static bool TrySegments(ProceduralRagdollBuilder.Plan plan, List<Transform> bones, out string reason)
        {
            reason = "missing small creature source";
            if (plan == null || !plan.Source || !Eligible(plan.Source.name)) return false;
            bool ok;
            if (plan.Source.name == "Tick") ok = Tick(plan,bones,out reason);
            else if (plan.Source.name == "Deathsquito") ok = Mosquito(plan,bones,out reason);
            else ok = Bat(plan,bones,out reason);
            if (!ok) { reason += "; bones=" + Dump(bones); return false; }
            var unique = new HashSet<Transform>();
            foreach (var segment in plan.Segments)
                if (!unique.Add(segment.Bone))
                { reason = "duplicate body " + segment.Bone.name + "; bones=" + Dump(bones); return false; }
            if (plan.BodyCount < 3 || plan.BodyCount > 25 || !TelekinesisBalance.Finite(plan.Extent) || plan.Extent > 4f)
            { reason = "invalid small body count=" + plan.BodyCount + "; extent=" + plan.Extent; return false; }
            plan.SmallKind = plan.Source.name == "Tick" ? "tick" : "winged";
            return true;
        }

        private static bool Bat(ProceduralRagdollBuilder.Plan plan, List<Transform> bones, out string reason)
        {
            reason = "bat wing anatomy";
            var core = Unique(bones,"hip","hips");
            var roots = new List<Transform>();
            var elbows = new List<Transform>();
            var tips = new List<Transform>();
            foreach (var side in new[] {"l","r"})
            {
                var arm = Unique(bones,side+"upperarm");
                var elbow = Unique(bones,side+"lowerarm");
                var tip = Unique(bones,side+"hand");
                if (!Descends(arm,core) || !Descends(elbow,arm) || !Descends(tip,elbow))
                { reason = "missing/disconnected bat wing " + side; return false; }
                roots.Add(arm); elbows.Add(elbow); tips.Add(tip);
            }
            if (!AddCore(plan,core,roots,.35f,out reason)) return false;
            for (int i=0;i<2;i++)
            {
                if (!Add(plan,roots[i],core,elbows[i],elbows[i].position-roots[i].position,.18f,.12f,50f,out reason)
                    || !Add(plan,elbows[i],roots[i],tips[i],tips[i].position-elbows[i].position,.09f,.09f,40f,out reason))
                    return false;
            }
            // Head and jaw remain attached to the original visual hierarchy.
            return true;
        }

        private static bool Mosquito(ProceduralRagdollBuilder.Plan plan, List<Transform> bones, out string reason)
        {
            reason = "mosquito wing pair";
            var l = Unique(bones,"lwing","wingl","leftwing","lwing1","wing1l");
            var r = Unique(bones,"rwing","wingr","rightwing","rwing1","wing1r");
            if (!l || !r || l == r || Descends(l,r) || Descends(r,l)) return false;
            var roots = new List<Transform>{l,r};
            var core = Common(plan.Source.transform,roots);
            if (!core || !bones.Contains(core)) { reason = "missing common wing ancestor"; return false; }
            if (!AddCore(plan,core,roots,.22f,out reason)) return false;
            foreach (var wing in roots)
            {
                Transform tip = null;
                // Prefer a labelled wing continuation, never an arbitrary
                // child such as a control target.
                foreach (var bone in bones)
                    if (Descends(bone,wing) && Key(bone).Contains("wing") && !Control(Key(bone)))
                    {
                        if (tip) { reason = "ambiguous wing tip " + wing.name; return false; }
                        tip = bone;
                    }
                var delta = tip ? tip.position-wing.position : wing.position-core.position;
                if (!tip)
                {
                    if (!TelekinesisThrowMath.Finite(delta) || delta.magnitude < .005f)
                        delta = (wing == l ? -plan.Source.transform.right : plan.Source.transform.right)*.12f;
                    else delta = delta.normalized*Mathf.Clamp(delta.magnitude*2f,.06f,.45f);
                }
                if (!Add(plan,wing,core,tip,delta,.05f,.07f,45f,out reason)) return false;
            }
            return true;
        }

        private static bool Tick(ProceduralRagdollBuilder.Plan plan, List<Transform> bones, out string reason)
        {
            reason = "tick leg topology";
            var root = plan.Source.transform;
            var labelled = new HashSet<Transform>();
            foreach (var bone in bones) if (bone && TickLeg(bone.name)) labelled.Add(bone);
            var roots = new List<Transform>();
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                if (!labelled.Contains(node)) continue;
                bool nested = false;
                for (var parent=node.parent; parent && parent!=root; parent=parent.parent)
                    if (labelled.Contains(parent)) { nested=true; break; }
                if (!nested) roots.Add(node);
            }
            if (roots.Count != 4 && roots.Count != 6 && roots.Count != 8)
            { reason = "expected 4/6/8 independent tick legs; found="+roots.Count; return false; }
            var core = Common(root,roots);
            if (!core || !bones.Contains(core)) { reason="missing common tick ancestor"; return false; }
            // Require bilateral geometry, even if the labels have no side.
            var centre=Vector3.zero;
            foreach (var limb in roots) centre+=limb.position;
            centre/=roots.Count;
            int left=0,right=0;
            foreach (var limb in roots)
            {
                float side=Vector3.Dot(limb.position-centre,root.right);
                if (!TelekinesisBalance.Finite(side) || Mathf.Abs(side)<.001f)
                { reason="ambiguous tick leg side "+limb.name; return false; }
                if (side<0) left++; else right++;
            }
            if (left!=right) { reason="asymmetric tick roots; left="+left+"; right="+right; return false; }
            if (!AddCore(plan,core,roots,.4f,out reason)) return false;
            foreach (var limb in roots)
            {
                var chain=new List<Transform>();
                foreach (var node in limb.GetComponentsInChildren<Transform>(true))
                    if (labelled.Contains(node)) chain.Add(node);
                if (chain.Count<2 || chain.Count>4)
                { reason="unsupported tick chain "+limb.name+"; joints="+chain.Count; return false; }
                for (int i=1;i<chain.Count;i++)
                    if (!Descends(chain[i],chain[i-1]))
                    { reason="branched tick chain "+limb.name; return false; }
                int count=Mathf.Max(2,chain.Count-1);
                for (int i=0;i<count;i++)
                {
                    var bone=chain[i];
                    var parent=i==0?core:chain[i-1];
                    var end=i+1<chain.Count?chain[i+1]:null;
                    var delta=end?end.position-bone.position:(bone.position-parent.position)*.65f;
                    if (!Add(plan,bone,parent,end,delta,i==0?.18f:.09f,.12f,i==0?40f:25f,out reason))
                        return false;
                }
            }
            return true;
        }
    }
}
