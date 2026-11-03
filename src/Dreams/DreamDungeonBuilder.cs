using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Core;
using System;
using BepInEx.Logging;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamDungeonBuilder : IDisposable
    {
        private readonly ManualLogSource log;
        internal bool Registered { get; private set; }
        internal DreamDungeonBuilder(ManualLogSource log)
        {
            this.log = log;
            PrefabManager.OnVanillaPrefabsAvailable += Register;
        }
        private void Register()
        {
            if (Registered) return;
            try
            {
                // One immutable network root includes every collider and the exit.
                // Clients instantiate the same registered hierarchy from this ZDO.
                var root = PrefabManager.Instance.CreateEmptyPrefab(SorceryPrefabIds.World.DreamRoom, true);
                // Jotunn 2.30.2 CreateEmptyPrefab returns a primitive cube.
                // Remove its placeholder collider/rendering before constructing the room.
                UnityEngine.Object.DestroyImmediate(root.GetComponent<Collider>());
                UnityEngine.Object.DestroyImmediate(root.GetComponent<Renderer>());
                UnityEngine.Object.DestroyImmediate(root.GetComponent<MeshFilter>());
                var view = root.GetComponent<ZNetView>();
                view.m_persistent = true;
                view.m_type = ZDO.ObjectType.Solid;
                var floor = PrefabManager.Instance.GetPrefab("wood_floor");
                if (!floor) throw new InvalidOperationException("Vanilla wood_floor unavailable.");
                var material = floor.GetComponentInChildren<Renderer>(true).sharedMaterial;
                var geometry = new GameObject("Geometry");
                geometry.transform.SetParent(root.transform, false);
                Block(geometry.transform, "Floor", new Vector3(0, -0.25f, 0), new Vector3(16, 0.5f, 16), material);
                Block(geometry.transform, "North", new Vector3(0, 2, 8), new Vector3(17, 4, 0.5f), material);
                Block(geometry.transform, "South", new Vector3(0, 2, -8), new Vector3(17, 4, 0.5f), material);
                Block(geometry.transform, "East", new Vector3(8, 2, 0), new Vector3(0.5f, 4, 16), material);
                Block(geometry.transform, "West", new Vector3(-8, 2, 0), new Vector3(0.5f, 4, 16), material);
                Block(geometry.transform, "Ceiling", new Vector3(0, 4.25f, 0), new Vector3(17, 0.5f, 17), material);
                Block(geometry.transform, "Exit", new Vector3(0, 0.65f, 5), new Vector3(1, 1.3f, 1), material).AddComponent<DreamExit>();
                var lamp = new GameObject("Light");
                lamp.transform.SetParent(root.transform, false);
                lamp.transform.localPosition = new Vector3(0, 3, 0);
                var light = lamp.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 24;
                light.intensity = 2;
                root.AddComponent<DreamRoom>();
                PrefabManager.Instance.AddPrefab(new CustomPrefab(root, false));
                if (PrefabManager.Instance.GetPrefab(SorceryPrefabIds.World.DreamRoom) != root) throw new InvalidOperationException("Room prefab was not registered.");
                Registered = true;
                log.LogInfo("[Dream] Registered network room and exit.");
            }
            catch (Exception error) { log.LogError("[Dream] Room registration failed: " + error); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        private static GameObject Block(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            block.layer = LayerMask.NameToLayer("piece");
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = scale;
            block.GetComponent<Renderer>().sharedMaterial = material;
            return block;
        }
        public void Dispose() => PrefabManager.OnVanillaPrefabsAvailable -= Register;
    }
    [DefaultExecutionOrder(100)]
    public sealed class DreamRoom : MonoBehaviour
    {
        internal ZDO Data { get; private set; }
        internal bool Ready { get; private set; }
        private void Awake()
        {
            var view = GetComponent<ZNetView>();
            if (!view || !view.IsValid()) return;
            Data = view.GetZDO();
            var size = Mathf.Clamp(Data.GetFloat(SorceryZdoKeys.Dream.Size, 16), 8, 32);
            transform.Find("Geometry").localScale = new Vector3(size / 16, 1, size / 16);
            Ready = GetComponentsInChildren<Collider>().Length == 7;
        }
    }
    public sealed class DreamExit : MonoBehaviour, Hoverable, Interactable
    {
        public float GetHoverOffset() => 0f;
        public string GetHoverName() => global::Localization.instance.Localize(SorceryLocalizationKeys.Dreams.ExitAction);
        public string GetHoverText() => GetHoverName() + "\n[<color=yellow><b>$KEY_Use</b></color>] " + GetHoverName();
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !(user is Player player) || player != Player.m_localPlayer) return false;
            if (DreamRunManager.Current?.Active == true) DreamRunManager.Current.ChooseExit();
            else DreamManager.Current?.RequestExit();
            return true;
        }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
