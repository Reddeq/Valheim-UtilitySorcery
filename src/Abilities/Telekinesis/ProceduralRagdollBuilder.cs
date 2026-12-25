using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // P4: semantic humanoid discovery for creatures without a usable native
    // ragdoll. Build creates only transforms, renderers and physics components.
    internal static class ProceduralRagdollBuilder
    {
        internal sealed class Plan
        {
            internal GameObject Source;
            internal readonly List<Transform> Nodes = new List<Transform>();
            internal readonly List<SkinnedMeshRenderer> Skins = new List<SkinnedMeshRenderer>();
            internal readonly List<MeshRenderer> StaticMeshes = new List<MeshRenderer>();
            internal readonly List<Segment> Segments = new List<Segment>();
            internal float Extent;
            internal int BodyCount => Segments.Count;
            internal bool IsArthropod;
            internal string SmallKind;
            internal bool IsSmallCreature => SmallKind != null;
            internal bool IsWinged => SmallKind == "winged";
            internal bool IsSerpentine, IsSoftBody;
            internal bool IsSpecialHumanoid, IsSpectral;
            internal bool IsGjall, IsWisp;
            internal bool IsP9 => IsGjall || IsWisp;
            internal bool IsGhost => IsSpectral && Source && GhostHumanoid(Source.name);
            internal bool IsFrostTroll => IsSpecialHumanoid && Source && Source.name == "TrollFrost";
            internal Transform SoftVisualRoot;
            internal bool AnimatedPositions => IsMorgen || IsArthropod || IsSmallCreature || IsSerpentine || IsSoftBody || IsSpectral || IsP9;
            internal string Kind => IsGjall ? "gjall" : IsWisp ? "wisp"
                : IsSpectral ? "spectral humanoid" : IsSpecialHumanoid ? "special humanoid"
                : IsSoftBody ? "soft body" : IsSerpentine ? "serpentine" : SmallKind ?? (IsArthropod ? "arthropod" : "humanoid");
            internal bool IsMorgen => Source && (Source.name == "Morgen" || Source.name == "Morgen_NonSleeping");
        }
        internal sealed class Segment
        {
            internal Transform Bone, End, Parent;
            internal float Mass, Width, Swing;
            internal bool Head, Core;
            // Core sphere uses a centre in the source bone's local coordinates
            // and an explicit radius in world metres.
            internal Vector3 CoreCenter;
            internal float CoreRadius;
            // Small wing/leg tips can specify a bounded local segment vector
            // when the mesh has no explicit terminal bone.
            internal Vector3? LocalSegment;
        }
        // The registry and force service still enforce Character/MonsterAI,
        // boss, hostility, taming, ownership and other gameplay gates.
        internal static bool Eligible(string name) =>
            !string.IsNullOrEmpty(name)
            && !string.Equals(name, "Hen", StringComparison.Ordinal)
            && name.IndexOf("Friendly", StringComparison.OrdinalIgnoreCase) < 0
            && name.IndexOf("Summon", StringComparison.OrdinalIgnoreCase) < 0
            && name.IndexOf("TrainingDummy", StringComparison.OrdinalIgnoreCase) < 0;

        private static bool TestedSkeleton(string name) =>
            name == "Skeleton" || name.StartsWith("Skeleton_", StringComparison.Ordinal);

        internal static bool ExtraAppendage(string name)
        {
            var key = BoneKey(name);
            return key.Contains("wing") || key.Contains("tentacle") || key.Contains("mandible")
                || key.Contains("pedipalp") || key.Contains("pincer")
                || key.Contains("foreleg") || key.Contains("hindleg")
                || key.Contains("frontleg") || key.Contains("backleg")
                || key.Contains("middleleg");
        }

        // Measurements are in world metres projected onto the creature's
        // authored up axis. Reject four-legged/crawling rigs with superficially
        // humanoid bone names. No changes to the previously tested skeletons.
        internal static bool UprightShape(float torsoRise, float headRise,
            float leftLegDrop, float rightLegDrop, float shoulderSpan, float hipSpan)
        {
            return TelekinesisBalance.Finite(torsoRise) && TelekinesisBalance.Finite(headRise)
                && TelekinesisBalance.Finite(leftLegDrop) && TelekinesisBalance.Finite(rightLegDrop)
                && TelekinesisBalance.Finite(shoulderSpan) && TelekinesisBalance.Finite(hipSpan)
                && torsoRise > .04f && headRise > .025f
                && leftLegDrop > .04f && rightLegDrop > .04f
                && shoulderSpan > .04f && hipSpan > .025f
                && shoulderSpan < (torsoRise + headRise) * 4f
                && hipSpan < (leftLegDrop + rightLegDrop) * 4f;
        }

        internal static float SegmentLimit(string name, float extent)
        {
            if (!TelekinesisBalance.Finite(extent) || extent <= 0) return 3f;
            // Keep the normal limit for ordinary humanoids. Large named rigs
            // get a bounded size-dependent allowance, not an unrestricted joint.
            if (name == "Barka" || name == "Morgen" || name == "Morgen_NonSleeping")
                return Mathf.Clamp(extent, 3f, 6f);
            return 3f;
        }

        internal static string BoneKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int colon = name.LastIndexOf(':');
            if (colon >= 0) name = name.Substring(colon + 1);
            var b = new StringBuilder(name.Length);
            foreach (var ch in name) if (char.IsLetterOrDigit(ch)) b.Append(char.ToLowerInvariant(ch));
            var key = b.ToString();
            foreach (var prefix in new[] { "mixamorig", "bip001", "bip01", "bip1", "bip", "bone" })
                if (key.StartsWith(prefix, StringComparison.Ordinal) && key.Length > prefix.Length)
                    return key.Substring(prefix.Length);
            return key;
        }

        private static Transform Find(List<Transform> bones, params string[] aliases)
        {
            // Alias priority is explicit; never pick arbitrarily among two
            // different transforms with the same normalized name.
            foreach (var alias in aliases)
            {
                Transform found = null;
                bool ambiguous = false;
                foreach (var bone in bones)
                    if (BoneKey(bone.name) == alias)
                    { if (found && found != bone) { ambiguous = true; break; } found = bone; }
                if (found && !ambiguous) return found;
            }
            return null;
        }
        private static Transform Side(List<Transform> bones, bool left, params string[] stems)
        {
            var aliases = new List<string>();
            var shortSide = left ? "l" : "r";
            var longSide = left ? "left" : "right";
            foreach (var stem in stems)
            {
                aliases.Add(longSide + stem); aliases.Add(stem + longSide);
                aliases.Add(shortSide + stem); aliases.Add(stem + shortSide);
            }
            return Find(bones, aliases.ToArray());
        }
        private static bool Descends(Transform child, Transform parent) =>
            child && parent && child != parent && child.IsChildOf(parent);
        private static bool UniformScale(Transform bone)
        {
            var scale = bone.lossyScale;
            if (!TelekinesisThrowMath.Finite(scale)) return false;
            float min = Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z));
            float max = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
            return min > .00001f && max / min < 1.05f;
        }
        private static bool ActiveUnder(Transform node, Transform root)
        {
            while (node && node != root)
            { if (!node.gameObject.activeSelf) return false; node = node.parent; }
            return node == root;
        }
        private static bool AddPath(HashSet<Transform> needed, Transform node, Transform root)
        {
            if (!node || node != root && !node.IsChildOf(root)) return false;
            while (node)
            {
                needed.Add(node);
                if (node == root) return true;
                node = node.parent;
            }
            return false;
        }
        private static string Describe(List<Transform> bones)
        {
            var names = new List<string>();
            foreach (var bone in bones) if (names.Count < 120) names.Add(bone.name);
            return string.Join(", ", names);
        }
        internal static bool TryPlan(GameObject source, out Plan result, out string reason)
        {
            result = null; reason = "missing eligible source";
            if (!source || !Eligible(source.name)) return false;
            var plan = new Plan { Source = source };
            var root = source.transform;
            var needed = new HashSet<Transform>();
            var skinSet = new HashSet<Transform>();
            var candidates = new List<Transform>();
            foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.enabled || !skin.sharedMesh || !ActiveUnder(skin.transform, root)) continue;
                var skinBones = skin.bones;
                if (skinBones == null || skinBones.Length == 0) continue;
                if (!AddPath(needed, skin.transform, root)) return false;
                foreach (var bone in skinBones)
                {
                    if (!AddPath(needed, bone, root))
                    { reason = "skin has missing/external bones"; return false; }
                    // Include intermediate skeletal nodes, not arbitrary FX.
                    var current = bone;
                    while (current && current != root)
                    {
                        if (skinSet.Add(current)) candidates.Add(current);
                        current = current.parent;
                    }
                }
                if (skin.rootBone && !AddPath(needed, skin.rootBone, root))
                { reason = "skin root outside source"; return false; }
                plan.Skins.Add(skin);
            }
            bool small = SmallCreatureRagdollPlanner.Eligible(source.name);
            bool serpentine = SerpentineRagdollPlanner.Eligible(source.name);
            bool soft = SoftBodyRagdollPlanner.Eligible(source.name);
            bool special = SpecialHumanoidEligible(source.name);
            if (P9RagdollPlanner.Eligible(source.name))
            {
                if (source.name == "FrostWisp")
                    foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (!renderer.enabled || !ActiveUnder(renderer.transform,root)) continue;
                        var filter=renderer.GetComponent<MeshFilter>();
                        if (!filter || !filter.sharedMesh) continue;
                        if (!AddPath(needed,renderer.transform,root)) return false;
                        plan.StaticMeshes.Add(renderer);
                    }
                if (needed.Count>512 || plan.Skins.Count+plan.StaticMeshes.Count>32)
                { reason="P9 visual hierarchy exceeds budget"; return false; }
                if (!P9RagdollPlanner.TrySegments(plan,candidates,out reason)) return false;
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                    if (needed.Contains(node) && node!=root) plan.Nodes.Add(node);
                result=plan; reason=null; return true;
            }
            if (plan.Skins.Count == 0 || candidates.Count < (soft ? 1 : small ? 3 : serpentine ? 6 : special ? 7 : 11))
            { reason = "no active procedural skin; bones=" + Describe(candidates); return false; }
            if (needed.Count > 512 || plan.Skins.Count > 32)
            { reason = "visual hierarchy exceeds procedural budget"; return false; }

            if (special)
            {
                if (!TrySpecialHumanoid(plan, candidates, out reason)) return false;
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                    if (needed.Contains(node) && node != root) plan.Nodes.Add(node);
                result = plan; reason = null; return true;
            }

            if (soft)
            {
                if (!SoftBodyRagdollPlanner.TrySegments(plan, out reason)) return false;
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                    if (needed.Contains(node) && node != root) plan.Nodes.Add(node);
                result = plan; reason = null; return true;
            }

            if (serpentine)
            {
                if (!SerpentineRagdollPlanner.TrySegments(plan, candidates, out reason)) return false;
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                    if (needed.Contains(node) && node != root) plan.Nodes.Add(node);
                result = plan; reason = null; return true;
            }

            if (small)
            {
                if (!SmallCreatureRagdollPlanner.TrySegments(plan, candidates, out reason)) return false;
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                    if (needed.Contains(node) && node != root) plan.Nodes.Add(node);
                result = plan; reason = null; return true;
            }

            if (ArthropodRagdollPlanner.Eligible(source.name))
            {
                if (!ArthropodRagdollPlanner.TrySegments(plan, candidates, out reason))
                    return false;
                foreach (var node in source.GetComponentsInChildren<Transform>(true))
                    if (needed.Contains(node) && node != root) plan.Nodes.Add(node);
                result = plan; reason = null; return true;
            }

            bool tested = TestedSkeleton(source.name);
            if (!tested)
                foreach (var bone in candidates)
                    if (ExtraAppendage(bone.name))
                    { reason = "requires non-humanoid profile: " + bone.name; return false; }

            var hips = Find(candidates, "hips", "pelvis", "hip", "rootpelvis", "hipbone", "pelvis1", "pelvisbone");
            var head = Find(candidates, "head", "head1", "headbone", "head01", "skull");
            // Targeted overrides observed in the P4 catalogue. They still
            // have to pass native ancestry, size and scale checks.
            bool frostTroll = source.name == "TrollFrost";
            bool wraith = source.name == "Wraith";
            bool valkyrie = source.name == "FallenValkyrie";
            bool barka = source.name == "Barka";
            bool ulv = source.name == "Ulv";
            bool morgen = source.name == "Morgen" || source.name == "Morgen_NonSleeping";
            bool writhan = source.name == "Writhan";
            if (!hips && frostTroll) hips = Find(candidates, "spine0");
            if (!hips && wraith) hips = Find(candidates, "spine1");
            var upperArms = new Transform[2]; var lowerArms = new Transform[2];
            var hands = new Transform[2]; var upperLegs = new Transform[2];
            var lowerLegs = new Transform[2]; var feet = new Transform[2];
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                upperArms[side] = Side(candidates, left, "upperarm", "uparm", "armupper", "arm", "humerus", "upperarm01");
                lowerArms[side] = Side(candidates, left, "forearm", "lowerarm", "armlower", "elbow", "forearm01", "underarm");
                hands[side] = Side(candidates, left, "hand", "wrist");
                upperLegs[side] = Side(candidates, left, "thigh", "upleg", "upperleg", "legupper", "femur", "thigh01");
                lowerLegs[side] = Side(candidates, left, "calf", "shin", "lowerleg", "leglower", "leg", "knee", "tibia", "calf01");
                feet[side] = Side(candidates, left, "foot", "ankle");
                if (barka && !lowerArms[side])
                    lowerArms[side] = Side(candidates, left, "lowerarma");
                if (ulv && !lowerLegs[side])
                    lowerLegs[side] = Side(candidates, left, "midleg", "lowleg");
                if (wraith || valkyrie)
                {
                    if (!upperArms[side]) upperArms[side] = Side(candidates, left, valkyrie ? "arm0" : "arm1");
                    if (!lowerArms[side]) lowerArms[side] = Side(candidates, left, valkyrie ? "arm1" : "arm2");
                    if (!upperLegs[side]) upperLegs[side] = Side(candidates, left, valkyrie ? "leg0" : "leg1");
                    if (!lowerLegs[side]) lowerLegs[side] = Side(candidates, left, valkyrie ? "leg1" : "leg2");
                }
            }
            // Try torso aliases, but insist that head and both upper arms
            // descend from the selected torso in the actual native hierarchy.
            Transform chest = null;
            foreach (var name in new[] { "upperchest", "chest", "spine3", "spine03", "spine2", "spine02", "spine1", "spine01", "spine", "torso", "body" })
            {
                var node = Find(candidates, name);
                if (Descends(node, hips) && (morgen && !head || Descends(head, node))
                    && Descends(upperArms[0], node) && Descends(upperArms[1], node))
                { chest = node; break; }
            }
            // Some stylized rigs branch their shoulders directly from the
            // pelvis rather than chest. Accept that only for named variants,
            // and keep both arm chains within the pelvis hierarchy.
            if (!chest && (writhan || wraith || frostTroll || valkyrie || morgen))
                foreach (var name in new[] { "chest", "spine3", "spine2", "spine1", "spine" })
                {
                    var node = Find(candidates, name);
                    if (Descends(node, hips) && (morgen && !head || Descends(head, node))
                        && Descends(upperArms[0], hips) && Descends(upperArms[1], hips))
                    { chest = node; break; }
                }
            if (!hips || !chest || (!head && !morgen))
            { reason = "hips/chest/head mapping failed; bones=" + Describe(candidates); return false; }
            for (int side = 0; side < 2; side++)
                if (!Descends(lowerArms[side], upperArms[side]) || !Descends(upperLegs[side], hips)
                    || !Descends(lowerLegs[side], upperLegs[side]))
                { reason = "arm/leg mapping failed; bones=" + Describe(candidates); return false; }

            if (!tested)
            {
                var up = root.up;
                float torsoRise = Vector3.Dot(chest.position - hips.position, up);
                // Morgen has a mouth in the torso, not an independent head.
                // Keep the jaws animated/attached to the chest, not a fake head body.
                float headRise = head ? Vector3.Dot(head.position - chest.position, up) : torsoRise;
                float leftDrop = Vector3.Dot(hips.position - lowerLegs[0].position, up);
                float rightDrop = Vector3.Dot(hips.position - lowerLegs[1].position, up);
                var shoulders = upperArms[0].position - upperArms[1].position;
                var hipJoints = upperLegs[0].position - upperLegs[1].position;
                bool upright = UprightShape(torsoRise, headRise, leftDrop, rightDrop,
                    Vector3.ProjectOnPlane(shoulders, up).magnitude, Vector3.ProjectOnPlane(hipJoints, up).magnitude);
                // Ulv's authored pose is hunched forward; use actual torso
                // lengths instead of requiring a positive vertical rise.
                // All ancestry and independent limb checks below still apply.
                bool hunchedUlv = ulv && TelekinesisBalance.Finite(torsoRise) && TelekinesisBalance.Finite(headRise)
                    && leftDrop > .04f && rightDrop > .04f
                    && (chest.position - hips.position).magnitude > .04f
                    && (head.position - chest.position).magnitude > .025f
                    && shoulders.magnitude > .04f && hipJoints.magnitude > .025f;
                if (!upright && !hunchedUlv)
                { reason = "authored geometry is not an upright humanoid; torsoRise=" + torsoRise
                    + "; headRise=" + headRise + "; leftDrop=" + leftDrop + "; rightDrop=" + rightDrop
                    + "; shoulderSpan=" + Vector3.ProjectOnPlane(shoulders, up).magnitude
                    + "; hipSpan=" + Vector3.ProjectOnPlane(hipJoints, up).magnitude
                    + "; bones=" + Describe(candidates); return false; }
                // Require both arm chains to be independent and both leg chains
                // to be independent, not two aliases for one branch.
                if (Descends(upperArms[0], upperArms[1]) || Descends(upperArms[1], upperArms[0])
                    || Descends(upperLegs[0], upperLegs[1]) || Descends(upperLegs[1], upperLegs[0])
                    || Descends(upperLegs[0], chest) || Descends(upperLegs[1], chest))
                { reason = "ambiguous humanoid limb topology"; return false; }
            }
            plan.Segments.Add(new Segment { Bone = hips, End = chest, Mass = 4, Width = .32f, Swing = 20 });
            plan.Segments.Add(new Segment { Bone = chest, End = head, Mass = head ? 3 : 4, Width = head ? .29f : .45f, Swing = 25 });
            if (head) plan.Segments.Add(new Segment { Bone = head, Mass = 1, Width = .25f, Swing = 30, Head = true });
            for (int side = 0; side < 2; side++)
            {
                plan.Segments.Add(new Segment { Bone = upperArms[side], End = lowerArms[side], Mass = .9f, Width = .16f, Swing = 55 });
                plan.Segments.Add(new Segment { Bone = lowerArms[side], End = Descends(hands[side], lowerArms[side]) ? hands[side] : null, Mass = .65f, Width = .14f, Swing = 35 });
                plan.Segments.Add(new Segment { Bone = upperLegs[side], End = lowerLegs[side], Mass = 1.5f, Width = .21f, Swing = 40 });
                plan.Segments.Add(new Segment { Bone = lowerLegs[side], End = Descends(feet[side], lowerLegs[side]) ? feet[side] : null, Mass = 1, Width = .16f, Swing = 30 });
            }
            var bodySet = new HashSet<Transform>();
            foreach (var segment in plan.Segments)
            {
                if (!segment.Bone || !bodySet.Add(segment.Bone) || !UniformScale(segment.Bone))
                { reason = "duplicate body or unsupported bone scale: " + (segment.Bone ? segment.Bone.name : "<missing>"); return false; }
                var offset = segment.Bone.position - root.position;
                if (!TelekinesisThrowMath.Finite(offset)) { reason = "nonfinite bone"; return false; }
                plan.Extent = Mathf.Max(plan.Extent, offset.magnitude);
            }
            foreach (var segment in plan.Segments)
            {
                var parent = segment.Bone.parent;
                while (parent && !bodySet.Contains(parent)) parent = parent.parent;
                segment.Parent = parent;
                if (segment.Bone != hips && !parent)
                { reason = "disconnected physical bone"; return false; }
                var delta = SegmentDelta(segment);
                var segmentLimit = SegmentLimit(source.name, plan.Extent);
                if (!TelekinesisThrowMath.Finite(delta) || delta.magnitude < .025f || delta.magnitude > segmentLimit)
                { reason = "invalid segment length: " + segment.Bone.name + "; metres=" + delta.magnitude
                    + "; limit=" + segmentLimit + "; extent=" + plan.Extent; return false; }
            }
            var extentLimit = barka || morgen ? 12f : 8f;
            if (plan.Extent > extentLimit) { reason = "humanoid extent too large: " + plan.Extent; return false; }
            // Stable prefab preorder, including parents and mesh transforms.
            foreach (var node in source.GetComponentsInChildren<Transform>(true))
                if (needed.Contains(node) && node != root) plan.Nodes.Add(node);
            result = plan; reason = null; return true;
        }

        internal static bool SpecialHumanoidEligible(string name)
        {
            switch (name)
            {
                case "Ghost": case "Ghost_sleeping": case "Ghost_Void":
                case "Wraith": case "TrollFrost": case "Writhan": return true;
                default: return false;
            }
        }

        internal static bool GhostHumanoid(string name) =>
            name == "Ghost" || name == "Ghost_sleeping" || name == "Ghost_Void";

        internal static bool SpectralHumanoid(string name) => GhostHumanoid(name) || name == "Wraith";

        // The named P8 rigs are not necessarily upright, nor are the hips
        // necessarily the transform parent of the legs. Require known roles
        // and actual limb chains, allowing only bounded connections within
        // a common skeleton branch. Never alter the visual hierarchy.
        private static bool SameSkeleton(Transform a, Transform b, Transform root)
        {
            if (!a || !b || a==b || !a.IsChildOf(root) || !b.IsChildOf(root)) return false;
            var parent=a;
            while (parent && parent!=root)
            {
                if (b==parent || b.IsChildOf(parent)) return true;
                parent=parent.parent;
            }
            return false;
        }

        private static bool TrySpecialHumanoid(Plan plan, List<Transform> bones, out string reason)
        {
            var root=plan.Source.transform;
            var name=plan.Source.name;
            bool wraith=name=="Wraith", frost=name=="TrollFrost", writhan=name=="Writhan";
            bool spectral=SpectralHumanoid(name);
            bool legless=spectral && !wraith;
            var hips=Find(bones, wraith?"spine1":frost?"spine0":writhan?"hip":"hips");
            var chest=Find(bones, wraith?"spine3":writhan?"chest":"spine2");
            var head=Find(bones,"head");
            string dump=Describe(bones);
            reason="P8 torso chain missing; bones="+dump;
            if (!Descends(chest,hips) || !Descends(head,chest)) return false;

            var parts=new List<Segment>();
            var headward=head;
            var necks=new List<Transform>();
            if (writhan)
            {
                Transform last=chest;
                for (int i=1;i<=5;i++)
                {
                    var neck=Find(bones,"neck"+i);
                    if (!Descends(neck,last) || !Descends(head,neck))
                    { reason="P8 Writhan neck chain at "+i+"; bones="+dump; return false; }
                    necks.Add(neck); last=neck;
                }
                headward=necks[0];
            }
            Transform middleSpine=null;
            if (frost)
            {
                middleSpine=Find(bones,"spine1");
                if (!Descends(middleSpine,hips) || !Descends(chest,middleSpine))
                { reason="P8 frost troll middle spine missing; bones="+dump; return false; }
            }
            parts.Add(new Segment { Bone=hips, End=middleSpine?middleSpine:chest,
                Mass=4f, Width=.32f, Swing=25f });
            if (middleSpine)
                // Use the middle torso rather than the tailbone as the
                // tracking anchor. The pelvis remains an ordinary jointed body.
                parts.Add(new Segment { Bone=middleSpine, End=chest, Parent=hips, Mass=5f,
                    Width=.30f, Swing=35f });
            parts.Add(new Segment { Bone=chest, End=headward, Parent=middleSpine?middleSpine:hips,
                Mass=3f, Width=.29f, Swing=25f });
            for (int i=0;i<necks.Count;i++)
                parts.Add(new Segment { Bone=necks[i], End=i+1<necks.Count?necks[i+1]:head,
                    Parent=i==0?chest:necks[i-1], Mass=.65f, Width=.23f, Swing=22f });
            parts.Add(new Segment { Bone=head, Parent=necks.Count>0?necks[necks.Count-1]:chest,
                Mass=1f, Width=.25f, Swing=30f, Head=true });

            var upperArms=new Transform[2]; var upperLegs=new Transform[2];
            for (int side=0;side<2;side++)
            {
                bool left=side==0;
                var upper=Side(bones,left,wraith?"arm1":writhan?"upperarm":"arm");
                var lower=Side(bones,left,wraith?"arm2":writhan?"lowerarm":"forearm");
                var hand=Side(bones,left,"hand");
                upperArms[side]=upper;
                if (!SameSkeleton(upper,chest,root) || !Descends(lower,upper) || !Descends(hand,lower))
                { reason="P8 arm chain missing side="+side+"; bones="+dump; return false; }
                parts.Add(new Segment { Bone=upper, End=lower, Parent=chest, Mass=.9f, Width=.16f, Swing=55f });
                parts.Add(new Segment { Bone=lower, End=hand, Parent=upper, Mass=.65f, Width=.14f, Swing=35f });
                if (legless) continue;
                upper=Side(bones,left,wraith?"leg1":writhan?"upperleg":"upleg");
                lower=Side(bones,left,wraith?"leg2":writhan?"lowerleg":"leg");
                var foot=Side(bones,left,"foot");
                upperLegs[side]=upper;
                if (!SameSkeleton(upper,hips,root) || !Descends(lower,upper) || !Descends(foot,lower))
                { reason="P8 leg chain missing side="+side+"; bones="+dump; return false; }
                parts.Add(new Segment { Bone=upper, End=lower, Parent=hips, Mass=1.5f, Width=.21f, Swing=40f });
                parts.Add(new Segment { Bone=lower, End=foot, Parent=upper, Mass=1f, Width=.16f, Swing=30f });
            }
            if (upperArms[0]==upperArms[1] || Descends(upperArms[0],upperArms[1]) || Descends(upperArms[1],upperArms[0])
                || !legless && (upperLegs[0]==upperLegs[1] || Descends(upperLegs[0],upperLegs[1])
                    || Descends(upperLegs[1],upperLegs[0])))
            { reason="P8 ambiguous paired limbs; bones="+dump; return false; }

            float extent=0f;
            float linkLimit=frost?10f:writhan?6f:3f;
            var bodySet=new HashSet<Transform>();
            foreach (var segment in parts)
            {
                if (!segment.Bone || !bodySet.Add(segment.Bone) || !UniformScale(segment.Bone))
                { reason="P8 invalid body scale or duplicate; bones="+dump; return false; }
                var delta=SegmentDelta(segment);
                var offset=segment.Bone.position-root.position;
                if (!TelekinesisThrowMath.Finite(delta) || !TelekinesisThrowMath.Finite(offset)
                    || delta.magnitude<.015f || delta.magnitude>linkLimit)
                { reason="P8 invalid length "+segment.Bone.name+"; metres="+delta.magnitude+"; bones="+dump; return false; }
                if (segment.Parent)
                {
                    var connection=segment.Bone.position-segment.Parent.position;
                    if (!TelekinesisThrowMath.Finite(connection) || connection.magnitude>linkLimit)
                    { reason="P8 joint attachment too distant "+segment.Bone.name+"; metres="+connection.magnitude; return false; }
                }
                extent=Mathf.Max(extent,offset.magnitude,(offset+delta).magnitude);
            }
            if (extent>(frost?24f:writhan?12f:8f))
            { reason="P8 extent too large="+extent; return false; }
            // Stable prefab preorder ensures parent transforms are rendered
            // before descendants on observers, independently of joint order.
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
                foreach (var segment in parts)
                    if (segment.Bone==node) { plan.Segments.Add(segment); break; }
            if (plan.Segments.Count!=parts.Count)
            { reason="P8 external physical bone"; return false; }
            plan.Extent=extent; plan.IsSpecialHumanoid=true; plan.IsSpectral=spectral;
            reason=null; return true;
        }

        private static Vector3 SegmentDelta(Segment segment)
        {
            if (segment.LocalSegment.HasValue) return segment.Bone.TransformVector(segment.LocalSegment.Value);
            if (segment.End) return segment.End.position - segment.Bone.position;
            if (segment.Parent)
            {
                var previous = segment.Bone.position - segment.Parent.position;
                return previous * (segment.Head ? .4f : .8f);
            }
            return segment.Bone.up * .15f;
        }
        private static int PhysicsLayer()
        {
            var native = ZNetScene.instance ? ZNetScene.instance.GetPrefab("Greydwarf_ragdoll") : null;
            var collider = native ? native.GetComponentInChildren<Collider>(true) : null;
            return collider ? collider.gameObject.layer : 0;
        }
        internal static bool TryBuild(Plan plan, Character target, Transform holder,
            out GameObject puppet, out Rigidbody[] limbs, out Rigidbody anchor, out string reason)
        {
            puppet = null; limbs = null; anchor = null; reason = "missing procedural plan";
            if (plan == null || !plan.Source || !target || !holder) return false;
            puppet = new GameObject("UtilitySorcery_Procedural_" + plan.Source.name);
            puppet.SetActive(false);
            puppet.transform.SetParent(holder, false);
            puppet.transform.SetPositionAndRotation(target.transform.position, target.transform.rotation);
            puppet.transform.localScale = plan.Source.transform.localScale;
            var map = new Dictionary<Transform, Transform> { [plan.Source.transform] = puppet.transform };
            foreach (var source in plan.Nodes)
            {
                if (!source || !map.TryGetValue(source.parent, out var parent))
                { reason = "source hierarchy changed"; return false; }
                var node = new GameObject(source.name);
                node.layer = source.gameObject.layer;
                node.transform.SetParent(parent, false);
                node.transform.localPosition = source.localPosition;
                node.transform.localRotation = source.localRotation;
                node.transform.localScale = source.localScale;
                map.Add(source, node.transform);
            }
            foreach (var source in plan.Skins)
            {
                var renderer = map[source.transform].gameObject.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = source.sharedMesh;
                renderer.sharedMaterials = source.sharedMaterials;
                var sourceBones = source.bones;
                var clonedBones = new Transform[sourceBones.Length];
                for (int i = 0; i < sourceBones.Length; i++) clonedBones[i] = map[sourceBones[i]];
                renderer.bones = clonedBones;
                renderer.rootBone = source.rootBone ? map[source.rootBone] : null;
                renderer.localBounds = source.localBounds;
                renderer.updateWhenOffscreen = true;
                renderer.enabled = true;
            }
            foreach (var source in plan.StaticMeshes)
            {
                var filter=source.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) { reason="missing static visual"; return false; }
                var destination=map[source.transform].gameObject;
                destination.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                CopyRenderSettings(source,destination.AddComponent<MeshRenderer>());
            }
            var bodies = new Dictionary<Transform, Rigidbody>();
            var ordered = new List<Rigidbody>();
            var layer = PhysicsLayer();
            foreach (var segment in plan.Segments)
            {
                var bone = map[segment.Bone];
                if (!UniformScale(bone)) { reason = "cloned bone scale invalid"; return false; }
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.isKinematic = true; body.useGravity = false;
                body.mass = plan.IsWinged && !segment.Core ? Mathf.Max(.25f, segment.Mass) : segment.Mass;
                bool stabilized = plan.IsWinged || plan.IsSerpentine || plan.IsSoftBody || plan.IsSpecialHumanoid || plan.IsP9;
                body.solverIterations = stabilized ? 24 : 12;
                body.solverVelocityIterations = stabilized ? 8 : 4;
                body.maxAngularVelocity = plan.IsSoftBody ? 8f : plan.IsSerpentine ? 6f : plan.IsGjall ? 5f : plan.IsWinged || plan.IsSpecialHumanoid ? 7f : 12f;
                if (stabilized) body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                bodies.Add(segment.Bone, body); ordered.Add(body);
                if (!anchor || body.mass > anchor.mass) anchor = body;

                // Child capsule aligned with the authored segment. It has no
                // independent rigidbody and therefore follows the bone.
                var colliderObject = new GameObject("UtilitySorcery_ProceduralCollider");
                colliderObject.layer = layer;
                colliderObject.transform.SetParent(bone, false);
                if (segment.Core)
                {
                    colliderObject.transform.localPosition = segment.CoreCenter;
                    var core = colliderObject.AddComponent<SphereCollider>();
                    core.radius = segment.CoreRadius / Mathf.Abs(bone.lossyScale.x);
                    body.centerOfMass = segment.CoreCenter;
                    continue;
                }
                var localDelta = segment.Bone.InverseTransformVector(SegmentDelta(segment));
                var length = localDelta.magnitude;
                if (!TelekinesisThrowMath.Finite(localDelta) || length < .00001f)
                { reason = "invalid local capsule"; return false; }
                // The broad Morgen torso and long limbs use smaller collision
                // envelopes than the humanoid defaults; oversized capsules
                // can hold the visible mesh above the actual ground.
                var radius = length * segment.Width * (plan.IsMorgen || plan.IsFrostTroll ? .60f : 1f);
                if (segment.Head)
                {
                    colliderObject.transform.localPosition = localDelta * .35f;
                    var sphere = colliderObject.AddComponent<SphereCollider>();
                    sphere.radius = length * (plan.IsFrostTroll ? .42f : .65f);
                }
                else
                {
                    colliderObject.transform.localPosition = localDelta * .5f;
                    colliderObject.transform.localRotation = Quaternion.FromToRotation(Vector3.up, localDelta.normalized);
                    var capsule = colliderObject.AddComponent<CapsuleCollider>();
                    capsule.direction = 1; capsule.radius = radius;
                    capsule.height = Mathf.Max(2 * radius, plan.IsMorgen || plan.IsArthropod || plan.IsSmallCreature || plan.IsSerpentine || plan.IsFrostTroll || plan.IsP9 ? length : length + radius);
                }
            }
            foreach (var segment in plan.Segments)
            {
                if (!segment.Parent) continue;
                var body = bodies[segment.Bone];
                var joint = body.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = bodies[segment.Parent];
                joint.anchor = Vector3.zero;
                joint.autoConfigureConnectedAnchor = false;
                joint.connectedAnchor = joint.connectedBody.transform.InverseTransformPoint(body.transform.position);
                var axis = segment.Bone.InverseTransformVector(SegmentDelta(segment)).normalized;
                var swing = Vector3.Cross(axis, Mathf.Abs(Vector3.Dot(axis, Vector3.up)) < .9f ? Vector3.up : Vector3.right).normalized;
                joint.axis = axis; joint.swingAxis = swing;
                joint.lowTwistLimit = new SoftJointLimit { limit = plan.IsSerpentine ? -12 : -25 };
                joint.highTwistLimit = new SoftJointLimit { limit = plan.IsSerpentine ? 12 : 25 };
                joint.swing1Limit = new SoftJointLimit { limit = segment.Swing };
                joint.swing2Limit = new SoftJointLimit { limit = Mathf.Min(35, segment.Swing) };
                joint.enableCollision = false; joint.enablePreprocessing = plan.IsWinged || plan.IsSerpentine || plan.IsSpecialHumanoid || plan.IsP9;
                if (plan.IsWinged || plan.IsSerpentine || plan.IsSpecialHumanoid || plan.IsP9)
                {
                    // Wings are light, short and especially sensitive to joint
                    // separation. Enforce attachment distances at the solver
                    // level instead of stretching skin transforms by hand.
                    joint.enableProjection = true;
                    joint.projectionDistance = plan.IsSerpentine || plan.IsSpecialHumanoid || plan.IsGjall ? .04f : .015f;
                    joint.projectionAngle = 10f;
                }
            }
            limbs = ordered.ToArray(); reason = null;
            return limbs.Length == plan.BodyCount && anchor;
        }

        private static Transform UniqueChild(Transform parent, string name)
        {
            if (!parent) return null;
            Transform result = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name != name) continue;
                if (result) return null;
                result = child;
            }
            return result;
        }
        // Copy only rotations within the same uniquely identified hierarchy.
        // Never set independent world-space coordinates or alter scale.
        internal static int CopyLivePose(Plan plan, Character target, Transform puppet,
            out Dictionary<Transform, Transform> liveByProxy, out int looseMeshes, out string visualReport)
        {
            looseMeshes = 0; visualReport = null;
            liveByProxy = new Dictionary<Transform, Transform> { [puppet] = target.transform };
            var live = new Dictionary<Transform, Transform> { [plan.Source.transform] = target.transform };
            var clones = new Dictionary<Transform, Transform> { [plan.Source.transform] = puppet };
            int positionSkipped = 0, poseMapped = 0;
            float maxPoseGap = 0f;
            float positionLimit = plan.IsSerpentine || plan.IsGjall ? Mathf.Max(4f, plan.Extent + 2f) : 4f;
            foreach (var node in plan.Nodes)
            {
                if (!live.TryGetValue(node.parent, out var liveParent)
                    || !clones.TryGetValue(node.parent, out var cloneParent)) continue;
                var from = UniqueChild(liveParent, node.name);
                var to = UniqueChild(cloneParent, node.name);
                if (!from || !to) continue;
                live[node] = from; clones[node] = to;
                if ((from.localScale - to.localScale).sqrMagnitude <= .0001f)
                {
                    to.localRotation = from.localRotation;
                    // Some nonstandard rigs animate translations of the root
                    // and limbs. Only copy them for Morgen, within this same
                    // parent hierarchy and a bounded world-space displacement.
                    if (plan.AnimatedPositions)
                    {
                        if (TelekinesisThrowMath.Finite(from.localPosition) && from.parent
                            && from.parent.TransformVector(from.localPosition - to.localPosition).sqrMagnitude <= positionLimit * positionLimit)
                            to.localPosition = from.localPosition;
                        else positionSkipped++;
                    }
                    liveByProxy[to] = from;
                    if (plan.IsSerpentine)
                    {
                        poseMapped++;
                        maxPoseGap = Mathf.Max(maxPoseGap, (to.position - from.position).magnitude);
                    }
                }
            }

            // Equipment is attached dynamically to the live creature, so it
            // isn't present in the cached source prefab. Copy render data only,
            // preserving the attachment's local transform chain. Never clone
            // item objects, components, colliders, scripts or network views.
            var visualMap = new Dictionary<Transform, Transform>();
            foreach (var entry in live)
                if (clones.TryGetValue(entry.Key, out var clone) && entry.Value && clone)
                    visualMap[entry.Value] = clone;
            var skeletonNodes = new HashSet<Transform>();
            foreach (var segment in plan.Segments)
                if (live.TryGetValue(segment.Bone, out var physical) && physical)
                    skeletonNodes.Add(physical);

            int copied = 0, budget = 256;
            bool golem = plan.Source.name == "StoneGolem";
            if (plan.AnimatedPositions)
            {
                // Initial pose changed after joint construction. Recalculate
                // connected anchors before enabling the physics simulation.
                foreach (var joint in puppet.GetComponentsInChildren<CharacterJoint>(true))
                    if (joint && joint.connectedBody)
                        joint.connectedAnchor = joint.connectedBody.transform.InverseTransformPoint(joint.transform.TransformPoint(joint.anchor));
            }
            if (plan.IsSerpentine)
                visualReport = "axial pose; mapped=" + poseMapped + "/" + plan.Nodes.Count
                    + "; rejectedTranslations=" + positionSkipped + "; maxInitialGap=" + maxPoseGap
                    + "; authoredExtent=" + plan.Extent;
            if (golem)
                return CopyGolemVisuals(plan, target, puppet, live, clones, visualMap, skeletonNodes,
                    ref budget, out looseMeshes, out visualReport);

            foreach (var renderer in target.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (copied >= 64 || budget <= 0) break;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                bool attached = OnSkeleton(renderer.transform, target.transform, skeletonNodes);
                if (!attached) continue;
                var destination = MapAttachment(renderer.transform, target.transform, visualMap, ref budget);
                if (!destination || destination.GetComponent<MeshRenderer>()) continue;
                var cloneFilter = destination.gameObject.AddComponent<MeshFilter>();
                cloneFilter.sharedMesh = filter.sharedMesh;
                var cloneRenderer = destination.gameObject.AddComponent<MeshRenderer>();
                CopyRenderSettings(renderer, cloneRenderer);
                copied++;

            }
            // Also support skinned equipment whose bones belong to the same
            // mapped skeleton (or a visual attachment beneath that skeleton).
            // Leave unrelated FX and unsupported external bones alone.
            foreach (var renderer in target.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (copied >= 64 || budget <= 0) break;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || !renderer.sharedMesh) continue;
                if (visualMap.TryGetValue(renderer.transform, out var existing)
                    && existing && existing.GetComponent<SkinnedMeshRenderer>())
                {
                    // Preserve live skin material variants on the base mesh.
                    var baseSkin = existing.GetComponent<SkinnedMeshRenderer>();
                    if (baseSkin.sharedMesh == renderer.sharedMesh)
                        CopyRenderSettings(renderer, baseSkin);
                    continue;
                }
                var sourceBones = renderer.bones;
                if (sourceBones == null || sourceBones.Length == 0) continue;
                bool compatible = true;
                foreach (var bone in sourceBones)
                    if (!bone || !visualMap.ContainsKey(bone) && !OnSkeleton(bone, target.transform, skeletonNodes))
                    { compatible = false; break; }
                if (!compatible || renderer.rootBone && !visualMap.ContainsKey(renderer.rootBone)
                    && !OnSkeleton(renderer.rootBone, target.transform, skeletonNodes)) continue;
                // The renderer itself must be on an existing branch or under
                // a physical bone. Do not copy root-level unrelated effects.
                if (!visualMap.ContainsKey(renderer.transform)
                    && !OnSkeleton(renderer.transform, target.transform, skeletonNodes)) continue;
                var destination = MapAttachment(renderer.transform, target.transform, visualMap, ref budget);
                if (!destination || destination.GetComponent<SkinnedMeshRenderer>()) continue;
                var mappedBones = new Transform[sourceBones.Length];
                for (int i = 0; i < sourceBones.Length; i++)
                {
                    mappedBones[i] = MapAttachment(sourceBones[i], target.transform, visualMap, ref budget);
                    if (!mappedBones[i]) { compatible = false; break; }
                }
                var rootBone = renderer.rootBone ? MapAttachment(renderer.rootBone, target.transform, visualMap, ref budget) : null;
                if (!compatible || renderer.rootBone && !rootBone) continue;
                var clone = destination.gameObject.AddComponent<SkinnedMeshRenderer>();
                clone.sharedMesh = renderer.sharedMesh;
                clone.bones = mappedBones; clone.rootBone = rootBone;
                clone.localBounds = renderer.localBounds;
                clone.updateWhenOffscreen = true;
                CopyRenderSettings(renderer, clone);
                copied++;
            }
            return copied;
        }

        // Golems select their arm variants at runtime. The prefab's initially
        // enabled skins are not the complete visual inventory. Rebuild only
        // the currently active renderers, including alternate skinned arms.
        private static int CopyGolemVisuals(Plan plan, Character target, Transform puppet,
            Dictionary<Transform, Transform> live, Dictionary<Transform, Transform> clones,
            Dictionary<Transform, Transform> visualMap, HashSet<Transform> skeletonNodes,
            ref int budget, out int looseMeshes, out string report)
        {
            looseMeshes = 0; int copied = 0; int skipped = 0;
            var details = new List<string>();
            foreach (var skin in puppet.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin) skin.enabled = false;
            foreach (var renderer in target.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var skin = renderer as SkinnedMeshRenderer;
                var rigid = renderer as MeshRenderer;
                if (!skin && !rigid) continue;
                bool success = false;
                string outcome = "unsupported";
                if (copied < 64 && budget > 0)
                {
                    if (skin && skin.sharedMesh && skin.bones != null && skin.bones.Length > 0)
                    {
                        var sourceBones = skin.bones;
                        var mappedBones = new Transform[sourceBones.Length];
                        bool valid = sourceBones.Length <= 256;
                        for (int i = 0; valid && i < sourceBones.Length; i++)
                        {
                            mappedBones[i] = MapAttachment(sourceBones[i], target.transform, visualMap, ref budget);
                            valid = mappedBones[i] != null;
                        }
                        var rootBone = skin.rootBone ? MapAttachment(skin.rootBone, target.transform, visualMap, ref budget) : null;
                        if (skin.rootBone && !rootBone) valid = false;
                        var dest = valid ? MapAttachment(skin.transform, target.transform, visualMap, ref budget) : null;
                        if (dest)
                        {
                            var copy = dest.GetComponent<SkinnedMeshRenderer>();
                            if (!copy) copy = dest.gameObject.AddComponent<SkinnedMeshRenderer>();
                            copy.sharedMesh = skin.sharedMesh;
                            copy.bones = mappedBones; copy.rootBone = rootBone;
                            copy.localBounds = skin.localBounds;
                            copy.updateWhenOffscreen = true;
                            CopyRenderSettings(skin, copy);
                            for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                                copy.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                            success = true; outcome = "skin:" + sourceBones.Length;
                        }
                        else outcome = "unmapped skin bones";
                    }
                    else
                    {
                        var filter = rigid ? rigid.GetComponent<MeshFilter>() : null;
                        var mesh = skin ? skin.sharedMesh : filter ? filter.sharedMesh : null;
                        if (mesh)
                        {
                            bool attached = OnSkeleton(renderer.transform, target.transform, skeletonNodes);
                            var dest = attached ? MapAttachment(renderer.transform, target.transform, visualMap, ref budget)
                                : AttachLooseMesh(renderer, plan, live, clones, ref budget);
                            if (dest)
                            {
                                var copyFilter = dest.GetComponent<MeshFilter>();
                                if (!copyFilter) copyFilter = dest.gameObject.AddComponent<MeshFilter>();
                                copyFilter.sharedMesh = mesh;
                                var copy = dest.GetComponent<MeshRenderer>();
                                if (!copy) copy = dest.gameObject.AddComponent<MeshRenderer>();
                                CopyRenderSettings(renderer, copy);
                                success = true; outcome = attached ? "rigid" : "loose";
                                if (!attached) looseMeshes++;
                            }
                            else outcome = "unmapped rigid mesh";
                        }
                        else outcome = "missing mesh";
                    }
                }
                else outcome = "visual budget";
                if (success) copied++; else skipped++;
                if (details.Count < 64)
                    details.Add(renderer.name + "[" + renderer.GetType().Name + "]=" + outcome);
            }
            report = "active geometry=" + (copied + skipped) + "; copied=" + copied + "; skipped=" + skipped
                + "; " + string.Join(", ", details);
            // Do not hide a golem if no geometry could be copied.
            if (copied == 0) throw new InvalidOperationException("golem visual inventory empty: " + report);
            return copied;
        }

        // Some golem variants have rigid pieces under Visual rather than
        // parented to the animated bones. Attach each visible mesh to the
        // nearest physical segment, preserving its actual current offset.
        // Never modify the skin hierarchy or create extra physics bodies.
        private static Transform AttachLooseMesh(Renderer renderer, Plan plan,
            Dictionary<Transform, Transform> live, Dictionary<Transform, Transform> clones, ref int budget)
        {
            if (budget <= 0 || !renderer) return null;
            Transform nearest = null, nearestProxy = null;
            float best = float.PositiveInfinity;
            var center = renderer.bounds.center;
            if (!TelekinesisThrowMath.Finite(center)) return null;
            foreach (var segment in plan.Segments)
            {
                if (!live.TryGetValue(segment.Bone, out var from) || !from
                    || !clones.TryGetValue(segment.Bone, out var to) || !to) continue;
                var a = from.position;
                var end = segment.End && live.TryGetValue(segment.End, out var mappedEnd) && mappedEnd
                    ? mappedEnd.position : a;
                var line = end - a;
                float length = line.sqrMagnitude;
                float u = length > .0001f ? Mathf.Clamp01(Vector3.Dot(center - a, line) / length) : 0f;
                float distance = (center - (a + line * u)).sqrMagnitude;
                if (!TelekinesisBalance.Finite(distance) || distance >= best) continue;
                best = distance; nearest = from; nearestProxy = to;
            }
            if (!nearest || !nearestProxy || best > plan.Extent * plan.Extent) return null;
            var scale = nearest.lossyScale;
            if (!UniformScale(nearest) || !TelekinesisThrowMath.Finite(renderer.transform.lossyScale)) return null;
            var copy = new GameObject(renderer.name + "_LooseVisual");
            copy.layer = renderer.gameObject.layer;
            copy.transform.SetParent(nearestProxy, false);
            copy.transform.localPosition = nearest.InverseTransformPoint(renderer.transform.position);
            copy.transform.localRotation = Quaternion.Inverse(nearest.rotation) * renderer.transform.rotation;
            var worldScale = renderer.transform.lossyScale;
            copy.transform.localScale = new Vector3(worldScale.x / scale.x, worldScale.y / scale.y, worldScale.z / scale.z);
            budget--;
            return copy.transform;
        }

        private static bool OnSkeleton(Transform node, Transform root, HashSet<Transform> skeleton)
        {
            for (var current = node; current && current != root; current = current.parent)
                if (skeleton.Contains(current)) return true;
            return false;
        }

        // Recreate only missing transforms; paths are keyed by actual source
        // transform identity, so repeated item/attachment names stay distinct.
        private static Transform MapAttachment(Transform node, Transform root,
            Dictionary<Transform, Transform> map, ref int budget)
        {
            if (!node) return null;
            if (map.TryGetValue(node, out var existing)) return existing;
            if (node == root || !node.IsChildOf(root) || budget <= 0) return null;
            var parent = MapAttachment(node.parent, root, map, ref budget);
            if (!parent || budget <= 0) return null;
            var copy = new GameObject(node.name);
            copy.layer = node.gameObject.layer;
            copy.transform.SetParent(parent, false);
            copy.transform.localPosition = node.localPosition;
            copy.transform.localRotation = node.localRotation;
            copy.transform.localScale = node.localScale;
            map.Add(node, copy.transform);
            budget--;
            return copy.transform;
        }

        private static void CopyRenderSettings(Renderer source, Renderer destination)
        {
            destination.sharedMaterials = source.sharedMaterials;
            destination.shadowCastingMode = source.shadowCastingMode;
            destination.receiveShadows = source.receiveShadows;
            var properties = new MaterialPropertyBlock();
            source.GetPropertyBlock(properties);
            destination.SetPropertyBlock(properties);
            destination.enabled = true;
        }
    }
}
