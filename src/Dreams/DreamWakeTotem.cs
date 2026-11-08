using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamWakeTotem : MonoBehaviour
    {
        private static GameObject prefab;
        private Transform visual;
        internal static GameObject Create(Transform parent, DreamPoint position, float yaw)
        {
            bool graphical = !ZNet.instance || !ZNet.instance.IsDedicated();
            if (graphical && !prefab)
            {
                using var stream = typeof(DreamWakeTotem).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.WakeTotem");
                if (stream == null) throw new InvalidOperationException("Dream wake totem bundle missing.");
                var bundle = AssetBundle.LoadFromStream(stream);
                if (!bundle) throw new InvalidOperationException("Dream wake totem bundle could not load.");
                try
                {
                    prefab = bundle.LoadAsset<GameObject>("Assets/DreamWakeTotem/DreamWakeTotem.prefab");
                    if (!prefab) throw new InvalidOperationException("Dream wake totem prefab missing.");
                }
                finally { bundle.Unload(false); }
            }
            var root = new GameObject("Dream wake totem");
            root.layer = LayerMask.NameToLayer("piece_nonsolid");
            root.transform.SetParent(parent, false); root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var totem = root.AddComponent<DreamWakeTotem>();
            if (graphical) totem.visual = Instantiate(prefab, root.transform, false).transform;
            var hit = root.AddComponent<CapsuleCollider>();
            hit.radius = .4f; hit.height = 1.1f; hit.center = Vector3.up * .55f;
            root.AddComponent<DreamExit>();
            return root;
        }
        internal void Spin(float elapsed)
        {
            if (visual) visual.localRotation = Quaternion.Euler(0, DreamWakeSequence.Angle(elapsed), 0);
        }
    }
}
