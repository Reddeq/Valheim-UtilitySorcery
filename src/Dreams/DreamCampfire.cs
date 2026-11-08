using System;
using System.Linq;
using System.Reflection;
using Jotunn.Managers;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Client projection, rebuilt from the one saved encounter. No network object,
    // Fireplace, damage volume, cooking or loot component is instantiated.
    internal sealed class DreamCampfire : MonoBehaviour
    {
        private Vector3 warmthCenter;
        private float warmthRadius;
        internal bool Near(Vector3 position) => (transform.TransformPoint(warmthCenter) - position).sqrMagnitude <= warmthRadius * warmthRadius;
        internal static DreamCampfire Create(Transform parent, DreamEncounter encounter)
        {
            var prefab = PrefabManager.Instance.GetPrefab("fire_pit");
            var fireplace = prefab ? prefab.GetComponent<Fireplace>() : null;
            var model = prefab ? prefab.transform.Find("New") : null;
            if (!fireplace || !model || !fireplace.m_enabledObject || !fireplace.m_enabledObjectHigh)
                throw new InvalidOperationException("Vanilla dream campfire visual unavailable.");
            var heat = fireplace.m_enabledObjectHigh.GetComponentsInChildren<EffectArea>(true)
                .FirstOrDefault(a => (a.m_type & EffectArea.Type.Heat) != 0);
            var volume = heat ? heat.GetComponent<SphereCollider>() : null;
            if (!volume) throw new InvalidOperationException("Vanilla campfire heat definition unavailable.");
            var anchor = new GameObject("DreamCampfire"); anchor.SetActive(false); anchor.transform.SetParent(parent, false);
            anchor.transform.localPosition = encounter.position;
            anchor.transform.localRotation = Quaternion.Euler(0, encounter.yaw, 0);
            // Piece.Awake supports a missing ZNetView. Keep only its native comfort
            // registration: no collider, resources, build prefab or removable piece.
            var sourcePiece = prefab.GetComponent<Piece>();
            if (!sourcePiece) throw new InvalidOperationException("Vanilla campfire comfort definition unavailable.");
            var comfort = anchor.AddComponent<Piece>();
            comfort.m_name = sourcePiece.m_name; comfort.m_comfort = sourcePiece.m_comfort;
            comfort.m_comfortGroup = sourcePiece.m_comfortGroup; comfort.m_comfortObject = anchor;
            comfort.m_canBeRemoved = false;
            var campfire = anchor.AddComponent<DreamCampfire>();
            campfire.warmthCenter = prefab.transform.InverseTransformPoint(heat.transform.TransformPoint(volume.center));
            var scale = heat.transform.lossyScale;
            campfire.warmthRadius = volume.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            foreach (var branch in new[] { model, fireplace.m_enabledObject.transform, fireplace.m_enabledObjectHigh.transform })
            {
                var projected = DreamGeometry.Project(branch, anchor.transform, solid: false);
                projected.SetActive(false);
                projected.transform.localPosition = branch.localPosition;
                projected.transform.localRotation = branch.localRotation;
                // Only these two audited visual/audio scripts are copied. Neither
                // creates gameplay/network objects; Unity runs Awake after setup.
                foreach (var light in branch.GetComponentsInChildren<LightFlicker>(true))
                {
                    var target = Find(branch, light.transform, projected.transform);
                    if (target) CopyFields(light, target.gameObject.AddComponent<LightFlicker>());
                }
                foreach (var sound in branch.GetComponentsInChildren<ZSFX>(true))
                {
                    var target = Find(branch, sound.transform, projected.transform);
                    var source = sound.GetComponent<AudioSource>();
                    if (!target || !source) continue;
                    var audio = target.gameObject.AddComponent<AudioSource>();
                    audio.outputAudioMixerGroup = source.outputAudioMixerGroup;
                    audio.loop = source.loop; audio.playOnAwake = false;
                    audio.spatialBlend = source.spatialBlend; audio.rolloffMode = source.rolloffMode;
                    audio.minDistance = source.minDistance; audio.maxDistance = source.maxDistance;
                    audio.spread = source.spread; audio.dopplerLevel = source.dopplerLevel; audio.priority = source.priority;
                    foreach (AudioSourceCurveType curve in Enum.GetValues(typeof(AudioSourceCurveType)))
                        audio.SetCustomCurve(curve, source.GetCustomCurve(curve));
                    CopyFields(sound, target.gameObject.AddComponent<ZSFX>());
                }
                projected.SetActive(true);
            }
            anchor.SetActive(true);
            return campfire;
        }
        private static void CopyFields<T>(T source, T target)
        {
            foreach (var field in typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                field.SetValue(target, field.GetValue(source));
        }
        private static Transform Find(Transform root, Transform source, Transform target)
        {
            if (source == root) return target;
            string path = source.name;
            for (var node = source.parent; node && node != root; node = node.parent) path = node.name + "/" + path;
            return target.Find(path);
        }
    }
}
