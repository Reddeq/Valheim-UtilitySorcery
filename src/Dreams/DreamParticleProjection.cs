using System;
using System.Collections.Generic;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Private visual projection; source scripts, collision/trigger callbacks and
    // references to other world objects never enter the dream prefab.
    internal static class DreamParticleProjection
    {
        private static readonly string[] Modules = { "main", "emission", "shape", "velocityOverLifetime",
            "limitVelocityOverLifetime", "inheritVelocity", "forceOverLifetime", "colorOverLifetime", "colorBySpeed",
            "sizeOverLifetime", "sizeBySpeed", "rotationOverLifetime", "rotationBySpeed", "noise", "textureSheetAnimation", "trails" };
        internal static ParticleSystem Copy(ParticleSystem source, GameObject into)
        {
            var target=into.AddComponent<ParticleSystem>();
            target.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            foreach(var module in Modules)
            {
                var property=typeof(ParticleSystem).GetProperty(module);
                var from=property.GetValue(source);var to=property.GetValue(target);
                foreach(var value in property.PropertyType.GetProperties())
                {
                    if(value.GetGetMethod()==null || value.GetSetMethod()==null || value.GetIndexParameters().Length!=0
                        || Attribute.IsDefined(value,typeof(ObsoleteAttribute)))continue;
                    var type=value.PropertyType;
                    if(type.IsValueType || type==typeof(AnimationCurve) || type==typeof(Gradient)
                        || type==typeof(Mesh) || typeof(Texture).IsAssignableFrom(type))
                        value.SetValue(to,value.GetValue(from));
                }
            }
            var main=target.main;main.stopAction=ParticleSystemStopAction.None;
            var collision=target.collision;collision.enabled=false;
            var trigger=target.trigger;trigger.enabled=false;
            var forces=target.externalForces;forces.enabled=false;
            var bursts=new ParticleSystem.Burst[source.emission.burstCount];
            source.emission.GetBursts(bursts);var emission=target.emission;emission.SetBursts(bursts);
            var original=source.GetComponent<ParticleSystemRenderer>();var renderer=target.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterials=original.sharedMaterials;
            renderer.renderMode=original.renderMode;renderer.alignment=original.alignment;renderer.pivot=original.pivot;
            renderer.minParticleSize=original.minParticleSize;renderer.maxParticleSize=original.maxParticleSize;
            renderer.sortingFudge=original.sortingFudge;renderer.shadowCastingMode=original.shadowCastingMode;
            renderer.receiveShadows=original.receiveShadows;renderer.enabled=original.enabled;
            if(original.renderMode==ParticleSystemRenderMode.Mesh)
            {
                var meshes=new Mesh[original.meshCount];original.GetMeshes(meshes);renderer.SetMeshes(meshes);
            }
            return target;
        }
        internal static void Remap(Dictionary<ParticleSystem,ParticleSystem> particles,Dictionary<Transform,Transform> transforms)
        {
            foreach(var pair in particles)
            {
                var main=pair.Value.main;var custom=pair.Key.main.customSimulationSpace;
                if(custom && pair.Key.main.simulationSpace==ParticleSystemSimulationSpace.Custom)
                {
                    if(!transforms.TryGetValue(custom,out var mapped))throw new InvalidOperationException("External VFX simulation transform.");
                    main.customSimulationSpace=mapped;
                }
                var from=pair.Key.subEmitters;var to=pair.Value.subEmitters;to.enabled=from.enabled;
                for(int i=0;i<from.subEmittersCount;i++)
                {
                    if(!particles.TryGetValue(from.GetSubEmitterSystem(i),out var child))
                        throw new InvalidOperationException("External VFX sub-emitter.");
                    to.AddSubEmitter(child,from.GetSubEmitterType(i),from.GetSubEmitterProperties(i));
                }
            }
        }
    }
}
