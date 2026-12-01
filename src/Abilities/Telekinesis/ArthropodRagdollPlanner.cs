using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // P5: inspect existing skinned Seeker hierarchies. This is intentionally
    // conservative until real prefab diagnostics are available. Never invent
    // a leg from a jaw, wing, IK target or arbitrary unlabelled branch.
    internal static class ArthropodRagdollPlanner
    {
        internal static bool Eligible(string name) =>
            name == "Seeker" || name == "SeekerBrood" || name == "SeekerBrute";

        internal static bool LegLabel(string name)
        {
            var key = ProceduralRagdollBuilder.BoneKey(name);
            return key.Contains("leg") && key != "legs" && key != "legroot"
                && !key.Contains("ik") && !key.Contains("control") && !key.Contains("target")
                && !key.Contains("pole") && !key.Contains("helper") && !key.Contains("pincer")
                && !key.Contains("mandible") && !key.Contains("wing");
        }

        // Do not mistake the initial L in 'leg' for a left-side marker.
        // Returns -1 for left, +1 for right, 0 when absent/ambiguous.
        internal static int LegSide(string name)
        {
            var key = ProceduralRagdollBuilder.BoneKey(name);
            bool left = key.StartsWith("left", StringComparison.Ordinal)
                || key.EndsWith("left", StringComparison.Ordinal)
                || key.StartsWith("lleg", StringComparison.Ordinal)
                || key.StartsWith("lfrontleg", StringComparison.Ordinal)
                || key.StartsWith("lbackleg", StringComparison.Ordinal)
                || key.StartsWith("lmidleg", StringComparison.Ordinal)
                || key.StartsWith("lmiddleleg", StringComparison.Ordinal)
                || key.StartsWith("lhindleg", StringComparison.Ordinal)
                || key.StartsWith("lforeleg", StringComparison.Ordinal)
                || key.EndsWith("l", StringComparison.Ordinal);
            bool right = key.StartsWith("right", StringComparison.Ordinal)
                || key.EndsWith("right", StringComparison.Ordinal)
                || key.StartsWith("rleg", StringComparison.Ordinal)
                || key.StartsWith("rfrontleg", StringComparison.Ordinal)
                || key.StartsWith("rbackleg", StringComparison.Ordinal)
                || key.StartsWith("rmidleg", StringComparison.Ordinal)
                || key.StartsWith("rmiddleleg", StringComparison.Ordinal)
                || key.StartsWith("rhindleg", StringComparison.Ordinal)
                || key.StartsWith("rforeleg", StringComparison.Ordinal)
                || key.EndsWith("r", StringComparison.Ordinal);
            return left == right ? 0 : left ? -1 : 1;
        }

        private sealed class Chain
        {
            internal Transform Root;
            internal readonly List<Transform> Nodes = new List<Transform>();
            internal float Lateral, Forward;
            internal int Side;
        }

        private static bool Descends(Transform child, Transform parent) =>
            child && parent && child != parent && child.IsChildOf(parent);

        private static bool Uniform(Transform node)
        {
            if (!node) return false;
            var scale = node.lossyScale;
            if (!TelekinesisThrowMath.Finite(scale)) return false;
            float min = Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z));
            float max = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
            return min > .00001f && max / min < 1.05f;
        }

        private static string Dump(List<Transform> bones)
        {
            var output = new StringBuilder();
            int count = 0;
            foreach (var bone in bones)
            {
                if (!bone || count++ >= 160) break;
                if (output.Length != 0) output.Append(", ");
                output.Append(bone.name).Append("<-").Append(bone.parent ? bone.parent.name : "-");
            }
            return output.ToString();
        }

        internal static bool TrySegments(ProceduralRagdollBuilder.Plan plan, List<Transform> bones, out string reason)
        {
            reason = "invalid arthropod source";
            if (plan == null || !plan.Source || !Eligible(plan.Source.name)) return false;
            var root = plan.Source.transform;
            var labelled = new HashSet<Transform>();
            foreach (var bone in bones)
                if (bone && LegLabel(bone.name)) labelled.Add(bone);
            var chains = new List<Chain>();
            // Iterate in deterministic prefab hierarchy order, not HashSet order.
            foreach (var bone in root.GetComponentsInChildren<Transform>(true))
            {
                if (!labelled.Contains(bone)) continue;
                bool nested = false;
                for (var parent = bone.parent; parent && parent != root; parent = parent.parent)
                    if (labelled.Contains(parent)) { nested = true; break; }
                if (!nested) chains.Add(new Chain { Root = bone });
            }

            if (chains.Count < 4 || chains.Count > 8 || chains.Count % 2 != 0)
            { reason = "expected 4, 6 or 8 independent leg roots; found=" + chains.Count + "; bones=" + Dump(bones); return false; }

            foreach (var chain in chains)
            {
                foreach (var bone in chain.Root.GetComponentsInChildren<Transform>(true))
                    if (labelled.Contains(bone)) chain.Nodes.Add(bone);
                // Chains must be linear, not branched controls or multiple legs
                // under a shared labelled group. Use 2-4 labelled joints.
                if (chain.Nodes.Count < 2 || chain.Nodes.Count > 5)
                { reason = "unsupported leg chain " + chain.Root.name + "; joints=" + chain.Nodes.Count + "; bones=" + Dump(bones); return false; }
                for (int i = 1; i < chain.Nodes.Count; i++)
                    if (!Descends(chain.Nodes[i], chain.Nodes[i - 1]))
                    { reason = "branched leg chain " + chain.Root.name + "; bones=" + Dump(bones); return false; }
                chain.Side = LegSide(chain.Root.name);
                foreach (var node in chain.Nodes)
                {
                    int side = LegSide(node.name);
                    if (side == 0) continue;
                    if (chain.Side != 0 && chain.Side != side)
                    { reason = "conflicting leg side " + chain.Root.name + "; bones=" + Dump(bones); return false; }
                    chain.Side = side;
                }
            }

            // Lowest common ancestor of all independent legs becomes the one
            // central physical body. No invented torso transform.
            Transform core = chains[0].Root.parent;
            while (core && core != root)
            {
                bool common = true;
                foreach (var chain in chains)
                    if (!Descends(chain.Root, core)) { common = false; break; }
                if (common) break;
                core = core.parent;
            }
            if (!core || core == root || !bones.Contains(core) || !Uniform(core))
            { reason = "no suitable common leg ancestor; bones=" + Dump(bones); return false; }

            var centre = Vector3.zero;
            foreach (var chain in chains) centre += chain.Root.position;
            centre /= chains.Count;
            if (!TelekinesisThrowMath.Finite(centre))
            { reason = "nonfinite leg centre"; return false; }
            var left = new List<Chain>();
            var right = new List<Chain>();
            // Geometry supplements names for rigs without explicit side
            // labels. Named and unnamed chains must agree on one side axis.
            int namedOrientation = 0;
            float span = 0f;
            foreach (var chain in chains)
            {
                var delta = chain.Root.position - centre;
                chain.Lateral = Vector3.Dot(delta, root.right);
                chain.Forward = Vector3.Dot(delta, root.forward);
                span = Mathf.Max(span, Mathf.Abs(chain.Lateral));
                if (!TelekinesisBalance.Finite(chain.Lateral) || !TelekinesisBalance.Finite(chain.Forward)
                    || Mathf.Abs(chain.Lateral) < .015f)
                { reason = "leg root too close to centre plane: " + chain.Root.name + "; bones=" + Dump(bones); return false; }
                if (chain.Side != 0)
                {
                    int orientation = chain.Side * (chain.Lateral < 0 ? -1 : 1);
                    if (namedOrientation != 0 && namedOrientation != orientation)
                    { reason = "inconsistent named leg geometry; bones=" + Dump(bones); return false; }
                    namedOrientation = orientation;
                }
                if (chain.Lateral < 0) left.Add(chain); else right.Add(chain);
            }
            if (left.Count != right.Count)
            { reason = "unbalanced bilateral legs; left=" + left.Count + "; right=" + right.Count + "; bones=" + Dump(bones); return false; }
            // Stable pair order in the prefab's forward axis. Ties resolved
            // by the original hierarchy order, not instance IDs.
            left.Sort((a,b) => { int c = a.Forward.CompareTo(b.Forward); return c != 0 ? c : chains.IndexOf(a).CompareTo(chains.IndexOf(b)); });
            right.Sort((a,b) => { int c = a.Forward.CompareTo(b.Forward); return c != 0 ? c : chains.IndexOf(a).CompareTo(chains.IndexOf(b)); });
            for (int i = 0; i < left.Count; i++)
                if (Mathf.Abs(left[i].Forward - right[i].Forward) > Mathf.Max(.12f, span * .9f)
                    || Mathf.Abs(Mathf.Abs(left[i].Lateral) - Mathf.Abs(right[i].Lateral)) > Mathf.Max(.12f, span * .7f)
                    || left[i].Nodes.Count != right[i].Nodes.Count)
                { reason = "mismatched bilateral leg pair: " + left[i].Root.name + "/" + right[i].Root.name + "; bones=" + Dump(bones); return false; }

            // Central body has most of the mass. Its sphere approximates the
            // shell around leg roots, with a conservative bounded radius.
            float radius = Mathf.Clamp(span * .7f, .08f, 2.5f);
            var centreLocal = core.InverseTransformPoint(centre);
            if (!TelekinesisThrowMath.Finite(centreLocal) || (centre-core.position).magnitude > 3.5f)
            { reason = "invalid core centre"; return false; }
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone = core, Core = true, CoreCenter = centreLocal, CoreRadius = radius, Mass = 8f
            });
            for (int i = 0; i < left.Count; i++)
            {
                if (!AddChain(plan, left[i], core, root, out reason)
                    || !AddChain(plan, right[i], core, root, out reason))
                { reason += "; bones=" + Dump(bones); return false; }
            }
            var coreOffset = (core.position - root.position).magnitude;
            plan.Extent = Mathf.Max(plan.Extent, coreOffset, (centre - root.position).magnitude + radius);
            if (plan.Segments.Count < 9 || plan.Segments.Count > 33 || !TelekinesisBalance.Finite(plan.Extent)
                || plan.Extent > 10f)
            { reason = "invalid arthropod body count or extent=" + plan.Extent; return false; }
            plan.IsArthropod = true;
            reason = null; return true;
        }

        private static bool AddChain(ProceduralRagdollBuilder.Plan plan, Chain chain, Transform core,
            Transform root, out string reason)
        {
            reason = "invalid leg " + chain.Root.name;
            // Use each labelled joint except the terminal tip as a physical
            // segment. For a two-joint chain add the final body as well, using
            // the existing bounded distal-length extrapolation in the builder.
            int count = Mathf.Max(2, chain.Nodes.Count - 1);
            for (int i = 0; i < count; i++)
            {
                var bone = chain.Nodes[i];
                var parent = i == 0 ? core : chain.Nodes[i - 1];
                var end = i + 1 < chain.Nodes.Count ? chain.Nodes[i + 1] : null;
                if (!Uniform(bone) || !Descends(bone, parent)) return false;
                var delta = end ? end.position - bone.position : (bone.position - parent.position) * .8f;
                var length = delta.magnitude;
                if (!TelekinesisThrowMath.Finite(delta) || length < .02f || length > 4f)
                { reason = "invalid leg segment " + bone.name + "; length=" + length; return false; }
                plan.Extent = Mathf.Max(plan.Extent, (bone.position-root.position).magnitude,
                    (bone.position+delta-root.position).magnitude);
                plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                    Bone = bone, Parent = parent, End = end,
                    Mass = i == 0 ? .9f : .45f, Width = i == 0 ? .16f : .12f,
                    Swing = i == 0 ? 40f : 25f
                });
            }
            reason = null; return true;
        }
    }
}
