using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class TelekinesisNetworkObject
    {
        // Radius lookups also receive live drops, not just registered prefabs.
        // Weak keys let unloaded/destroyed Unity wrappers be collected during a long world session.
        private sealed class RadiusEntry { internal readonly float Value; internal RadiusEntry(float value) { Value = value; } }
        private static ConditionalWeakTable<GameObject, RadiusEntry> radii = new ConditionalWeakTable<GameObject, RadiusEntry>();
        internal static void Clear() => radii = new ConditionalWeakTable<GameObject, RadiusEntry>();
        internal static GameObject Prefab(ZDO zdo) => zdo != null && zdo.IsValid() && ZNetScene.instance ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;
        internal static TelekinesisTargetAdapter Instance(ZDOID id)
        {
            var obj = ZNetScene.instance ? ZNetScene.instance.FindInstance(id) : null;
            return obj ? TelekinesisTargets.Resolve(obj.GetComponent<Rigidbody>()) : null;
        }
        internal static bool Supported(GameObject prefab)
        {
            if (!prefab || prefab.GetComponent<Character>() || !prefab.GetComponent<Rigidbody>()) return false;
            var sync = prefab.GetComponent<ZSyncTransform>();
            // Built-in vehicles have one root ZDO and jointed bodies. Unknown networks with
            // independent child ZDOs need an explicit transfer adapter, never a partial claim.
            return sync && sync.m_syncPosition && sync.m_syncRotation && prefab.GetComponentsInChildren<ZNetView>().Length == 1
                && (prefab.GetComponent<ItemDrop>() || prefab.GetComponent<TreeLog>() || prefab.GetComponent<Ship>() || prefab.GetComponent<Vagon>());
        }
        internal static float Radius(GameObject prefab)
        {
            if (!prefab) return 0.5f;
            return radii.GetValue(prefab, MeasureRadius).Value;
        }
        private static RadiusEntry MeasureRadius(GameObject prefab)
        {
            var radius = 0.5f;
            foreach (var collider in prefab.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger) continue;
                var size = Vector3.one;
                var center = Vector3.zero;
                if (collider is BoxCollider box) { size = box.size; center = box.center; }
                else if (collider is SphereCollider sphere) { size = Vector3.one * sphere.radius * 2; center = sphere.center; }
                else if (collider is CapsuleCollider capsule)
                { size = Vector3.one * capsule.radius * 2; size[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2); center = capsule.center; }
                else if (collider is MeshCollider mesh && mesh.sharedMesh) { size = mesh.sharedMesh.bounds.size; center = mesh.sharedMesh.bounds.center; }
                radius = Mathf.Max(radius, Vector3.Distance(prefab.transform.position, collider.transform.TransformPoint(center))
                    + Vector3.Scale(size, collider.transform.lossyScale).magnitude * 0.5f);
            }
            return new RadiusEntry(radius);
        }
        internal static ItemDrop.ItemData Item(ZDO zdo)
        {
            var prefab = Prefab(zdo);
            var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
            if (!item) return null;
            var data = item.m_itemData.Clone();
            ItemDrop.LoadFromZDO(data, zdo);
            return data;
        }
        internal static float Mass(ZDO zdo, TelekinesisConfig config)
        {
            var prefab = Prefab(zdo);
            var item = Item(zdo);
            if (item != null) return Mathf.Max(prefab.GetComponent<Rigidbody>().mass, item.GetWeight());
            var target = Instance(zdo.m_uid);
            if (target != null) return target.EffectiveMass(config.CargoMassMultiplier.Value, config.PassengerMassMultiplier.Value);
            var mass = 0f;
            foreach (var body in prefab.GetComponentsInChildren<Rigidbody>()) mass += body.mass;
            var container = prefab.GetComponent<Container>();
            var contents = zdo.GetByteArray(ZDOVars.s_items, null);
            if (container && contents != null && contents.Length > 0)
            {
                var inventory = new Inventory(container.m_name, null, container.m_width, container.m_height);
                inventory.Load(new ZPackage(contents));
                mass += inventory.GetTotalWeight() * config.CargoMassMultiplier.Value;
            }
            // Unsimulated sectors have no reliable passenger inventory. Native hull/cargo
            // is the conservative server baseline; no client-provided mass is accepted.
            return mass;
        }
        internal static void SetOwner(ZDO zdo, long peer)
        {
            TelekinesisNetworkManager.ChangingOwner = true;
            try { zdo.SetOwner(peer); ZDOMan.instance.ForceSendZDO(zdo.m_uid); }
            finally { TelekinesisNetworkManager.ChangingOwner = false; }
        }
        internal static byte[] SaveLoadedItem(ZDO zdo)
        {
            var obj = ZNetScene.instance.FindInstance(zdo.m_uid);
            var item = obj ? obj.GetComponent<ItemDrop>() : null;
            if (item && zdo.IsOwner()) TelekinesisLaunchCost.Save(item.m_itemData, zdo);
            return zdo.GetByteArray(ZDOVars.s_itemData, Array.Empty<byte>());
        }
    }
}
