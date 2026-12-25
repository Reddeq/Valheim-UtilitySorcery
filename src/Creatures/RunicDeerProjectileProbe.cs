using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Creatures
{
    // Vanilla arrows use swept raycasts and may have no collider: a physics overlap misses them.
    // Lifecycle-index projectiles once, then query only nearby cells for each deer.
    internal sealed class RunicDeerProjectileProbe : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Projectile, bool> DidHit = AccessTools.FieldRefAccess<Projectile, bool>("m_didHit");
        private static readonly Dictionary<Vector2Int, HashSet<RunicDeerProjectileProbe>> Cells = new Dictionary<Vector2Int, HashSet<RunicDeerProjectileProbe>>();
        private Projectile projectile;
        private Vector2Int cell;
        private bool indexed;
        private Vector3 previous, velocity;
        private void Awake() { projectile = GetComponent<Projectile>(); previous = transform.position; }
        private void FixedUpdate()
        {
            if (!projectile || DidHit(projectile) || RunicDeerContent.Current == null || RunicDeerDamageController.Instances.Count == 0)
            { Remove(); previous = transform.position; return; }
            velocity = projectile.GetVelocity();
            if (velocity.sqrMagnitude < 0.01f) velocity = (transform.position - previous) / Time.fixedDeltaTime;
            previous = transform.position;
            var next = Key(previous);
            if (indexed && next == cell) return;
            Remove(); cell = next;
            if (!Cells.TryGetValue(cell, out var set)) Cells[cell] = set = new HashSet<RunicDeerProjectileProbe>();
            set.Add(this); indexed = true;
        }
        private static Vector2Int Key(Vector3 position) => new Vector2Int(Mathf.FloorToInt(position.x / 16), Mathf.FloorToInt(position.z / 16));
        private void Remove()
        {
            if (indexed && Cells.TryGetValue(cell, out var set)) { set.Remove(this); if (set.Count == 0) Cells.Remove(cell); }
            indexed = false;
        }
        private void OnDisable() => Remove();
        internal static bool Threat(Character deer, out Vector3 origin)
        {
            origin = default;
            var center = deer.GetCenterPoint(); var cell = Key(center);
            for (var x = -3; x <= 3; x++)
            for (var z = -3; z <= 3; z++)
            {
                if (!Cells.TryGetValue(cell + new Vector2Int(x, z), out var set)) continue;
                foreach (var probe in set)
                {
                    if (!probe || !probe.projectile || probe.velocity.sqrMagnitude < 0.01f) continue;
                    var radius = Mathf.Max(deer.GetRadius(), deer.GetHeight() * 0.45f) + Mathf.Max(0.1f, probe.projectile.m_rayRadius);
                    if (!RunicDeerRules.ProjectileThreat(probe.transform.position, probe.velocity, probe.projectile.m_gravity, center, radius, 0.6f)) continue;
                    origin = probe.transform.position; return true;
                }
            }
            return false;
        }
        // Projectile has no public registration event. No scene-wide searches or frame patches.
        [HarmonyPatch(typeof(Projectile), "Awake")]
        private static class Created
        {
            private static void Postfix(Projectile __instance)
            { if (!__instance.GetComponent<RunicDeerProjectileProbe>()) __instance.gameObject.AddComponent<RunicDeerProjectileProbe>(); }
        }
    }
}
