using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Continuous spectral motion trail for the offensive-shift attack follow. While the
    // player is pulled through the swing it drops repeated frozen departure echoes (the
    // same ghost as an ordinary Shift, baked body + gear) at the player's pose, each fading
    // on its own short timer. Echoes are only spawned while the player actually moves, so a
    // stationary player never stacks opacity into a solid highlight. Local-only, no
    // colliders, no ZNetView; the follow controller owns Begin/End/Dispose.
    internal sealed class SpectralShiftTrail : MonoBehaviour
    {
        private const float SpawnInterval = 0.07f;
        private const float Lifetime = 0.32f;
        private const float MinStep = 0.12f;
        private const float PeakOpacity = 0.22f;
        private const int MaxEchoes = 6;
        private Color tint = new Color(.76f, .80f, .96f);
        private float spawnInterval = SpawnInterval;

        private sealed class Echo
        {
            internal GameObject root;
            internal Material material;
            internal List<Mesh> baked;
            internal float born;
        }

        private readonly List<Echo> echoes = new List<Echo>();
        private Player player;
        private bool active;
        private float nextSpawn;
        private Vector3 lastPosition;

        internal static SpectralShiftTrail Create()
            => new GameObject("Shift spectral trail").AddComponent<SpectralShiftTrail>();

        internal static SpectralShiftTrail Create(Color tint, float interval)
        {
            var trail = Create();
            trail.tint = tint;
            trail.spawnInterval = interval;
            return trail;
        }

        internal void Begin(Player owner)
        {
            player = owner;
            active = true;
            nextSpawn = 0f;
            lastPosition = owner ? owner.transform.position : Vector3.zero;
        }

        // Stop spawning; existing echoes keep fading out on their own timers.
        internal void End()
        {
            active = false;
            player = null;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            for (int i = echoes.Count - 1; i >= 0; --i)
            {
                var echo = echoes[i];
                float age = now - echo.born;
                if (age >= Lifetime || !echo.root) { ReleaseEcho(echo); echoes.RemoveAt(i); continue; }
                if (echo.material) echo.material.SetFloat("_Opacity", PeakOpacity * Mathf.Clamp01(1f - age / Lifetime));
            }
            if (!active || !player || now < nextSpawn) return;
            nextSpawn = now + spawnInterval;
            var position = player.transform.position;
            if ((position - lastPosition).sqrMagnitude < MinStep * MinStep) return;
            lastPosition = position;
            SpawnEcho(position);
        }

        private void SpawnEcho(Vector3 position)
        {
            var shader = SurfaceGlowSystem.Current?.RimShader;
            if (!shader) return;
            var material = new Material(shader) { color = tint };
            material.SetFloat("_Intensity", 1f);
            material.SetFloat("_Pulse", 0f);
            material.SetFloat("_Opacity", PeakOpacity);
            var baked = new List<Mesh>();
            var root = SpectralShiftVfx.BakeDepartureEcho(player, position, material, baked);
            if (!root)
            {
                Destroy(material);
                foreach (var mesh in baked) if (mesh) Destroy(mesh);
                return;
            }
            echoes.Add(new Echo { root = root, material = material, baked = baked, born = Time.unscaledTime });
            while (echoes.Count > MaxEchoes) { ReleaseEcho(echoes[0]); echoes.RemoveAt(0); }
        }

        private static void ReleaseEcho(Echo echo)
        {
            if (echo.root) Destroy(echo.root);
            if (echo.material) Destroy(echo.material);
            foreach (var mesh in echo.baked) if (mesh) Destroy(mesh);
            echo.baked.Clear();
        }

        internal void Dispose()
        {
            foreach (var echo in echoes) ReleaseEcho(echo);
            echoes.Clear();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            foreach (var echo in echoes) ReleaseEcho(echo);
            echoes.Clear();
        }
    }
}
