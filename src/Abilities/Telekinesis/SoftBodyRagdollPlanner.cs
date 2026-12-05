using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // One rigid root, no joints. Deformation affects only a common visual
    // subtree, never the rigidbody, collider or the original NPC.
    internal static class SoftBodyRagdollPlanner
    {
        internal const float MaxSquash = .22f;
        internal static bool Eligible(string name)
        {
            switch (name)
            {
                case "Blob": case "BlobAspect": case "BlobElite": case "BlobFrost":
                case "BlobLava": case "BlobMork": case "BlobMorkMini": case "BlobTar":
                    return true;
                default: return false;
            }
        }

        internal static Vector3 Shape(float amount)
        {
            float y=1f-Mathf.Clamp(TelekinesisBalance.Finite(amount)?amount:0f,0f,MaxSquash);
            float x=Mathf.Sqrt(1f/y);
            return new Vector3(x,y,x);
        }

        internal static bool ValidShape(Vector3 actual,Vector3 original)
        {
            if (!TelekinesisThrowMath.Finite(actual) || !TelekinesisThrowMath.Finite(original)
                || Mathf.Abs(original.x)<.00001f || Mathf.Abs(original.y)<.00001f || Mathf.Abs(original.z)<.00001f)
                return false;
            float amount=1f-actual.y/original.y;
            if (amount<-.001f || amount>MaxSquash+.001f) return false;
            return (actual-Vector3.Scale(original,Shape(amount))).sqrMagnitude<=.0001f;
        }

        internal static float SupportRadius(Vector3 half)
        {
            if (!TelekinesisThrowMath.Finite(half) || half.x<=0f || half.y<=0f || half.z<=0f) return 0f;
            return Mathf.Max(half.x,half.y,half.z);
        }

        private static Transform FirstChild(Transform node,Transform root)
        {
            if (!node || node==root || !node.IsChildOf(root)) return null;
            while (node.parent!=root) node=node.parent;
            return node;
        }

        internal static bool TrySegments(ProceduralRagdollBuilder.Plan plan,out string reason)
        {
            reason="missing Blob visual geometry";
            if (plan==null || !plan.Source || !Eligible(plan.Source.name) || plan.Skins.Count==0) return false;
            var root=plan.Source.transform;
            var scale=root.lossyScale;
            if (!TelekinesisThrowMath.Finite(scale)) return false;
            float min=Mathf.Min(scale.x,Mathf.Min(scale.y,scale.z));
            float max=Mathf.Max(scale.x,Mathf.Max(scale.y,scale.z));
            if (min<.00001f || max/min>1.05f) { reason="nonuniform Blob root"; return false; }
            Vector3 lower=new Vector3(float.PositiveInfinity,float.PositiveInfinity,float.PositiveInfinity);
            Vector3 upper=new Vector3(float.NegativeInfinity,float.NegativeInfinity,float.NegativeInfinity);
            Transform visual=null;
            bool first=true, common=true;
            foreach (var skin in plan.Skins)
            {
                if (!skin || !skin.sharedMesh) return false;
                var pivot=FirstChild(skin.transform,root);
                if (first) { visual=pivot; first=false; }
                if (!pivot || pivot!=visual) common=false;
                foreach (var bone in skin.bones)
                    if (FirstChild(bone,root)!=visual) common=false;
                if (skin.rootBone && FirstChild(skin.rootBone,root)!=visual) common=false;
                var bounds=skin.localBounds;
                if (!TelekinesisThrowMath.Finite(bounds.center) || !TelekinesisThrowMath.Finite(bounds.extents)) return false;
                for (int i=0;i<8;i++)
                {
                    var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3(
                        (i&1)==0?-1f:1f,(i&2)==0?-1f:1f,(i&4)==0?-1f:1f));
                    var local=root.InverseTransformPoint(skin.transform.TransformPoint(corner));
                    if (!TelekinesisThrowMath.Finite(local)) return false;
                    lower=Vector3.Min(lower,local); upper=Vector3.Max(upper,local);
                }
            }
            var centre=(lower+upper)*.5f;
            var half=(upper-lower)*.5f*min;
            // A sphere must support the model when it rolls onto another
            // axis, not only in the upright pose.
            float radius=SupportRadius(half);
            float extent=Mathf.Max(lower.magnitude,upper.magnitude)*max;
            if (!TelekinesisBalance.Finite(radius) || !TelekinesisBalance.Finite(extent)
                || radius<.035f || radius>4f || extent>8f)
            { reason="invalid Blob bounds; radius="+radius+"; extent="+extent; return false; }
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone=root, Core=true, CoreCenter=centre, CoreRadius=radius, Mass=2f
            });
            plan.Extent=extent; plan.IsSoftBody=true;
            // A common visual subtree is optional: if skin/bones cross root
            // branches, still permit rigid motion but never scale the physics.
            if (common && visual && TelekinesisThrowMath.Finite(visual.localScale)
                && Mathf.Abs(visual.localScale.x)>.00001f && Mathf.Abs(visual.localScale.y)>.00001f
                && Mathf.Abs(visual.localScale.z)>.00001f)
                plan.SoftVisualRoot=visual;
            reason=null; return true;
        }
    }

    // Only installed on owner-side procedural Blob proxies, not observers
    // or live creatures. Collision response is cosmetic and bounded.
    internal sealed class SoftBodyImpact : MonoBehaviour
    {
        private float amount, at;
        internal float Current => amount*Mathf.Exp(-9f*Mathf.Max(0f,Time.realtimeSinceStartup-at));
        private void OnCollisionEnter(Collision collision)
        {
            if (collision==null || !TelekinesisThrowMath.Finite(collision.relativeVelocity)) return;
            float speed=collision.relativeVelocity.magnitude;
            amount=Mathf.Max(Current,Mathf.Clamp((speed-1f)*.035f,0f,SoftBodyRagdollPlanner.MaxSquash));
            at=Time.realtimeSinceStartup;
        }
    }
}
