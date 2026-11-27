using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Server checks persistent piece ZDOs as well as native terrain. Physics
    // around a remote player is not necessarily loaded on a dedicated server.
    internal sealed class AnomalySpawnService
    {
        private static readonly FieldInfo Objects = typeof(ZDOMan).GetField("m_objectsByID",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private readonly Dictionary<int, bool> pieces = new Dictionary<int, bool>();
        private readonly ManualLogSource log;
        private bool warned;
        internal AnomalySpawnService(ManualLogSource log) { this.log = log; }

        private bool NearbyBuildings(Vector3 origin, float radius, List<Vector3> buildings)
        {
            try
            {
                if (Objects?.GetValue(ZDOMan.instance) is IDictionary objects && ZNetScene.instance)
                {
                    foreach (var value in objects.Values)
                    {
                        if (!(value is ZDO zdo)) continue;
                        var pos = zdo.GetPosition();
                        if (OdinCircleSelection.Distance(origin, pos) > radius) continue;
                        int hash = zdo.GetPrefab();
                        if (!pieces.TryGetValue(hash, out bool piece))
                        {
                            var prefab = ZNetScene.instance.GetPrefab(hash);
                            if (!prefab) continue;
                            pieces[hash] = piece = prefab.GetComponent<Piece>() != null;
                        }
                        // Conservative: native ruin pieces also exclude a site.
                        if (piece) buildings.Add(pos);
                    }
                    return true;
                }
            }
            catch (Exception e) { Warn(e.Message); return false; }
            Warn("persistent ZDO dictionary unavailable");
            return false; // fail closed: do not spawn beside an unloaded base
        }
        private void Warn(string message)
        {
            if (warned) return;
            warned = true;
            log.LogWarning("Anomaly building exclusion unavailable: " + message);
        }
        internal bool TryFind(Vector3 origin, out Vector3 position)
        {
            position = default;
            var generator = WorldGenerator.instance;
            if (generator == null || !ZoneSystem.instance || !OdinCircleSelection.Finite(origin)) return false;
            var buildings = new List<Vector3>();
            if (!NearbyBuildings(origin, 160f, buildings)) return false;
            float water = ZoneSystem.instance.m_waterLevel;
            for (int i = 0; i < 24; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float distance = UnityEngine.Random.Range(40f, 70f);
                var p = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                p.y = generator.GetHeight(p.x, p.z);
                if (!OdinCircleSelection.Finite(p) || p.y < water + .6f || generator.GetBiome(p) == Heightmap.Biome.Ocean) continue;
                if (buildings.Exists(b => OdinCircleSelection.Distance(p, b) < 80f)) continue;
                // Require a fairly flat patch, but allow climbing/terrain exploration.
                bool flat = true;
                foreach (var offset in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    if (Mathf.Abs(generator.GetHeight(p.x + offset.x, p.z + offset.z) - p.y) > .7f) { flat = false; break; }
                if (!flat) continue;
                position = p + Vector3.up * 1.15f;
                return true;
            }
            return false;
        }
        internal bool StillClear(Vector3 position)
        {
            var buildings = new List<Vector3>();
            return NearbyBuildings(position, 80f, buildings) && buildings.Count == 0;
        }
    }
}
