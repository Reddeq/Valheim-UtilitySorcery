using System.Collections.Generic;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    // Created only from an authenticated, live bear's replicated ring. The owning Player
    // calculates movement, as in vanilla; other clients render the same target's foot VFX.
    internal sealed class TelekineticBindings : MonoBehaviour
    {
        private static readonly HashSet<TelekineticBindings> Instances = new HashSet<TelekineticBindings>();
        private static readonly Dictionary<SEMan, TelekineticBindings> Movement = new Dictionary<SEMan, TelekineticBindings>();
        private readonly TelekineticBindingsState state = new TelekineticBindingsState();
        private readonly Dictionary<BindingId, RunicBearCombat> sources = new Dictionary<BindingId, RunicBearCombat>();
        private readonly List<BindingId> remove = new List<BindingId>();
        private Player player;
        private ZNetView view;
        private SEMan seman;
        private ParticleSystem particles;
        private Light glow;
        private float nextParticles, lastEmission;
        private bool stopped;

        private void Awake()
        {
            player = GetComponent<Player>(); view = GetComponent<ZNetView>();
            if (!player || !view || !view.IsValid()) { stopped = true; return; }
            seman = player.GetSEMan(); Movement[seman] = this; Instances.Add(this);
            player.m_onDeath += Clear;
        }
        internal static void Apply(RunicBearCombat source, ZDOID bearId, StoneRingState ring)
        {
            var content = RunicBearContent.Current;
            if (content == null || !content.Config.SlowEnabled.Value || ring.SlowPercent <= 0
                || !source.BindingActive(ring.Id, ring.Owner)) { Release(source); return; }
            var obj = ZNetScene.instance ? ZNetScene.instance.FindInstance(ring.Target) : null;
            var target = obj ? obj.GetComponent<Player>() : null;
            var targetView = target ? target.GetComponent<ZNetView>() : null;
            if (!target || !target.isActiveAndEnabled || target.IsDead() || !targetView || !targetView.IsValid()) return;
            var binding = target.GetComponent<TelekineticBindings>();
            if (!binding || binding.stopped) binding = target.gameObject.AddComponent<TelekineticBindings>();
            if (binding.stopped) return;
            var id = new BindingId(bearId, ring.Id);
            if (binding.state.Set(id, ring.SlowPercent, TelekineticBindingsState.Deadline(ring), ring.SlowVfx, RunicBearCombat.Now))
                binding.sources[id] = source;
            else { binding.sources.Remove(id); binding.state.Remove(id); }
        }
        internal static void Release(RunicBearCombat source)
        {
            foreach (var binding in Instances)
            {
                binding.remove.Clear();
                foreach (var pair in binding.sources) if (pair.Value == source) binding.remove.Add(pair.Key);
                foreach (var id in binding.remove) { binding.sources.Remove(id); binding.state.Remove(id); }
            }
        }
        private void Prune()
        {
            remove.Clear(); var now = RunicBearCombat.Now;
            foreach (var pair in sources)
                if (!state.Contains(pair.Key, now) || !pair.Value || !pair.Value.BindingActive(pair.Key.Cast)) remove.Add(pair.Key);
            foreach (var id in remove) { sources.Remove(id); state.Remove(id); }
        }
        internal static float WalkingFactor(SEMan seman)
        {
            if (!Movement.TryGetValue(seman, out var binding) || !binding || binding.stopped || !binding.player
                || !binding.view || !binding.view.IsValid() || !binding.view.IsOwner() || binding.player.IsDead()
                || binding.player.InDodge() || binding.player.IsTeleporting() || RunicBearContent.Current?.Config.SlowEnabled.Value != true) return 1;
            binding.Prune(); return binding.state.Factor(RunicBearCombat.Now);
        }
        private void Update()
        {
            if (stopped) return;
            var content = RunicBearContent.Current;
            if (content == null || !player || !view || !view.IsValid()) { Shutdown(); return; }
            if (player.IsDead() || !content.Config.SlowEnabled.Value) Clear();
            Prune();
            var show = !player.IsDead() && content.Config.SlowVFXEnabled.Value && state.HasVfx(RunicBearCombat.Now);
            if (show && content.Particles != null)
            {
                if (!particles) particles = content.Particles.Create(transform, "TelekineticBindings");
                if (!glow)
                {
                    var obj = new GameObject("TelekineticBindingsGlow"); obj.transform.SetParent(transform, false);
                    glow = obj.AddComponent<Light>(); glow.type = LightType.Point; glow.color = content.Palette.Primary;
                    glow.range = 1.2f; glow.shadows = LightShadows.None; glow.intensity = 0;
                }
                if (Time.time >= nextParticles)
                {
                    nextParticles = Time.time + 0.08f; lastEmission = Time.time;
                    for (var side = -1; side <= 1; side += 2)
                    for (var i = 0; i < 2; i++)
                        SorceryParticles.Emit(particles, transform.position + transform.right * (side * 0.13f) + Vector3.up * 0.08f + Random.insideUnitSphere * 0.08f,
                            Vector3.up * Random.Range(0.15f, 0.3f), content.Palette.Primary, 0.4f, 0.055f);
                }
            }
            if (glow)
            {
                glow.transform.position = transform.position + Vector3.up * 0.22f;
                glow.intensity = Mathf.MoveTowards(glow.intensity, show ? 0.3f : 0, Time.deltaTime * 2);
                if (!show && glow.intensity == 0) { Destroy(glow.gameObject); glow = null; }
            }
            if (!show && particles && Time.time - lastEmission > 0.5f) { content.Particles?.Release(particles); particles = null; }
        }
        private void Clear() { state.Clear(); sources.Clear(); }
        private void Shutdown()
        {
            if (stopped) return;
            stopped = true; Clear(); Instances.Remove(this);
            if (seman != null && Movement.TryGetValue(seman, out var current) && current == this) Movement.Remove(seman);
            if (player) player.m_onDeath -= Clear;
            if (particles) RunicBearContent.Current?.Particles?.Release(particles); particles = null;
            if (glow) Destroy(glow.gameObject); glow = null;
        }
        internal static void ShutdownAll()
        { foreach (var binding in new List<TelekineticBindings>(Instances)) if (binding) { binding.Shutdown(); Destroy(binding); } }
        private void OnDisable() { Shutdown(); Destroy(this); }
        private void OnDestroy() => Shutdown();
    }
}
