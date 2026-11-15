using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Creatures;
using ReddeqsUtilitySorcery.Dreams;
using ReddeqsUtilitySorcery.Items;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class DreamPotionBalanceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var recipe=EarlyProgressionItems.TremblingDustRecipe();
        check(recipe.Amount==4 && recipe.Requirements.Single().Item==SorceryPrefabIds.Items.RunicAntler
            && recipe.Requirements[0].Amount==1,"One runic antler crafts four trembling dust");
        var drop=RunicBearContent.ClawDrop(null);
        check(drop.m_amountMin==1 && drop.m_amountMax==6 && drop.m_chance==1 && drop.m_dontScale
            && !drop.m_levelMultiplier && !drop.m_onePerPlayer,"Both runic bear variants use one guaranteed 1–5-claw drop without scaling or per-player multiplication");
        foreach(var input in new[]{new Color32(255,0,0,77),new Color32(0,0,255,19),new Color32(255,255,255,255),new Color32(0,0,0,0)})
        {
            var pixel=EarlyProgressionItemVisuals.NeutralPixel(input);
            check(pixel.r==pixel.g && pixel.g==pixel.b && pixel.a==input.a,"Potion atlas neutralization preserves detail brightness and transparency without red/blue hue");
        }
        var fresh=new PlayerSorceryData{version=PlayerSorceryData.CurrentVersion};
        check(SorceryProgression.FindAbility(fresh,AbilityIds.Shift)==null && SorceryProgression.AwakenInDream(fresh)
            && SorceryProgression.FindAbility(fresh,AbilityIds.Shift)!=null,"First accepted entry learns Shift");
        fresh=SorceryDataCodec.Copy(fresh);
        check(!SorceryProgression.AwakenInDream(fresh),"Reconnect or later entry cannot trigger the first-unlock announcement again");
        using var mod=ModuleDefinition.ReadModule(typeof(DreamPotion).Assembly.Location);
        MethodReference[] Calls(MethodDefinition method)=>method.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        var confirm=mod.Types.Single(t=>t.Name=="DreamRunManager").Methods.Single(m=>m.Name=="ConfirmAwakening");
        var calls=Calls(confirm);
        check(Array.FindIndex(calls,m=>m.Name=="PersistProfile")<Array.FindIndex(calls,m=>m.Name=="SendText")
            && calls.Any(m=>m.DeclaringType.Name=="Chat" && m.Name=="SendText") && (int)Talker.Type.Shout==2,
            "Dream unlock speaks through the native arrival-chat mechanism only after saving progression");
        using var game=ModuleDefinition.ReadModule(typeof(Game).Assembly.Location);
        var nativeDrops=game.Types.Single(t=>t.Name=="CharacterDrop").Methods.Single(m=>m.Name=="GenerateDropList");
        check(nativeDrops.Body.Instructions.Any(i=>i.Operand is FieldReference field && field.Name=="m_amountMax"
            && i.Next?.Operand is MethodReference call && call.DeclaringType.FullName=="UnityEngine.Random" && call.Name=="Range"),
            "Installed non-scaled native drop uses the exclusive integer upper bound directly");
        check(Calls(game.Types.Single(t=>t.Name=="Game").Methods.Single(m=>m.Name=="UpdateRespawn"))
            .Any(m=>m.DeclaringType.Name=="Chat" && m.Name=="SendText"),"Installed Valheim arrival announcement uses the same Chat.SendText API");
        var potion=mod.Types.Single(t=>t.Name=="DreamPotion");
        var register=potion.Methods.Single(m=>m.Name=="Register");
        check(register.Body.Instructions.Any(i=>i.Operand as string=="$reddequs_effect_dreaming_description"),
            "Drowsiness has its own description instead of repeating the potion description");
        var render=potion.Methods.Single(m=>m.Name=="RenderIcon");
        check(Calls(render).Any(m=>m.DeclaringType.Name=="RenderManager"&&m.Name=="Render")
            && Calls(render).Any(m=>m.Name=="set_UseCache") && Calls(render).Any(m=>m.Name=="IsDedicated"),
            "Potion icon is rendered from the tinted model, bypasses stale caches and skips dedicated servers");
        var visual=mod.Types.Single(t=>t.Name=="EarlyProgressionItemVisuals");
        check(Calls(visual.Methods.Single(m=>m.Name=="Apply")).Any(m=>m.Name=="Resolve")
            && Calls(visual.Methods.Single(m=>m.Name=="Apply")).Any(m=>m.Name=="NeutralTexture"),
            "Potion material uses the existing Shift palette and a private neutralized texture");
        DreamWaveRewardChecks.Run(check);
    }
}
