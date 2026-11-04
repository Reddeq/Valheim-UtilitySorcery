using System;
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
    }
}