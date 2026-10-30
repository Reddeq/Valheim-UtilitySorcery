using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class RecallChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var origin=new UnityEngine.Vector3(0,0,0);var hand=new UnityEngine.Vector3(0,0,10);var right=UnityEngine.Vector3.right;
        check(RecallReturnPath.Point(origin,hand,right,0,1)==origin&&RecallReturnPath.Point(origin,hand,right,1,1)==hand,
            "Recall hand: curve starts at original world item and ends at current hand");
        var middle=RecallReturnPath.Point(origin,hand,right,0.5f,1);
        check(Math.Abs(middle.y-1)<0.001f&&middle.x>0&&Math.Abs(middle.z-5)<0.001f,"Recall hand: restrained upward/right arc has no endpoint offset");
        var movedHand=hand+UnityEngine.Vector3.right*2;
        check(RecallReturnPath.Point(origin,movedHand,right,1,1)==movedHand,"Recall hand: moving character updates the endpoint");
        check(RecallReturnPath.Height(1000)<=1.2f&&RecallReturnPath.Height(0)>0,"Recall hand: long-distance curvature remains bounded");
        check(RecallReturnPath.Width(0)==1.2f&&RecallReturnPath.Width(1000)==3f,
            "Recall arc: visible lateral bend is bounded at both short and long ranges");
        var samples=new float[33];var width=RecallReturnPath.Width(10);
        var length=RecallReturnPath.Measure(origin,hand,right,0.3f,width,samples);
        check(length>10&&RecallReturnPath.Parameter(0,samples)==0&&Math.Abs(RecallReturnPath.Parameter(1,samples)-1)<0.0001f,
            "Recall arc: distance mapping includes the curved path and retains exact endpoints");
        var pathPosition=origin;var maximumSide=0f;
        for(var traveled=1f;traveled<=length+1;traveled++)
        {
            var parameter=RecallReturnPath.Parameter(Math.Min(1,traveled/length),samples);
            var waypoint=RecallReturnPath.Point(origin,hand,right,parameter,0.3f,width);
            var next=UnityEngine.Vector3.MoveTowards(pathPosition,waypoint,1);
            check(UnityEngine.Vector3.Distance(pathPosition,next)<=1.0001f,"Recall arc: physical following retains 50m/s at a 0.02-second step");
            maximumSide=Math.Max(maximumSide,next.x);pathPosition=next;
        }
        check(maximumSide>2,"Recall arc: actual bounded physics steps preserve a conspicuous side sweep, not only the abstract curve");
        var bend=RecallReturnPath.BendDirection(origin,hand,hand.normalized);
        check(bend.sqrMagnitude>0.9f&&Math.Abs(UnityEngine.Vector3.Dot(bend,hand.normalized))<0.001f,
            "Recall arc: a return parallel to player right still has a perpendicular bend");
        check(RecallReturnPath.CanEquip(true,true,true,true,true,true),"Recall hand: committed original in inventory may fill a free right hand");
        for(var missing=0;missing<6;missing++)
            check(!RecallReturnPath.CanEquip(missing!=0,missing!=1,missing!=2,missing!=3,missing!=4,missing!=5),
                "Recall hand: failed recovery/death/item moved/occupied hand/left conflict/unsupported type blocks automatic equip "+missing);
        var dropOnce = new RecallState();
        check(dropOnce.TryBeginDrop() && !dropOnce.TryBeginDrop(), "Recall: native item respawn is reserved once before callback, including reentry");
        check(dropOnce.MoveTo(RecallPhase.Landed) && !dropOnce.TryBeginDrop(), "Recall: TTL after landing cannot respawn a second world weapon");
        check(dropOnce.MoveTo(RecallPhase.Returning) && dropOnce.MoveTo(RecallPhase.Recovered) && !dropOnce.TryBeginDrop(),
            "Recall: recovered weapon cannot be duplicated by a late projectile callback");
        var ambiguousDrop = new RecallState(); ambiguousDrop.TryBeginDrop();
        check(!ambiguousDrop.TryBeginDrop(), "Recall: ambiguous native drop failure is never retried as another weapon");
        var cancelledDrop = new RecallState(); cancelledDrop.MoveTo(RecallPhase.Cancelled);
        check(!cancelledDrop.TryBeginDrop(), "Recall: cancelled throw cannot start item creation");
        check(RecallRules.CanRetain(true,true,true,RecallPhase.Thrown) && RecallRules.CanRetain(true,true,true,RecallPhase.Returning),
            "Recall: authorized projectile and returning item can remain instantiated");
        check(!RecallRules.CanRetain(false,true,true,RecallPhase.Thrown) && !RecallRules.CanRetain(true,false,true,RecallPhase.Thrown)
            && !RecallRules.CanRetain(true,true,false,RecallPhase.Thrown), "Recall: foreign owner, world transition or unavailable effect releases retention");
        check(!RecallRules.CanRetain(true,true,true,RecallPhase.Recovered) && !RecallRules.CanRetain(true,true,true,RecallPhase.Cancelled),
            "Recall: completed and cancelled records cannot pin world objects");
        check(!RecallRules.EndOutbound(false,1.99f) && RecallRules.EndOutbound(false,2f) && RecallRules.EndOutbound(true,0),
            "Recall: outbound completion occurs at zone exit or two seconds stalled, never for normal flight");
        check(RecallRules.StalledSeconds(1,0,0.1f)==1.1f && RecallRules.StalledSeconds(1,0.1f,0.1f)==0,
            "Recall: actual movement resets outbound stall timer");
        check(!RecallRules.CanChangeOwner(10,20,106,100) && !RecallRules.CanChangeOwner(10,0,106,100),
            "Recall: live lease prevents reassignment or orphaning of an owned weapon");
        check(RecallRules.CanChangeOwner(10,10,106,100) && RecallRules.CanChangeOwner(0,20,106,100),
            "Recall: same-owner updates and genuinely orphaned objects remain assignable");
        check(RecallRules.CanChangeOwner(10,20,106,106) && RecallRules.CanChangeOwner(10,20,0,100),
            "Recall: expired or absent lease never blocks ownership; disconnect cannot leave a permanent lock");
        check(RecallRules.RestoreScheduledExpiry(true,false,RecallPhase.Thrown)
            && RecallRules.RestoreScheduledExpiry(true,false,RecallPhase.Cancelled), "Recall: cancellation restores a scheduled TTL before any item respawn");
        check(!RecallRules.RestoreScheduledExpiry(false,false,RecallPhase.Thrown)
            && !RecallRules.RestoreScheduledExpiry(true,true,RecallPhase.Thrown)
            && !RecallRules.RestoreScheduledExpiry(true,false,RecallPhase.Landed), "Recall: completed or ambiguous drop is not rearmed by cleanup");
        var watch = new RecallMovementWatch();
        var stationary = new UnityEngine.Vector3(10000, 50, -10000);
        check(!watch.NeedsCorrection(stationary, 0.1f), "Recall: movement watchdog first observes actual pose");
        check(!watch.NeedsCorrection(stationary, 0.1f) && !watch.NeedsCorrection(stationary, 0.1f)
            && watch.NeedsCorrection(stationary, 0.1f), "Recall: stalled physics receives bounded correction after a quarter second");
        check(!watch.NeedsCorrection(stationary + UnityEngine.Vector3.right, 0.1f), "Recall: resumed movement clears stall detection");
        foreach (var distance in new[] { 100f, 1000f, 10000f })
        {
            var position = new UnityEngine.Vector3(distance,0,0);
            var ticks = (int)(distance / (50f * 0.02f));
            for (var i=0;i<ticks;i++) position=UnityEngine.Vector3.MoveTowards(position,UnityEngine.Vector3.zero,50f*0.02f);
            check(position.sqrMagnitude < 0.001f, "Recall: collision-free travel math has no range cap at distance " + distance);
        }
        var data = new PlayerSorceryData { version = 3 };
        check(!RecallRules.Available(null) && !RecallRules.Available(data), "Recall: absent/unawakened character rejected");
        SorceryProgression.FirstAwakening(data);
        check(!RecallRules.Available(data), "Recall: awakening alone grants no Telekinesis or Recall");
        SorceryProgression.Learn(data, AbilityIds.Telekinesis);
        SorceryProgression.Assign(data, 1, AbilityIds.Telekinesis);
        check(!RecallRules.Available(data), "Recall: learned and assigned ability does not grant modifier");
        check(SorceryProgression.LearnModifier(data, AbilityIds.Telekinesis, ModifierIds.Recall)
            && !SorceryProgression.LearnModifier(data, AbilityIds.Telekinesis, ModifierIds.Recall), "Recall: learning is idempotent");
        check(!RecallRules.Available(data), "Recall: learned modifier initially OFF");
        SorceryProgression.SetParameter(data, AbilityIds.Telekinesis, ModifierIds.Recall, true);
        check(RecallRules.Available(data), "Recall: all progression gates grant availability");
        foreach (var gate in new[] { "awakening", "ability", "slot", "learned", "enabled" })
        {
            var copy = SorceryDataCodec.Copy(data);
            if (gate == "awakening") copy.FirstAwakeningCompleted = false;
            if (gate == "ability") copy.learnedAbilities.Clear();
            if (gate == "slot") copy.slots.Clear();
            if (gate == "learned") copy.learnedModifiers.Clear();
            if (gate == "enabled") SorceryProgression.SetParameter(copy, AbilityIds.Telekinesis, ModifierIds.Recall, false);
            check(!RecallRules.Available(copy), "Recall: required gate cannot be bypassed: " + gate);
        }
        SorceryProgression.AddSlot(data); SorceryProgression.Learn(data, AbilityIds.Shift);
        SorceryProgression.Assign(data, 2, AbilityIds.Shift); data.activeSlot = 2;
        SorceryProgression.SetMarkVisible(data, false);
        check(RecallRules.Available(data) && SorceryProgression.Selected(data) == AbilityIds.Shift,
            "Recall: selected Shift and hidden Mark do not gate passive gameplay");
        check(RecallRules.Available(SorceryDataCodec.Copy(data)), "Recall: enabled state survives production codec");
        SorceryProgression.SetParameter(data, AbilityIds.Telekinesis, ModifierIds.Recall, false);
        check(!RecallRules.Available(SorceryDataCodec.Copy(data)), "Recall: disabled state survives production codec");
        foreach (var sample in new[] { (100f, 0f, 90f), (100f, 30f, 60f), (100f,20f,70f), (40f,30f,0f) })
        {
            var result = RecallRules.Reserve(sample.Item1 - sample.Item2, 10, true, out var active);
            check(active && result == sample.Item3, "Recall: reserve follows defensive priority for base=" + sample.Item1 + " defensive=" + sample.Item2);
        }
        check(RecallRules.Reserve(9,10,true,out var insufficient)==9 && !insufficient,
            "Recall: insufficient remaining maximum preserves enabled state without negative Eitr");
        check(RecallRules.Reserve(20,10,false,out var off)==20 && !off, "Recall: disabled reserve changes no maximum");
        check(RecallRules.Reserve(0,0,true,out var free)==0 && free, "Recall: zero reserve supported at zero maximum");
        foreach (var invalid in new[] { float.NaN,float.PositiveInfinity,float.NegativeInfinity,-1f })
            check(!RecallRules.CanReserve(100,invalid), "Recall: invalid reserve rejected: " + invalid);
        check(RecallRules.Reserve(100,10,true,out _)==RecallRules.Reserve(100,10,true,out _), "Recall: fresh base recomputation does not compound reserves");
        check(RecallRules.Removed(false,1,1) && RecallRules.Removed(true,3,2)
            && !RecallRules.Removed(true,1,1) && !RecallRules.Removed(true,3,3), "Recall: original item removal requires absence or exact source stack reduction");
        var first = new RecallState(); var second = new RecallState();
        check(!first.MoveTo(RecallPhase.Returning) && !first.MoveTo(RecallPhase.Recovered), "Recall: no flight or inventory recovery before confirmed native drop");
        check(first.MoveTo(RecallPhase.Landed) && !first.MoveTo(RecallPhase.Landed), "Recall: duplicate landing callback cannot create another return");
        check(first.MoveTo(RecallPhase.Returning) && !first.MoveTo(RecallPhase.Returning), "Recall: one flight per real weapon");
        check(first.MoveTo(RecallPhase.Recovered), "Recall: confirmed return reaches terminal recovered state");
        foreach (RecallPhase phase in Enum.GetValues(typeof(RecallPhase))) check(!first.MoveTo(phase), "Recall: recovered throw cannot restart as " + phase);
        check(second.Phase==RecallPhase.Thrown, "Recall: identical weapons have independent state");
        foreach(var phase in new[] { RecallPhase.Thrown,RecallPhase.Landed,RecallPhase.Returning })
        {
            var state=new RecallState(); if(phase!=RecallPhase.Thrown)state.MoveTo(RecallPhase.Landed); if(phase==RecallPhase.Returning)state.MoveTo(RecallPhase.Returning);
            check(state.MoveTo(RecallPhase.Cancelled) && !state.MoveTo(RecallPhase.Recovered), "Recall: cancelled/dead/disconnected item cannot later be recovered from " + phase);
        }
        var assembly=typeof(RecallRules).Assembly;
        var original = new ItemDrop.ItemData { m_quality=3, m_durability=73.25f, m_variant=2, m_crafterName="Recall test", m_stack=1 };
        original.m_customData["external_enchantment"]="untouched";
        var receipt=original.Clone(); receipt.m_stack=0;
        check(original.m_stack==1 && receipt.m_stack==0, "Recall: native zero-count world receipt does not consume the inventory reference");
        check(receipt.m_quality==3 && receipt.m_durability==73.25f && receipt.m_variant==2 && receipt.m_crafterName=="Recall test",
            "Recall: native clone preserves quality, durability, variant and crafter");
        receipt.m_customData["receipt_test"]="separate";
        check(original.m_customData["external_enchantment"]=="untouched" && !original.m_customData.ContainsKey("receipt_test"),
            "Recall: unknown enchantment data survives and receipt custom data is independent");
        using var native=ModuleDefinition.ReadModule(typeof(Player).Assembly.Location);
        var removeObjects = native.Types.Single(t=>t.Name=="ZNetScene").Methods.Single(m=>m.Name=="RemoveObjects");
        check(removeObjects.Parameters.Count==2 && removeObjects.Parameters[0].Name=="currentNearObjects"
            && removeObjects.Parameters[0].ParameterType.FullName=="System.Collections.Generic.List`1<ZDO>",
            "Recall: native unload retention hook has verified near-object list signature");
        check(removeObjects.Body.Instructions.Any(i=>i.Operand is MethodReference m && m.Name=="DestroyZDO"),
            "Recall: native unload can destroy owned nonpersistent projectile ZDOs");
        var nativeFixed = native.Types.Single(t=>t.Name=="Projectile").Methods.Single(m=>m.Name=="FixedUpdate");
        check(nativeFixed.Body.Instructions.Any(i=>i.Operand is FieldReference f && f.Name=="m_spawnOnTtl")
            &&nativeFixed.Body.Instructions.Any(i=>i.Operand is MethodReference m && m.Name=="SpawnOnHit"),
            "Recall: installed native TTL completion routes through the existing item-respawn method");
        var spawn=native.Types.Single(t=>t.Name=="Projectile").Methods.Single(m=>m.Name=="SpawnOnHit");
        check(spawn.Body.Instructions.Count(i=>i.Operand is MethodReference m && m.DeclaringType.Name=="ItemDrop" && m.Name=="DropItem")==1,
            "Recall: installed native SpawnOnHit has one exact item respawn call");
        check(native.Types.Single(t=>t.Name=="ItemDrop").Methods.Any(m=>m.Name=="Start"), "Recall: inspected ItemDrop.Start visual lifecycle exists");
        var receiveZdo=native.Types.Single(t=>t.Name=="ZDOMan").Methods.Single(m=>m.Name=="RPC_ZDOData");
        var receiveCalls=receiveZdo.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(receiveCalls,m=>m.Name=="SetOwnerInternal")<Array.FindIndex(receiveCalls,m=>m.Name=="Deserialize")
            &&receiveCalls.Any(m=>m.Name=="Deserialize"),"Recall final: native network reception sets owner before deserializing object markers");
        var createObject=native.Types.Single(t=>t.Name=="ZNetScene").Methods.Single(m=>m.Name=="CreateObject");
        check(createObject.Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="m_initZDO")
            &&createObject.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="Instantiate"),
            "Recall final: native streaming creates instance from existing ZDO, permitting late Start registration without old RPC");
        using var module=ModuleDefinition.ReadModule(assembly.Location);
        var tracking = module.Types.Single(t=>t.Name=="RecallWorldTracking");
        var trackingCalls = tracking.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(!trackingCalls.Any(m=>m.Name is "DropItem" or "Instantiate" or "CreateObject" or "AddItem"),
            "Recall: world retention cannot fabricate a weapon, inventory copy, or replacement scene object");
        check(!trackingCalls.Any(m=>m.Name.StartsWith("FindObjects",StringComparison.Ordinal)),
            "Recall: retention uses only its registered objects, not scene-wide searches");
        var dropWrapper = module.Types.Single(t=>t.Name=="RecallHooks").Methods.Single(m=>m.Name=="Drop");
        var wrapperCalls = dropWrapper.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(wrapperCalls.Any(m=>m.DeclaringType.Name=="RecallDropAttempt"&&m.Name=="Execute"),
            "Recall: compiled native respawn wrapper uses the guarded once-only attempt");
        var attempt=module.Types.Single(t=>t.Name=="RecallDropAttempt").Methods.Single(m=>m.Name=="Execute");
        check(attempt.Body.ExceptionHandlers.Any(h=>h.HandlerType==Mono.Cecil.Cil.ExceptionHandlerType.Finally)
            &&attempt.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="TryBeginDrop"),
            "Recall: native creation is protected by reservation and unconditional finally cleanup");
        var flightTick=module.Types.Single(t=>t.Name=="RecallFlight").Methods.Single(m=>m.Name=="Tick");
        var movementCalls=flightTick.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(movementCalls.Any(m=>m.DeclaringType.FullName=="UnityEngine.Rigidbody" && m.Name=="MovePosition")
            &&movementCalls.Any(m=>m.DeclaringType.FullName=="UnityEngine.Rigidbody" && m.Name=="MoveRotation"),
            "Recall: returning weapon schedules position and rotation through the same Rigidbody physics pose");
        check(!movementCalls.Any(m=>m.DeclaringType.FullName=="UnityEngine.Transform" && (m.Name=="set_position"||m.Name=="set_rotation"))
            &&!movementCalls.Any(m=>m.DeclaringType.FullName=="UnityEngine.Rigidbody" && m.Name=="set_position"),
            "Recall: return tick cannot mix Transform writes with Rigidbody position teleports");
        foreach(var type in module.Types.Where(t=>t.Name.StartsWith("Recall",StringComparison.Ordinal)))
        {
            check(!type.CustomAttributes.Any(a=>a.AttributeType.FullName=="HarmonyLib.HarmonyPatch"), "Recall: optional type excluded from global PatchAll: " + type.Name);
            check(!type.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand is MethodReference m && (m.Name=="UseEitr" || m.Name=="Damage" || m.Name=="RaiseSkill")),
                "Recall: compiled feature invokes no Eitr debit, damage or direct RaiseSkill: " + type.Name);
        }
        var root=new DirectoryInfo(AppContext.BaseDirectory); while(root!=null&&!File.Exists(Path.Combine(root.FullName,"ReddeqsUtilitySorcery.csproj"))) root=root.Parent;
        if(root==null)throw new InvalidOperationException("Repository root missing");
        var config=new ConfigFile(Path.Combine(root.FullName,".tools","recall-check.cfg"),false){SaveOnConfigSet=false};
        Activator.CreateInstance(assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.RecallConfig",true),BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{config},null);
        check(config["Recall","EitrReserve"].DefaultValue.Equals(10f)&&config["Recall","UnlockCost"].DefaultValue.Equals(5)
            &&config["Recall","ReturnDelay"].DefaultValue.Equals(0.5f)&&config["Recall","ReturnSpeedAtSkill100"].DefaultValue.Equals(50f)
            &&config["Recall","CatchDistance"].DefaultValue.Equals(1.5f), "Recall: approved balance is bound in real config");
        var loader=assembly.GetType("ReddeqsUtilitySorcery.UI.TranceAssetRegistry",true).GetMethod("ReadAssetBytes",BindingFlags.Static|BindingFlags.NonPublic);
        var png=File.ReadAllBytes(Path.Combine(root.FullName,"assets/ui/trance/modifiers/telekinesis/recall.png"));
        foreach(var folder in new[]{"assets/ui/trance",".tools/missing-recall-assets"})
            check(((byte[])loader.Invoke(null,new object[]{Path.Combine(root.FullName,folder),"modifiers/telekinesis/recall.png","ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.recall.png"})).SequenceEqual(png), "Recall: actual icon loader resolves " + folder);
    }
}
