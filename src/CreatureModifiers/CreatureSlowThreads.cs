using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // Cosmetic telekinetic roots rise from nearby terrain and curve upward
    // around the slowed character. They follow the victim without pinning it
    // to the world, and use the same material/colors as Telekinesis.
    internal sealed class CreatureSlowThreads : MonoBehaviour
    {
        private const int Points = CreatureSlowThreadGeometry.Points;
        private const int Paths = CreatureSlowThreadGeometry.PathCount;
        private const int Trunks = CreatureSlowThreadGeometry.Trunks;
        private readonly LineRenderer[] lines = new LineRenderer[Paths * 2];
        private readonly Vector3[] curve = new Vector3[Points];
        private readonly float[] ground = new float[Trunks];
        private readonly float[] targetGround = new float[Trunks];
        private static readonly int GroundMask = LayerMask.GetMask("terrain", "static_solid", "piece", "Default", "vehicle");
        private Player player;
        private Transform hips;
        private GameObject root;
        private Color primary, highlight;
        private Vector3 rootForward, rootRight;
        private float started, nextGround;
        private bool sampled;
        internal long Until;

        internal void Initialize(Player target, Material material, AbilityEffectDefinition palette)
        {
            player = target; primary = palette.Primary; highlight = Color.Lerp(Color.white, primary, .42f);
            started = Time.time;
            // Keep the ground pattern in its initial world orientation; merely
            // turning the character cannot spin the roots across the floor.
            rootForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (rootForward.sqrMagnitude < .01f) rootForward = Vector3.forward;
            rootRight = Vector3.Cross(Vector3.up, rootForward);
            var animator = player.GetComponentInChildren<Animator>();
            if (animator && animator.isHuman) hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (!hips)
                foreach (var bone in player.GetComponentsInChildren<Transform>())
                {
                    string name = bone.name.ToLowerInvariant();
                    if (name.EndsWith("hips") || name.EndsWith("pelvis")) { hips = bone; break; }
                }

            root = new GameObject("TelekineticSlowingRoots");
            root.layer = player.gameObject.layer;
            root.transform.SetParent(transform, false);
            for (int i = 0; i < lines.Length; i++)
            {
                var obj = new GameObject("BindingRoot" + i); obj.layer = root.layer; obj.transform.SetParent(root.transform, false);
                var line = obj.AddComponent<LineRenderer>(); lines[i] = line;
                line.sharedMaterial = material; line.useWorldSpace = true; line.positionCount = Points;
                line.alignment = LineAlignment.View; line.textureMode = LineTextureMode.Stretch;
                line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off; line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                line.numCapVertices = 2; line.enabled = false; line.sortingOrder = 6 + i % 2;
                bool branch = i / 2 >= Trunks;
                // Thick at emerging base, uneven taper and fine luminous tips.
                line.widthCurve = new AnimationCurve(new Keyframe(0f, branch ? .65f : 1.15f),
                    new Keyframe(.18f, branch ? 1f : .89f), new Keyframe(.40f, .65f),
                    new Keyframe(.59f, .73f), new Keyframe(.8f, .33f), new Keyframe(1f, .025f));
            }
        }

        private void SampleGround(Vector3 waist, Vector3 right, Vector3 forward)
        {
            if (sampled && Time.time < nextGround) return;
            nextGround = Time.time + .10f;
            float feet = transform.position.y;
            for (int trunk = 0; trunk < Trunks; trunk++)
            {
                var local = CreatureSlowThreadGeometry.GroundOffset(trunk);
                var point = waist + right * local.x + forward * local.z;
                point.y = feet + .72f;
                float height = feet;
                if (Physics.Raycast(point, Vector3.down, out var hit, 2.35f, GroundMask, QueryTriggerInteraction.Ignore))
                    height = hit.point.y;
                // Avoid stretching to distant lower floors if the player jumps.
                targetGround[trunk] = Mathf.Clamp(height - .045f, waist.y - 1.65f, waist.y - .30f);
                if (!sampled) ground[trunk] = targetGround[trunk];
            }
            sampled = true;
        }

        private void LateUpdate()
        {
            long now = CreatureSlowBindingsService.Now;
            if (!root || !player || player.IsDead() || player.IsTeleporting() || now <= 0 || now >= Until)
            { if (root) root.SetActive(false); enabled = false; return; }
            float elapsed = Time.time - started;
            float remaining = (Until - now) / (float)System.TimeSpan.TicksPerSecond;
            float fade = Mathf.Clamp01(elapsed / .10f) * Mathf.Clamp01(remaining / .25f);
            float growth = CreatureSlowThreadGeometry.Growth(elapsed);
            var waist = hips ? hips.position + Vector3.up * .055f : transform.position + Vector3.up * .98f;
            var forward = rootForward;
            var right = rootRight;
            SampleGround(waist, right, forward);
            for (int trunk = 0; trunk < Trunks; trunk++)
                ground[trunk] = Mathf.MoveTowards(ground[trunk], targetGround[trunk], 12f * Time.deltaTime);

            for (int path = 0; path < Paths; path++)
            {
                int trunk = path % Trunks;
                bool branch = path >= Trunks;
                float span = branch ? CreatureSlowThreadGeometry.BranchGrowth(trunk, growth) : growth;
                int index = path * 2;
                if (span < .001f || fade <= 0f) { lines[index].enabled = lines[index + 1].enabled = false; continue; }
                var start = CreatureSlowThreadGeometry.GroundOffset(trunk);
                start.y = ground[trunk] - waist.y;
                for (int point = 0; point < Points; point++)
                {
                    float t = span * point / (Points - 1f);
                    var local = CreatureSlowThreadGeometry.Point(start, path, t, elapsed);
                    curve[point] = waist + right * local.x + Vector3.up * local.y + forward * local.z;
                }
                float width = CreatureSlowThreadGeometry.Width(path);
                float pulse = .89f + .11f * Mathf.Sin(elapsed * 4f - path * 1.7f);
                float alpha = fade * pulse * (branch ? .85f : 1f);
                Draw(lines[index], primary, width * 2.65f, .30f * alpha);
                Draw(lines[index + 1], highlight, width, .92f * alpha);
            }
        }

        private void Draw(LineRenderer line, Color color, float width, float alpha)
        {
            color.a = alpha; line.startColor = color; line.endColor = color;
            line.widthMultiplier = width; line.SetPositions(curve); line.enabled = true;
        }
        private void OnDisable() { if (root) root.SetActive(false); }
        private void OnDestroy() { if (root) Destroy(root); }
    }
}
