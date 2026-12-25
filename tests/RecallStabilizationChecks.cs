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
        check(marker.CharacterAuthorized(true,true,ZDOID.None,default,now),"Recall final: loaded verified character authorizes lease");
        check(marker.CharacterAuthorized(false,false,character,default,now),"Recall final: authenticated peer identity works without character ZDO");
        check(!marker.CharacterAuthorized(false,false,ZDOID.None,default,now),"Recall final: arbitrary marker without peer or earlier proof is rejected");
        check(marker.CharacterAuthorized(false,false,ZDOID.None,marker,now),"Recall final: temporary missing ZDO retains earlier bounded identity proof");
        check(!marker.CharacterAuthorized(false,false,ZDOID.None,marker,marker.Until),"Recall final: cached identity expires even if marker keeps renewing");
        check(!marker.CharacterAuthorized(true,false,character,marker,now),"Recall final: present but conflicting character overrides cached/peer proof");
        var changedThrow=new RecallLeaseMarker(Guid.NewGuid(),target,character,10,123,marker.Kind,marker.Until);
        check(!changedThrow.CharacterAuthorized(false,false,ZDOID.None,marker,now),"Recall final: cached authorization cannot cross throws");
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
        DropAttempts(check);
        VisualQueue(check);
        TransactionFaults(check);
        InventoryContexts(check);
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
        // Weapon launch owns the shared Impulse/Recall transpiler; living ragdoll
        // independently installs an attack-cancellation prefix on the same native method.
        var burstSites=all.Where(t=>t.FullName.StartsWith(typeof(RecallRules).Namespace+".",StringComparison.Ordinal))
            .SelectMany(t=>t.Methods).Where(m=>m.HasBody)
            .SelectMany(m=>m.Body.Instructions.Where(i=>i.Operand is string s&&s=="FireProjectileBurst").Select(_=>m))
            .ToArray();
        check(burstSites.Count(m=>m.DeclaringType.Name=="WeaponProjectileLaunch"&&m.Name==".ctor")==1,
            "Recall stabilization: exactly one shared weapon-launch FireProjectileBurst integration point");
        check(burstSites.Count(m=>m.DeclaringType.Name=="LivingRagdollAttackHooks"&&m.Name=="Install")==1
            &&burstSites.Length==2,
            "Recall stabilization: only the shared weapon launch and independent ragdoll cancellation reference FireProjectileBurst");
        var launch=all.Single(t=>t.Name=="WeaponProjectileLaunch");
        var launchHook=burstSites.Single(m=>m.DeclaringType.Name=="WeaponProjectileLaunch");
        var cancelHook=burstSites.Single(m=>m.DeclaringType.Name=="LivingRagdollAttackHooks");
        check(launchHook.Body.Instructions.Any(i=>i.Operand is string s&&s=="Transpiler")
            &&launchHook.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="Harmony"&&m.Name=="Patch"),
            "Recall stabilization: weapon launch installs its explicit transpiler");
        check(cancelHook.Body.Instructions.Any(i=>i.Operand is string s&&s=="AllowAttack")
            &&cancelHook.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="Harmony"&&m.Name=="Patch"),
            "Recall stabilization: ragdoll installs its separate attack guard");
        var dispatch=launch.Methods.Single(m=>m.Name=="SetupWeaponProjectile");
        var dispatchCalls=dispatch.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(dispatchCalls.Count(m=>m.DeclaringType.Name=="ImpulseService"&&m.Name=="TryEnhance")==1
            &&dispatchCalls.Count(m=>m.DeclaringType.Name=="RecallService"&&m.Name=="Observe")==1,
            "Recall stabilization: one shared projectile dispatch calls Impulse and Recall once each");
        var transferType=all.Single(t=>t.Name=="RecallTransfer");
        var transferCalls=Flatten(transferType).SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(transferCalls.Any(m=>m.DeclaringType.Name=="Inventory"&&m.Name=="AddItem"&&m.Parameters.Count==2&&m.Parameters[1].ParameterType.Name=="Vector2i"),
            "Recall stabilization: actual transfer uses native AddItem(ItemData, slot)");
        check(!transferCalls.Any(m=>m.Name=="Add"&&m.DeclaringType.FullName.StartsWith("System.Collections.Generic.List`1<ItemDrop/ItemData>",StringComparison.Ordinal)),
            "Recall stabilization: inventory transfer no longer appends to the native inventory list manually");
        check(!transferCalls.Any(m=>m.DeclaringType.Name=="AccessTools"),"Recall stabilization: no private Changed delegate initializer remains in transfer");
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
        var received=all.Single(t=>t.Name=="RecallHooks").Methods.Single(m=>m.Name=="NetworkDataReceived");
        check(received.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RecallVfxNotifications"&&m.Name=="NetworkDataReceived")
            &&recallInstall.Body.Instructions.Any(i=>i.Operand is string s&&s=="Deserialize"),
            "Recall final: compiled installer observes native ZDO reception, not only one-shot RPC/Start");
        var visualReceived=all.Single(t=>t.Name=="RecallVfxNotifications").Methods.Single(m=>m.Name=="NetworkDataReceived");
        check(visualReceived.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="Read")
            &&visualReceived.Body.ExceptionHandlers.Any(),"Recall final: late network visual event validates marker and isolates failures");
        var leaseRead=all.Single(t=>t.Name=="RecallLease").Methods.Single(m=>m.Name=="Read");
        check(leaseRead.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="GetPeer")
            &&leaseRead.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="CharacterAuthorized"),
            "Recall final: actual ownership guard uses native peer identity/bounded earlier proof when character ZDO is absent");
        var visualDestroy=all.Single(t=>t.Name=="RecallItemVfx").Methods.Single(m=>m.Name=="OnDestroy");
        check(visualDestroy.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="Release"),
            "Recall final: visual component destruction releases glow and thread ownership");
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
            var uncertain=mode=="throw-before";
            check(reservedBeforeInsert&&result==committed&&(inventory||moved)==committed&&world==(mode=="reject")
                &&restored==(mode=="reject"?1:0)&&finished==(committed?1:0),"Recall stabilization: one independent item representation after "+mode);
            if(mode.StartsWith("throw",StringComparison.Ordinal)||mode=="delete-fails"||mode=="moved-then-throw")check(errors==(uncertain?2:1),"Recall stabilization: failures and unknown outcomes logged for "+mode);
        }
    }
    private static void DropAttempts(Action<bool,string> check)
    {
        foreach(var mode in new[]{"success","null","before","partial","observe","logger","release"})
        {
            var state=new RecallState(); var creates=0; var releases=0; var observed=0; var errors=0; object spawned=null;
            var nativeError=new InvalidOperationException("native"); Exception caught=null;
            object Create()
            {
                creates++;
                var nested=RecallDropAttempt.Execute(state,()=>{creates++;return new object();},_=>{},()=>releases++,_=>{});
                check(nested==null&&releases==0,"Recall final: nested drop neither creates nor releases outer operation: "+mode);
                if(mode=="before"||mode=="logger")throw nativeError;
                if(mode!="null")spawned=new object();
                if(mode=="partial")throw nativeError;
                return spawned;
            }
            object result=null;
            try { result=RecallDropAttempt.Execute(state,Create,_=>{observed++;if(mode=="observe")throw new Exception("observer");},()=>{releases++;if(mode=="release")throw new Exception("cleanup");},e=>{errors++;if(mode=="logger")throw new Exception("logger");}); }
            catch(Exception e){caught=e;}
            check(creates==1&&releases==1&&state.DropAttempted,"Recall final: native attempt/cleanup exactly once: "+mode);
            check(RecallDropAttempt.Execute(state,()=>{creates++;return new object();},_=>{},()=>releases++,_=>{})==null
                &&creates==1&&releases==1,"Recall final: repeated/ambiguous drop cannot create or release again: "+mode);
            var failed=mode=="before"||mode=="partial"||mode=="logger";
            check(failed?ReferenceEquals(caught,nativeError):caught==null&&ReferenceEquals(result,spawned),"Recall final: native result/error preserved: "+mode);
            check(observed==(failed?0:1)&&errors==(failed||mode=="observe"||mode=="release"?1:0),"Recall final: failures logged and observe only after native completion: "+mode);
        }
        var vanilla=new object(); var nativeCalls=0;
        check(ReferenceEquals(vanilla,RecallDropAttempt.Execute<object>(null,()=>{nativeCalls++;return vanilla;},_=>throw new Exception(),()=>throw new Exception(),_=>{}))&&nativeCalls==1,
            "Recall final: unrelated vanilla drop preserves result without Recall callbacks");
    }
    private static void VisualQueue(Action<bool,string> check)
    {
        foreach(var mode in new[]{"rpc-first","item-first","late-marker","late-join","reload","finished"})
        {
            var queue=new RecallVisualQueue(); var id=new ZDOID(10,7); var ready=false; var count=0;
            queue.Announce(id,10,0);
            queue.Poll(0.1f,(_,sender)=>{if(!ready)return false;count++;return true;});
            check(queue.Count==1&&count==0,"Recall final: specific visual ID waits without adding ordinary item observers: "+mode);
            ready=mode!="finished";
            queue.Poll(0.2f,(_,sender)=>{if(!ready||sender!=10)return false;count++;return true;});
            if(!ready)queue.Poll(3,(_,__)=>throw new Exception("expired record must not attach"));
            check(queue.Count==0&&count==(ready?1:0),"Recall final: delayed visual attaches once or expires without effects: "+mode);
            queue.Clear();check(queue.Count==0,"Recall final: visual world cleanup empties queue: "+mode);
        }
        var bounded=new RecallVisualQueue();
        for(uint i=1;i<=256;i++)bounded.Announce(new ZDOID(10,i),10,0);
        check(bounded.Count==128,"Recall final: delayed visual queue bounded to 128 exact IDs");
        bounded.Poll(3,(_,__)=>throw new Exception());check(bounded.Count==0,"Recall final: bounded queue expires without scanning scene");
    }
    private static void TransactionFaults(Action<bool,string> check)
    {
        foreach(var stage in new[]{"reserve","insert","contains","restore","finish","report","receipt","quarantine"})
        {
            var restored=0;var finished=0;var uncertain=0;var errors=0;var inserted=false;
            var result=RecallTransferTransaction.Execute(
                ()=>{if(stage=="reserve")throw new Exception(stage);},
                ()=>{if(stage=="insert"||stage=="report")throw new Exception(stage);inserted=stage=="finish"||stage=="receipt";return stage=="finish";},
                ()=>{if(stage=="contains"||stage=="quarantine")throw new Exception(stage);return inserted;},
                ()=>{restored++;if(stage=="restore")throw new Exception(stage);},
                ()=>{finished++;if(stage=="finish")throw new Exception(stage);},
                _=>{errors++;if(stage=="report")throw new Exception("broken logger");},
                ()=>{uncertain++;if(stage=="quarantine")throw new Exception(stage);},
                ()=>{if(stage=="receipt")throw new Exception(stage);return false;});
            var committed=stage=="finish"||stage=="receipt";
            var unknown=stage=="insert"||stage=="report"||stage=="contains"||stage=="quarantine";
            check(result==committed&&finished==(committed?1:0)&&restored==(!committed&&!unknown?1:0)
                &&uncertain==(unknown||stage=="restore"?1:0)&&errors>0,"Recall final: safe outcome with exception in "+stage);
        }
        var calls=0;var restore=0;var finish=0;
        check(RecallTransferTransaction.Execute(()=>{},()=>throw new Exception("post-insert"),()=>throw new Exception("probe"),()=>restore++,()=>finish++,_=>calls++,null,()=>true)
            &&restore==0&&finish==1,"Recall final: latched native receipt proves commit despite thrown insertion/probe");
    }
    private static void InventoryContexts(Action<bool,string> check)
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var transfer=typeof(RecallRules).Assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.RecallTransfer",true);
        var receiptType=transfer.GetNestedType("InsertReceipt",System.Reflection.BindingFlags.NonPublic);
        var nativeInsert=transfer.GetMethod("NativeInsert",flags);
        var record=transfer.GetMethod("RecordNativeCommit",flags);
        var active=transfer.GetField("activeInsertion",flags);
        object Receipt(Inventory inventory,ItemDrop.ItemData item)
        {
            var r=Activator.CreateInstance(receiptType,true);
            receiptType.GetField("Inventory",flags).SetValue(r,inventory);
            receiptType.GetField("Item",flags).SetValue(r,item);
            return r;
        }
        var outerInventory=new Inventory("Recall outer",null,2,2);
        var innerInventory=new Inventory("Recall inner",null,2,2);
        var original=new ItemDrop.ItemData{m_stack=1,m_quality=4,m_durability=91.25f,m_variant=2};
        original.m_shared=new ItemDrop.ItemData.SharedData{m_name="Recall test",m_maxStackSize=1};
        original.m_customData["enchantment"]="preserved";
        var innerItem=new ItemDrop.ItemData{m_stack=1,m_shared=original.m_shared,m_quality=4,m_durability=91.25f,m_variant=2};
        var outer=Receipt(outerInventory,original);var inner=Receipt(innerInventory,innerItem);
        var callbackError=new InvalidOperationException("native inventory callback");
        // Exercise real native AddItem and callbacks. Invoke the production receipt
        // handler explicitly; Harmony installation itself is verified separately in IL.
        innerInventory.m_onChanged=()=>record.Invoke(null,new object[]{innerInventory});
        outerInventory.m_onChanged=()=>
        {
            record.Invoke(null,new object[]{outerInventory});
            nativeInsert.Invoke(null,new object[]{inner,new Vector2i(0,0)});
            check(ReferenceEquals(active.GetValue(null),outer),"Recall final: nested native Inventory.AddItem restores outer thread context");
            outerInventory.GetAllItems().Remove(original);
            innerInventory.GetAllItems().Add(original);
            throw callbackError;
        };
        Exception caught=null;
        try { nativeInsert.Invoke(null,new object[]{outer,new Vector2i(0,0)}); }
        catch(System.Reflection.TargetInvocationException e){caught=e.InnerException;}
        check(ReferenceEquals(caught,callbackError)&&active.GetValue(null)==null,"Recall final: native callback throw restores empty thread context");
        check((bool)receiptType.GetField("Committed",flags).GetValue(outer)&&(bool)receiptType.GetField("Committed",flags).GetValue(inner),
            "Recall final: nested actual inventories independently latch exact-reference receipts");
        check(!outerInventory.GetAllItems().Contains(original)&&innerInventory.GetAllItems().Contains(original)
            &&original.m_quality==4&&original.m_durability==91.25f&&original.m_variant==2&&original.m_customData["enchantment"]=="preserved",
            "Recall final: moved original retains quality/durability/custom data after native callback failure");
    }
}
