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
        private readonly Dictionary<int, (bool Piece, string Name)> pieces =
            new Dictionary<int, (bool Piece, string Name)>();
        internal const float PlayerBuildingExclusion = 80f;
        internal string LastSearchReport { get; private set; } = "";
        // The native creator is written per placed piece, unlike network
        // ownership, which can migrate even for generated ruins. A zero
        // creator is the ordinary world-generated case. Never infer player
        // construction from a prefab name, vegetation class or Piece alone.
        internal static bool BlocksSite(bool hasPiece, long creator)
            => hasPiece && creator != 0L;
        private readonly ManualLogSource log;
        private bool warned;
        internal AnomalySpawnService(ManualLogSource log) { this.log = log; }

        private bool NearbyBuildings(Vector3 origin, float radius, List<Vector3> buildings,
            out int ignoredWorldPieces, out string closestBuilding)
        {
            ignoredWorldPieces = 0; closestBuilding = "";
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
                            pieces[hash] = type = (prefab.GetComponent<Piece>() != null, prefab.name);
                        }
                        if (!type.Piece) continue;
                        if (!BlocksSite(type.Piece, zdo.GetLong(ZDOVars.s_creator, 0L)))
                        { ignoredWorldPieces++; continue; }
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
            if (!NearbyBuildings(origin, 160f, buildings, out var ignoredWorldPieces, out var closestBuilding)) return false;
            int terrainRejected = 0, buildingRejected = 0, slopeRejected = 0;
            string summary = "player buildings=" + buildings.Count + "; world pieces ignored=" + ignoredWorldPieces
                + (string.IsNullOrEmpty(closestBuilding) ? "" : "; nearest player piece=" + closestBuilding);
            float water = ZoneSystem.instance.m_waterLevel;
            for (int i = 0; i < 24; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float distance = UnityEngine.Random.Range(40f, 70f);
                var p = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
                p.y = generator.GetHeight(p.x, p.z);
                if (!OdinCircleSelection.Finite(p) || p.y < water + .6f || generator.GetBiome(p) == Heightmap.Biome.Ocean)
                { terrainRejected++; continue; }
                if (buildings.Exists(b => OdinCircleSelection.Distance(p, b) < PlayerBuildingExclusion))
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
            LastSearchReport = summary + "; rejected: player buildings=" + buildingRejected
                + ", water/terrain=" + terrainRejected + ", slope=" + slopeRejected + " (24 attempts)";
            log.LogDebug("[AnomalySites] " + LastSearchReport);
            return false;
        }
        internal bool StillClear(Vector3 position)
        {
            var buildings = new List<Vector3>();
            if (!NearbyBuildings(position, PlayerBuildingExclusion, buildings, out var ignoredWorldPieces, out var closestBuilding))
                return false;
            if (buildings.Count != 0)
                log.LogDebug("[AnomalySites] Claim site blocked: " + closestBuilding + "; buildings="
                    + buildings.Count + "; world pieces ignored=" + ignoredWorldPieces);
            return buildings.Count == 0;
        }
    }
}
