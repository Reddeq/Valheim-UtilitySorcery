using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Server checks persistent piece ZDOs as well as native terrain. Physics
    // around a remote player is not necessarily loaded on a dedicated server.
    internal sealed class AnomalySpawnService
    {
        private static readonly FieldInfo Objects = typeof(ZDOMan).GetField("m_objectsByID",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private readonly Dictionary<int, (bool Piece, bool Natural, string Name)> pieces =
            new Dictionary<int, (bool Piece, bool Natural, string Name)>();
        internal string LastSearchReport { get; private set; } = "";
        // A plantable prefab can have Piece without being a construction.
        // Check the persistent creator per instance, not the migrating network owner.
        // Keep player-planted objects and ordinary unowned ruins conservative.
        internal static bool BlocksSite(bool hasPiece, bool natural, long creator)
            => hasPiece && (!natural || creator != 0L);
        internal static bool IsNaturalPiece(string prefabName, string pieceName, bool vegetation)
            => vegetation || ClairvoyanceCategories.Classify(prefabName) != PerceptionCategory.None
                || (!string.IsNullOrEmpty(pieceName) && pieceName.StartsWith("$pe", StringComparison.OrdinalIgnoreCase));
        private readonly ManualLogSource log;
        private bool warned;
        internal AnomalySpawnService(ManualLogSource log) { this.log = log; }

        private bool NearbyBuildings(Vector3 origin, float radius, List<Vector3> buildings,
            out int ignoredNatural, out string closestBuilding)
        {
            ignoredNatural = 0; closestBuilding = "";
            float closestDistance = float.PositiveInfinity;
            // Re-read prefab metadata on each scan; mods may reconfigure their
            // Piece components without restarting the world.
            pieces.Clear();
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
                        if (!pieces.TryGetValue(hash, out var type))
                        {
                            var prefab = ZNetScene.instance.GetPrefab(hash);
                            if (!prefab) continue;
                            var piece = prefab.GetComponent<Piece>();
                            bool natural = piece && IsNaturalPiece(prefab.name, piece.m_name,
                                prefab.GetComponent<Pickable>() || prefab.GetComponent<Plant>()
                                || prefab.GetComponent<TreeBase>() || prefab.GetComponent<TreeLog>());
                            pieces[hash] = type = (piece != null, natural, prefab.name);
                        }
                        if (!type.Piece) continue;
                        if (!BlocksSite(type.Piece, type.Natural, zdo.GetLong(ZDOVars.s_creator, 0L)))
                        { ignoredNatural++; continue; }
                        buildings.Add(pos);
                        float distance = OdinCircleSelection.Distance(origin, pos);
                        if (distance < closestDistance)
                        {
                            closestDistance = distance;
                            closestBuilding = type.Name + " at " + distance.ToString("F0") + " m";
                        }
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
            LastSearchReport = "world terrain unavailable";
            var generator = WorldGenerator.instance;
            if (generator == null || !ZoneSystem.instance || !OdinCircleSelection.Finite(origin)) return false;
            var buildings = new List<Vector3>();
            LastSearchReport = "persistent building scan unavailable";
            if (!NearbyBuildings(origin, 160f, buildings, out var ignoredNatural, out var closestBuilding)) return false;
            int terrainRejected = 0, buildingRejected = 0, slopeRejected = 0;
            string summary = "buildings=" + buildings.Count + "; wild resources ignored=" + ignoredNatural
                + (string.IsNullOrEmpty(closestBuilding) ? "" : "; nearest=" + closestBuilding);
            float water = ZoneSystem.instance.m_waterLevel;
            for (int i = 0; i < 24; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float distance = UnityEngine.Random.Range(40f, 70f);
                var p = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                p.y = generator.GetHeight(p.x, p.z);
                if (!OdinCircleSelection.Finite(p) || p.y < water + .6f || generator.GetBiome(p) == Heightmap.Biome.Ocean)
                { terrainRejected++; continue; }
                if (buildings.Exists(b => OdinCircleSelection.Distance(p, b) < 80f))
                { buildingRejected++; continue; }
                // Require a fairly flat patch, but allow climbing/terrain exploration.
                bool flat = true;
                foreach (var offset in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    if (Mathf.Abs(generator.GetHeight(p.x + offset.x, p.z + offset.z) - p.y) > .7f) { flat = false; break; }
                if (!flat) { slopeRejected++; continue; }
                position = p + Vector3.up * 1.15f;
                LastSearchReport = summary + "; accepted on attempt " + (i + 1);
                log.LogDebug("[AnomalySites] " + LastSearchReport);
                return true;
            }
            LastSearchReport = summary + "; rejected: buildings=" + buildingRejected
                + ", water/terrain=" + terrainRejected + ", slope=" + slopeRejected + " (24 attempts)";
            log.LogDebug("[AnomalySites] " + LastSearchReport);
            return false;
        }
        internal bool StillClear(Vector3 position)
        {
            var buildings = new List<Vector3>();
            if (!NearbyBuildings(position, 80f, buildings, out var ignoredNatural, out var closestBuilding))
                return false;
            if (buildings.Count != 0)
                log.LogDebug("[AnomalySites] Claim site blocked: " + closestBuilding + "; buildings="
                    + buildings.Count + "; wild resources ignored=" + ignoredNatural);
            return buildings.Count == 0;
        }
    }
}
