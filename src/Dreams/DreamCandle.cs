using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamCandle : MonoBehaviour
    {
        internal const string Prefab = "Candle_resin";
        private GameObject flame;
        private Light glow;
        internal static GameObject Create(Transform parent, DreamPoint position, float yaw)
        {
            var root = new GameObject("Dream descent candle");
            root.layer = LayerMask.NameToLayer("piece_nonsolid");
            root.transform.SetParent(parent, false); root.transform.localPosition = position;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var candle = root.AddComponent<DreamCandle>();
            try
            {
                if (!ZNet.instance || !ZNet.instance.IsDedicated())
                {
                    var prefab = Jotunn.Managers.PrefabManager.Instance.GetPrefab(Prefab);
                    if (!prefab) throw new InvalidOperationException("Dream candle prefab unavailable: " + Prefab);
                    var full = prefab.transform.Find("full");
                    var fire = prefab.transform.Find("high/vfx");
                    var lamp = prefab.transform.Find("high/Point Light");
                    if (!full || !fire || !lamp || !lamp.GetComponent<Light>())
                        throw new InvalidOperationException("Vanilla Candle_resin visual hierarchy changed.");
                    // Mesh projection excludes Fireplace, WearNTear, Piece, EffectArea
                    // and ZNetView. Only the audited particle-system child is cloned.
                    var visual = DreamContentVisual.Project(full, root.transform);
                    DreamContentVisual.Fit(visual, .6f);
                    candle.flame = Instantiate(fire.gameObject, visual.transform, false);
                    candle.flame.SetActive(true);
                    var lightObject = new GameObject("Candle light"); lightObject.transform.SetParent(visual.transform, false);
                    lightObject.transform.localPosition = lamp.localPosition;
                    var source = lamp.GetComponent<Light>(); candle.glow = lightObject.AddComponent<Light>();
                    candle.glow.type = source.type; candle.glow.color = source.color;
                    candle.glow.intensity = source.intensity; candle.glow.range = source.range;
                    candle.glow.shadows = source.shadows; candle.glow.cullingMask = source.cullingMask;
                }
                var hit = root.AddComponent<CapsuleCollider>(); hit.radius = .4f; hit.height = 1.1f; hit.center = Vector3.up * .55f;
                root.AddComponent<DreamNextFloor>();
                return root;
            }
            catch { Destroy(root); throw; }
        }
        internal void SetLit(bool value)
        {
            if (flame) flame.SetActive(value);
            if (glow) glow.enabled = value;
        }
    }
}
