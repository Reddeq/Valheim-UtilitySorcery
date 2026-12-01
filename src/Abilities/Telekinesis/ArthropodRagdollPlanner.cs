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
            return (key.Contains("leg") || key.Contains("frontarm") || key.Contains("frontfoot") || key.Contains("backfoot"))
                && key != "legs" && key != "legroot"
                && !key.Contains("ik") && !key.Contains("ctrl") && !key.Contains("control") && !key.Contains("target")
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
                || key.StartsWith("lfrontarm", StringComparison.Ordinal)
                || key.StartsWith("lfrontfoot", StringComparison.Ordinal)
                || key.StartsWith("lbackfoot", StringComparison.Ordinal)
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
                || key.StartsWith("rfrontarm", StringComparison.Ordinal)
                || key.StartsWith("rfrontfoot", StringComparison.Ordinal)
                || key.StartsWith("rbackfoot", StringComparison.Ordinal)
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

        private static Transform Unique(List<Transform> bones, string key)
        {
            Transform match = null;
            foreach (var bone in bones)
            {
                if (!bone || ProceduralRagdollBuilder.BoneKey(bone.name) != key) continue;
                if (match && match != bone) return null;
                match = bone;
            }
            return match;
        }

        // Exact roles from the P5 in-game hierarchy dump. Left/right and
        // front/rear are determined by the rig, not by authored world axes.
        internal static string[] ChainKeys(bool brute, bool left, bool front)
        {
            string side = left ? "l" : "r";
            if (front)
                return brute
                    ? new[] { side+"frontarm1", side+"frontarm2", side+"frontarm3", side+"frontfoot" }
                    : new[] { side+"frontarm1", side+"frontarm2", side+"frontarm3" };
            return brute
                ? new[] { side+"backleg1", side+"backleg2", side+"backleg3", side+"backfoot" }
                : new[] { side+"backleg1", side+"backleg2" };
        }

        private static bool TryChain(List<Transform> bones, Transform core, string[] keys,
            out Chain chain, out string reason)
        {
            chain = new Chain();
            Transform previous = core;
            foreach (var key in keys)
            {
                var node = Unique(bones, key);
                if (!node || !Descends(node, previous))
                { reason = "missing, ambiguous or disconnected role " + key; return false; }
                chain.Nodes.Add(node);
                previous = node;
            }
            chain.Root = chain.Nodes[0];
            reason = null; return true;
        }

        private static bool PairGeometry(Chain a, Chain b)
        {
            if (a.Nodes.Count != b.Nodes.Count) return false;
            for (int i = 1; i < a.Nodes.Count; i++)
            {
                float x = (a.Nodes[i].position - a.Nodes[i-1].position).magnitude;
                float y = (b.Nodes[i].position - b.Nodes[i-1].position).magnitude;
                if (!TelekinesisBalance.Finite(x) || !TelekinesisBalance.Finite(y)
                    || x < .02f || y < .02f || Mathf.Max(x,y) > Mathf.Min(x,y)*3f)
                    return false;
            }
            return true;
        }

        internal static bool TrySegments(ProceduralRagdollBuilder.Plan plan, List<Transform> bones, out string reason)
        {
            reason = "invalid arthropod source";
            if (plan == null || !plan.Source || !Eligible(plan.Source.name)) return false;
            var root = plan.Source.transform;
            var core = Unique(bones, "hip");
            if (!core || !Descends(core, root) || !Uniform(core))
            { reason = "missing or invalid hip core; bones=" + Dump(bones); return false; }

            bool brute = plan.Source.name == "SeekerBrute";
            var chains = new List<Chain>();
            // Fixed wire order: front left/right, rear left/right. The source
            // hierarchy confirms each path, including intervening shoulder
            // and pelvis bones on the soldier. CTRL bones are never selected.
            for (int pair = 0; pair < 2; pair++)
            {
                bool front = pair == 0;
                if (!TryChain(bones, core, ChainKeys(brute, true, front), out var left, out reason)
                    || !TryChain(bones, core, ChainKeys(brute, false, front), out var right, out reason))
                { reason += "; bones=" + Dump(bones); return false; }
                if (!PairGeometry(left, right))
                { reason = "mismatched " + (front ? "front" : "rear") + " segment lengths; bones=" + Dump(bones); return false; }
                chains.Add(left); chains.Add(right);
            }
            var unique = new HashSet<Transform>();
            foreach (var chain in chains)
                foreach (var node in chain.Nodes)
                    if (!unique.Add(node))
                    { reason = "duplicate physical leg role " + node.name; return false; }
            for (int a = 0; a < chains.Count; a++)
                for (int b = a+1; b < chains.Count; b++)
                    if (Descends(chains[a].Root, chains[b].Root) || Descends(chains[b].Root, chains[a].Root))
                    { reason = "overlapping leg chains"; return false; }

            // Estimate the shell from the actual attachment points. Some
            // authored roots overlap or sit close to the midline, so also
            // sample the longitudinal spacing and the first segment lengths.
            var centre = Vector3.zero;
            foreach (var chain in chains) centre += chain.Root.position;
            centre /= chains.Count;
            float lateral = Mathf.Max((chains[0].Root.position-chains[1].Root.position).magnitude,
                (chains[2].Root.position-chains[3].Root.position).magnitude)*.5f;
            float longitudinal = ((chains[0].Root.position+chains[1].Root.position)*.5f
                -(chains[2].Root.position+chains[3].Root.position)*.5f).magnitude;
            float firstLength = 0;
            foreach (var chain in chains)
                firstLength += (chain.Nodes[1].position-chain.Root.position).magnitude;
            firstLength /= chains.Count;
            if (!TelekinesisThrowMath.Finite(centre) || !TelekinesisBalance.Finite(lateral)
                || !TelekinesisBalance.Finite(longitudinal) || !TelekinesisBalance.Finite(firstLength))
            { reason = "nonfinite core geometry"; return false; }
            float radius = Mathf.Clamp(Mathf.Max(lateral*.7f, longitudinal*.4f, firstLength*.25f), .05f, 2.5f);
            var centreLocal = core.InverseTransformPoint(centre);
            if (!TelekinesisThrowMath.Finite(centreLocal) || (centre-core.position).magnitude > 3.5f)
            { reason = "invalid core centre; metres=" + (centre-core.position).magnitude; return false; }
            plan.Segments.Add(new ProceduralRagdollBuilder.Segment {
                Bone = core, Core = true, CoreCenter = centreLocal, CoreRadius = radius, Mass = 8f
            });
            foreach (var chain in chains)
                if (!AddChain(plan, chain, core, root, out reason))
                { reason += "; bones=" + Dump(bones); return false; }
            var coreOffset = (core.position - root.position).magnitude;
            plan.Extent = Mathf.Max(plan.Extent, coreOffset, (centre - root.position).magnitude + radius);
            int expected = brute ? 13 : 9;
            if (plan.Segments.Count != expected || !TelekinesisBalance.Finite(plan.Extent) || plan.Extent > 10f)
            { reason = "invalid arthropod body count=" + plan.Segments.Count + "; extent=" + plan.Extent; return false; }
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
