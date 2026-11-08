using System;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // One material/texture owner per floor. Emitters and lights belong to the
    // presentation anchors, so taken finds cannot leave particles or glow behind.
    internal sealed class DreamMarkerEffects : MonoBehaviour
    {
        private SorceryParticles particles;
        private bool failed;
        internal static Color Tint(bool exit) => exit ? new Color(.3f, 1f, .45f) : Color.white;
        internal static void Attach(Transform anchor, bool exit)
        {
            if (!ZNet.instance || ZNet.instance.IsDedicated() || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var room = anchor.GetComponentInParent<DreamRoom>();
            if (!room) return;
            var owner = room.GetComponent<DreamMarkerEffects>() ?? room.gameObject.AddComponent<DreamMarkerEffects>();
            owner.Add(anchor, exit);
        }
        private void Add(Transform anchor, bool exit)
        {
            if (failed) return;
            ParticleSystem system = null;
            try
            {
                particles ??= new SorceryParticles(AbilityEffectEvents.Log);
                system = particles.Create(anchor, "Dream marker particles");
                if (!system) { failed = true; return; }
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                // Historical wake markers use a scaled primitive. Keep these
                // presentation effects small and consistent in world metres.
                var scale = anchor.lossyScale;
                system.transform.localScale = new Vector3(1f / Mathf.Max(.001f, Mathf.Abs(scale.x)),
                    1f / Mathf.Max(.001f, Mathf.Abs(scale.y)), 1f / Mathf.Max(.001f, Mathf.Abs(scale.z)));
                system.transform.position = anchor.position + Vector3.up * .3f;
                system.gameObject.layer = anchor.gameObject.layer;
                var main = system.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.maxParticles = 16;
                main.startColor = Tint(exit);
                main.startLifetime = new ParticleSystem.MinMaxCurve(.9f, 1.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(.025f, .055f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.08f, .18f);
                main.gravityModifier = 0;
                var emission = system.emission; emission.enabled = true; emission.rateOverTime = 5;
                var shape = system.shape; shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 12; shape.radius = .16f;
                // Cone particles travel along local Z; point their small drift upward.
                shape.rotation = new Vector3(-90, 0, 0);
                var light = system.gameObject.AddComponent<Light>();
                light.type = LightType.Point; light.color = Tint(exit);
                light.range = 1.4f; light.intensity = .45f; light.shadows = LightShadows.None;
                system.Play();
            }
            catch (Exception error)
            {
                failed = true;
                if (system) { system.gameObject.SetActive(false); Destroy(system.gameObject); }
                Debug.LogWarning("[DreamMarkers] Local marker effects unavailable: " + error);
            }
        }
        private void OnDestroy() { particles?.Dispose(); particles = null; }
    }
}
