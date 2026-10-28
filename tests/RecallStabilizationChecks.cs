using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class RecallStabilizationChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var now=TimeSpan.FromSeconds(100).Ticks;
        var target=new ZDOID(10,1); var character=new ZDOID(10,2);
        var marker=new RecallLeaseMarker(Guid.NewGuid(),target,character,10,123,RecallObjectKind.ReturningItem,now+TimeSpan.FromSeconds(6).Ticks);
        check(RecallLeaseMarker.TryParse(marker.Encode(),out var decoded)&&decoded.Throw==marker.Throw&&decoded.Character==character
            &&decoded.BoundTo(target,10,123,now),"Recall stabilization: versioned marker roundtrips and binds exact object/owner/caster/prefab");
        check(!decoded.BoundTo(new ZDOID(10,3),10,123,now),"Recall stabilization: copied marker on another ZDO cannot authorize ownership blocking");
        check(!decoded.BoundTo(target,20,123,now)&&!decoded.BoundTo(target,10,999,now),"Recall stabilization: changed owner or prefab invalidates marker");
        check(!decoded.BoundTo(target,10,123,decoded.Until),"Recall stabilization: lease expires at exact boundary");
        var unbounded=new RecallLeaseMarker(marker.Throw,target,character,10,123,RecallObjectKind.ReturningItem,long.MaxValue);
        check(!unbounded.BoundTo(target,10,123,now),"Recall stabilization: forged infinite lease is rejected");
        foreach(var invalid in new[]{"", "1|broken",marker.Encode().Replace("1|","2|"), new string('x',513)})
            check(!RecallLeaseMarker.TryParse(invalid,out _),"Recall stabilization: malformed/unknown/oversized marker is rejected");
        var noCharacter=new RecallLeaseMarker(marker.Throw,target,ZDOID.None,10,123,RecallObjectKind.ReturningItem,marker.Until);
        check(!noCharacter.BoundTo(target,10,123,now),"Recall stabilization: missing caster cannot identify a Recall object");
        for(var tk=0;tk<2;tk++)for(var transfer=0;transfer<2;transfer++)for(var recall=0;recall<2;recall++)
        {
            var expected=tk==1 ? transfer==1 : recall==0;
            check(SorceryOwnershipRules.Allow(10,20,tk==1,transfer==1,recall==1)==expected,
                "Recall stabilization: one ownership decision; TK="+tk+" authorized="+transfer+" Recall="+recall);
        }
        check(SorceryOwnershipRules.Allow(10,10,true,false,true),"Recall stabilization: same owner remains legal with both leases");
        check(SorceryOwnershipRules.Allow(0,20,false,false,true),"Recall stabilization: real orphan can acquire a new owner");
        check(!SorceryOwnershipRules.Allow(10,20,false,true,true),"Recall stabilization: ChangingOwner cannot bypass Recall on an unrelated object");
        Transactions(check);
        using var module=ModuleDefinition.ReadModule(typeof(RecallRules).Assembly.Location);
        var all=module.Types.SelectMany(Flatten).ToArray();
        var ownerPatches=all.SelectMany(t=>t.CustomAttributes).Count(a=>a.AttributeType.FullName=="HarmonyLib.HarmonyPatch"
            &&a.ConstructorArguments.Count>=2&&a.ConstructorArguments[0].Value is TypeReference type&&type.FullName=="ZDO"
            &&a.ConstructorArguments[1].Value is string name&&name=="SetOwner");
        check(ownerPatches==1,"Recall stabilization: compiled assembly has one shared ZDO.SetOwner patch");
        var recallInstall=all.Single(t=>t.Name=="RecallHooks").Methods.Single(m=>m.Name=="Install");
        check(!recallInstall.Body.Instructions.Any(i=>i.Operand is string s&&s=="SetOwner"),"Recall stabilization: optional Recall installer adds no competing ownership patch");
        var readiness=all.Single(t=>t.Name=="RecallService").Methods.Single(m=>m.Name=="get_Ready");
        check(!readiness.Body.Instructions.Any(i=>i.Operand is MemberReference r&&r.DeclaringType?.Name=="ImpulseService")
            &&readiness.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="WeaponProjectileLaunch"),
            "Recall stabilization: Recall readiness depends on shared launch, not mutable Impulse service");
        check(all.SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Count(i=>i.Operand is string s&&s=="FireProjectileBurst")==1,
            "Recall stabilization: exactly one shared FireProjectileBurst integration point");
        var transferType=all.Single(t=>t.Name=="RecallTransfer");
        var transferCalls=Flatten(transferType).SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(transferCalls.Any(m=>m.DeclaringType.Name=="Inventory"&&m.Name=="AddItem"&&m.Parameters.Count==2&&m.Parameters[1].ParameterType.Name=="Vector2i"),
            "Recall stabilization: actual transfer uses native AddItem(ItemData, slot)");
        check(!transferCalls.Any(m=>m.Name=="Add"&&m.DeclaringType.FullName.StartsWith("System.Collections.Generic.List",StringComparison.Ordinal)),
            "Recall stabilization: inventory transfer no longer appends to the native inventory list manually");
        check(!transferType.Methods.Any(m=>m.IsConstructor&&m.IsStatic),"Recall stabilization: no private Changed delegate initializer remains in transfer");
        var receipt=transferType.Methods.Single(m=>m.Name=="RecordNativeCommit");
        check(transferType.Fields.Single(f=>f.Name=="activeInsertion").CustomAttributes.Any(a=>a.AttributeType.FullName=="System.ThreadStaticAttribute")
            &&receipt.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="ContainsExact"),
            "Recall stabilization: callback receipt is thread-scoped and requires the original reference");
        var started=all.Single(t=>t.Name=="RecallHooks").Methods.Single(m=>m.Name=="ItemStarted");
        check(!started.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="AddComponent"),
            "Recall stabilization: ordinary ItemDrop.Start never creates an observer directly");
        var attach=all.Single(t=>t.Name=="RecallVfxNotifications").Methods.Single(m=>m.Name=="Attach");
        var calls=attach.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(calls,m=>m.Name=="ReturningVisual")>=0
            &&Array.FindIndex(calls,m=>m.Name=="ReturningVisual")<Array.FindIndex(calls,m=>m.Name=="AddComponent"),
            "Recall stabilization: visual observer creation is gated by verified returning-object marker");
        check(!all.Single(t=>t.Name=="RecallItemVfx").Fields.Any(f=>f.Name=="deadline"),
            "Recall stabilization: item observers do not wait for ordinary dropped weapons to become Recall");
    }
    private static IEnumerable<TypeDefinition> Flatten(TypeDefinition type)
    { yield return type; foreach(var nested in type.NestedTypes)foreach(var item in Flatten(nested))yield return item; }
    private static void Transactions(Action<bool,string> check)
    {
        foreach(var mode in new[]{"success","reject","throw-before","throw-after","false-after","delete-fails","moved-then-throw"})
        {
            var world=true; var inventory=false; var moved=false; var receipt=false; var restored=0; var finished=0; var errors=0; var reservedBeforeInsert=false;
            var result=RecallTransferTransaction.Execute(()=>world=false,()=>
            {
                reservedBeforeInsert=!world;
                if(mode=="throw-before")throw new InvalidOperationException("native pre-insert failure");
                if(mode=="reject")return false;
                inventory=true;
                receipt=true;
                if(mode=="moved-then-throw") { inventory=false; moved=true; throw new InvalidOperationException("callback moved original before failure"); }
                if(mode=="throw-after")throw new InvalidOperationException("native Changed after insert");
                return mode!="false-after";
            },()=>receipt||inventory,()=>{world=true; restored++;},()=>
            { finished++; if(mode=="delete-fails")throw new InvalidOperationException("delete receipt"); },_=>errors++);
            var committed=mode!="reject"&&mode!="throw-before";
            check(reservedBeforeInsert&&result==committed&&(inventory||moved)==committed&&world==!committed
                &&restored==(committed?0:1)&&finished==(committed?1:0),"Recall stabilization: one independent item representation after "+mode);
            if(mode.StartsWith("throw",StringComparison.Ordinal)||mode=="delete-fails"||mode=="moved-then-throw")check(errors==1,"Recall stabilization: transaction failure logged once for "+mode);
        }
    }
}
