using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamRegionOccupancyChecks
{
    internal static void Run(Action<bool,string> check)
    {
        // Real installed vfx_Cold: nonpersistent ZNetView + ZSyncTransform,
        // particle renderers, no Collider or Rigidbody (SoftRef bundle audit).
        var cold=new[]{typeof(ZNetView),typeof(ZSyncTransform)};
        check(DreamRegionOccupancy.PresentationOnly(false,false,true,cold),
            "Audited native cold status VFX cannot occupy the next floor's reserved region");
        check(!DreamRegionOccupancy.PresentationOnly(true,false,true,cold),
            "A persistent network object remains foreign even with visual-only scripts");
        check(!DreamRegionOccupancy.PresentationOnly(false,true,true,cold),
            "Visual objects with a collider, trigger or rigidbody still block region creation");
        check(!DreamRegionOccupancy.PresentationOnly(false,false,false,cold),
            "An unexplained network object without presentation is not ignored");
        check(!DreamRegionOccupancy.PresentationOnly(false,false,true,new[]{typeof(ZNetView),(Type)null}),
            "Missing script metadata fails closed");
        foreach(var gameplay in new[]{typeof(Player),typeof(Character),typeof(ItemDrop),typeof(Container),typeof(CreatureSpawner),
            typeof(Aoe),typeof(Projectile),typeof(Pickable),typeof(DreamRoom)})
            check(!DreamRegionOccupancy.PresentationOnly(false,false,true,new[]{typeof(ZNetView),gameplay}),
                "Particles cannot disguise foreign gameplay as a cosmetic effect: "+gameplay.Name);
        check(DreamRegionOccupancy.PresentationOnly(false,false,true,new[]{typeof(ZNetView),typeof(TimedDestruction),typeof(EffectFade),
                typeof(LightFlicker),typeof(Billboard),typeof(ZSFX)}),
            "Audited audio, light, fade and lifetime controllers are cosmetic without persistence or physics");
        // Installed vfx_corpse_destruction_small: no physics, nonpersistent,
        // TimedDestruction after 8s, plus particles, audio, light and camera shake.
        var corpse=new[]{typeof(ZNetView),typeof(TimedDestruction),typeof(CamShaker),typeof(ZSFX),typeof(LightFlicker)};
        check(DreamRegionOccupancy.PresentationOnly(false,false,true,corpse),
            "Audited corpse removal VFX cannot block a floor transition during its eight-second lifetime");
        check(!DreamRegionOccupancy.PresentationOnly(true,false,true,corpse)
            && !DreamRegionOccupancy.PresentationOnly(false,true,true,corpse)
            && !DreamRegionOccupancy.PresentationOnly(false,false,true,corpse.Concat(new[]{typeof(Aoe)})),
            "Camera shake never exempts persistence, collision or gameplay components from vacancy checks");

        var factories=typeof(DreamSpawnScope).GetNestedType("NativeFactories",BindingFlags.NonPublic);
        var targets=((IEnumerable<MethodBase>)factories.GetMethod("TargetMethods",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,null)).ToArray();
        check(targets.Any(m=>m.DeclaringType==typeof(Ragdoll) && m.Name=="DestroyNow" && m.GetParameters().Length==0),
            "Deferred ragdoll destruction is a verified source-owned factory for effects and loot");
        using var native=AssemblyDefinition.ReadAssembly(typeof(Ragdoll).Assembly.Location);
        var ragdoll=native.MainModule.Types.Single(t=>t.Name=="Ragdoll");
        var remove=ragdoll.Methods.Single(m=>m.Name=="DestroyNow");
        var calls=remove.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m=>m.DeclaringType.Name=="EffectList" && m.Name=="Create")
            && calls.Any(m=>m.Name=="SpawnLoot")
            && ragdoll.Methods.Single(m=>m.Name=="Awake").Body.Instructions.Any(i=>Equals(i.Operand,"DestroyNow")),
            "Installed ragdoll schedules destruction separately from death and creates removal effects in that method");
        var shake=native.MainModule.Types.Single(t=>t.Name=="CamShaker").Methods.Single(m=>m.Name=="Trigger");
        check(shake.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>()
            .Any(m=>m.DeclaringType.Name=="GameCamera" && m.Name=="AddShake"),
            "Audited camera-shake controller targets the installed camera API");
    }
}
