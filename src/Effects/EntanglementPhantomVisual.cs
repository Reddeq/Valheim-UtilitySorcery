using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Effects
{
    // Private animated visual actor. Build transforms and renderers explicitly:
    // never Instantiate a Player, a weapon prefab, VisEquipment or any behaviour.
    // The animation driver must provide the exact native clip, attachment model
    // and hand anchor; this class does not choose attacks or apply damage.
    internal sealed class EntanglementPhantomVisual : IDisposable
    {
        private const int MaxTransforms = 2048;
        private const int MaxRenderers = 256;
        private readonly Dictionary<Transform, Transform> map = new Dictionary<Transform, Transform>();
        private readonly List<Renderer> renderers = new List<Renderer>();
        private GameObject root;
        private Transform ownerRoot;
        private Material tint;
        private PlayableGraph graph;
        private AnimationClipPlayable playback;
        private bool disposed;
        private float duration;
        private static readonly FieldInfo[] WeaponSlots = Array.ConvertAll(new[]
        {
            "m_rightItemInstance", "m_leftItemInstance", "m_rightBackItemInstance", "m_leftBackItemInstance"
        }, name => typeof(VisEquipment).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));

        internal bool Alive => !disposed && root && graph.IsValid();
        internal float Duration => duration;
        internal Transform Geometry => Alive ? root.transform : null;
        internal Transform Bone(Transform source) => Alive && source && map.TryGetValue(source, out var bone) ? bone : null;

        internal static EntanglementPhantomVisual Create(Player player, Animator sourceAnimator,
            Transform handAnchor, Transform weaponModel, AnimationClip clip)
        {
            if (ShiftVfxSystem.Headless || !player || !sourceAnimator || !handAnchor || !weaponModel || !clip
                || !sourceAnimator.transform.IsChildOf(player.transform)
                || !handAnchor.IsChildOf(player.transform) || clip.length <= 0f
                || float.IsNaN(clip.length) || float.IsInfinity(clip.length)
                || clip.legacy)
            {
                AbilityEffectEvents.Log?.LogWarning("[Entanglement] Phantom inputs invalid: headless=" + ShiftVfxSystem.Headless
                    + "; animator=" + (sourceAnimator ? sourceAnimator.name : "(missing)")
                    + "; hand=" + (handAnchor ? handAnchor.name : "(missing)")
                    + "; model=" + (weaponModel ? weaponModel.name : "(missing)"));
                return null;
            }
            var instance = new EntanglementPhantomVisual();
            try
            {
                if (!instance.Build(player, sourceAnimator, handAnchor, weaponModel, clip))
                { instance.Dispose(); return null; }
                return instance;
            }
            catch (Exception error)
            {
                instance.Dispose();
                AbilityEffectEvents.Log?.LogWarning("[Entanglement] Isolated animation unavailable: " + error);
                return null;
            }
        }

        private bool Build(Player player, Animator sourceAnimator, Transform handAnchor, Transform weaponModel, AnimationClip clip)
        {
            var gear = player.GetComponentInChildren<VisEquipment>(true);
            var body = gear ? gear.m_bodyModel : null;
            var shader = SurfaceGlowSystem.Current?.RimShader;
            if (!body || !shader || WeaponSlots[0] == null)
            {
                AbilityEffectEvents.Log?.LogWarning("[Entanglement] Phantom body/shader/weapon slot unavailable.");
                return false;
            }
            // Generic transform-based animation can work without a humanoid
            // Avatar; preserve the source avatar when one actually exists.
            if (sourceAnimator.avatar && !sourceAnimator.avatar.isValid)
            {
                AbilityEffectEvents.Log?.LogWarning("[Entanglement] Source avatar invalid.");
                return false;
            }

            ownerRoot = player.transform;
            root = new GameObject("Entanglement private animated silhouette");
            root.SetActive(false);
            root.transform.SetPositionAndRotation(ownerRoot.position, ownerRoot.rotation);
            root.transform.localScale = ownerRoot.lossyScale;
            map.Add(ownerRoot, root.transform);
            tint = new Material(shader) { color = new Color(.65f, .85f, 1f), name = "Entanglement spectral tint" };
            tint.SetFloat("_Opacity", .42f);
            tint.SetFloat("_Intensity", 1f);
            tint.SetFloat("_Pulse", 0f);

            // Include the complete animation transform hierarchy, but none of
            // its components. Only selected renderers are reconstructed below.
            var animationRoot = Map(sourceAnimator.transform);
            CopyHierarchy(sourceAnimator.transform);
            var excluded = new List<Transform>();
            foreach (var slot in WeaponSlots)
                if (slot?.GetValue(gear) is GameObject item && item) excluded.Add(item.transform);
            var sources = new List<Renderer>();
            PlayerVisualCollector.Collect(player, gear, body, sources);
            if (sources.Count == 0 || sources.Count > MaxRenderers || !sources.Contains(body))
            {
                AbilityEffectEvents.Log?.LogWarning("[Entanglement] Phantom body missing from renderer collection; count=" + sources.Count);
                return false;
            }
            foreach (var source in sources)
            {
                bool weapon = false;
                foreach (var ancestor in excluded)
                    if (source.transform == ancestor || source.transform.IsChildOf(ancestor)) { weapon = true; break; }
                if (!weapon && !CopyActorRenderer(source) && source == body) return false;
            }
            if (renderers.Count == 0 || !CopyWeapon(weaponModel, Map(handAnchor)))
            {
                AbilityEffectEvents.Log?.LogWarning("[Entanglement] Phantom body/weapon mesh copy failed; renderer count=" + renderers.Count);
                return false;
            }

            // Play a single verified vanilla clip, not the native controller:
            // StateMachineBehaviours and gameplay AnimationEvents cannot execute.
            var animator = animationRoot.gameObject.AddComponent<Animator>();
            animator.avatar = sourceAnimator.avatar;
            animator.applyRootMotion = false;
            animator.fireEvents = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Entanglement isolated clip");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            playback = AnimationClipPlayable.Create(graph, clip);
            playback.SetApplyFootIK(false);
            playback.SetApplyPlayableIK(false);
            playback.SetSpeed(0);
            var output = AnimationPlayableOutput.Create(graph, "Entanglement visual output", animator);
            output.SetSourcePlayable(playback);
            duration = clip.length;
            root.SetActive(true);
            graph.Play();
            return Sample(0f);
        }

        private Transform Map(Transform source)
        {
            if (!source || (source != ownerRoot && !source.IsChildOf(ownerRoot)))
                throw new InvalidOperationException("Phantom bone outside the owner hierarchy.");
            if (map.TryGetValue(source, out var existing)) return existing;
            if (map.Count >= MaxTransforms) throw new InvalidOperationException("Phantom rig exceeded transform limit.");
            var target = new GameObject(source.name).transform;
            target.SetParent(Map(source.parent), false);
            CopyLocal(source, target);
            map.Add(source, target);
            return target;
        }

        private void CopyHierarchy(Transform source)
        {
            foreach (Transform child in source)
            {
                // A networked object or character nested in the visual tree
                // is never part of the private animation skeleton.
                if (child.GetComponent<ZNetView>() || child.GetComponent<Character>()
                    || child.GetComponent<ItemDrop>()) continue;
                Map(child);
                CopyHierarchy(child);
            }
        }

        private static void CopyLocal(Transform source, Transform target)
        {
            target.localPosition = source.localPosition;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;
        }

        private void Configure(Renderer renderer, Mesh mesh, int layer)
        {
            if (renderers.Count >= MaxRenderers) throw new InvalidOperationException("Phantom renderer limit.");
            renderer.gameObject.layer = layer;
            var materials = new Material[mesh.subMeshCount];
            for (var i = 0; i < materials.Length; i++) materials[i] = tint;
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            renderers.Add(renderer);
        }

        private bool CopyActorRenderer(Renderer source)
        {
            var mesh = PlayerVisualCollector.SourceMesh(source);
            if (!mesh || mesh.subMeshCount == 0) return false;
            var parent = Map(source.transform);
            // Put each mesh in an identity child: a rig transform may have
            // more than one renderer, and must remain an animation target.
            var target = new GameObject("Spectral renderer");
            target.transform.SetParent(parent, false);
            if (source is SkinnedMeshRenderer skin)
            {
                var bones = skin.bones;
                var mapped = new Transform[bones.Length];
                for (int i = 0; i < bones.Length; i++) mapped[i] = bones[i] ? Map(bones[i]) : null;
                var copy = target.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = mesh;
                copy.bones = mapped;
                copy.rootBone = skin.rootBone ? Map(skin.rootBone) : null;
                copy.localBounds = skin.localBounds;
                copy.updateWhenOffscreen = true;
                Configure(copy, mesh, source.gameObject.layer);
            }
            else
            {
                target.AddComponent<MeshFilter>().sharedMesh = mesh;
                Configure(target.AddComponent<MeshRenderer>(), mesh, source.gameObject.layer);
            }
            return true;
        }

        private bool CopyWeapon(Transform sourceRoot, Transform hand)
        {
            var attachment = new GameObject("Entanglement inactive weapon").transform;
            attachment.SetParent(hand, false);
            // The caller supplies the native attach MODEL, not an ItemDrop root.
            // Its root goes at the hand; preserve nested mesh local transforms.
            var count = 0;
            foreach (var source in sourceRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!source || !source.enabled) continue;
                var mesh = PlayerVisualCollector.SourceMesh(source);
                if (!mesh || mesh.subMeshCount == 0) continue;
                var path = new Stack<Transform>();
                var node = source.transform;
                bool active = true;
                while (node != sourceRoot)
                {
                    if (!node || !node.gameObject.activeSelf) { active = false; break; }
                    path.Push(node); node = node.parent;
                }
                if (!active) continue;
                var parent = attachment;
                foreach (var segment in path)
                {
                    var child = new GameObject(segment.name).transform;
                    child.SetParent(parent, false);
                    CopyLocal(segment, child);
                    parent = child;
                }
                var target = new GameObject("Spectral weapon mesh");
                target.transform.SetParent(parent, false);
                target.AddComponent<MeshFilter>().sharedMesh = mesh;
                Configure(target.AddComponent<MeshRenderer>(), mesh, source.gameObject.layer);
                count++;
            }
            return count > 0;
        }

        internal bool Sample(float seconds)
        {
            if (!Alive || float.IsNaN(seconds) || float.IsInfinity(seconds)) return false;
            playback.SetTime(Math.Max(0f, Math.Min(duration, seconds)));
            graph.Evaluate(0);
            return true;
        }

        // Movement is visual only, supplied by the combat operation. Never
        // change the player's position, rotation or animator state.
        internal void Place(Vector3 position, Quaternion rotation, float merge)
        {
            if (!Alive) return;
            root.transform.SetPositionAndRotation(position, rotation);
            tint.SetFloat("_Opacity", .42f * (1f - Mathf.Clamp01(merge)));
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (graph.IsValid()) graph.Destroy();
            if (root) { root.SetActive(false); Object.Destroy(root); }
            if (tint) Object.Destroy(tint);
            root = null; tint = null; map.Clear(); renderers.Clear();
        }
    }
}
