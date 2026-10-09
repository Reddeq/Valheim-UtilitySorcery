using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    public sealed class SorceryFocusVisualDefinition
    {
        public string PrefabId { get; }
        public Vector3 LocalPosition { get; }
        public Vector3 LocalEulerAngles { get; }
        public Vector3 LocalScale { get; }

        public SorceryFocusVisualDefinition(string prefabId, Vector3 localPosition,
            Vector3 localEulerAngles, Vector3 localScale)
        {
            if (string.IsNullOrWhiteSpace(prefabId)) throw new ArgumentException("A visual prefab ID is required.", nameof(prefabId));
            PrefabId = prefabId;
            LocalPosition = localPosition;
            LocalEulerAngles = localEulerAngles;
            LocalScale = localScale;
        }
    }
}
