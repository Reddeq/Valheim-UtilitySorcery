using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;

internal static class InventoryQuickThrowChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var success in new[]{false,true})
            foreach(var missing in new[]{false,true})
                foreach(var enabled in new[]{false,true})
                    check(InventoryQuickThrowRules.UseInventory(success,missing,enabled)==(!success&&missing&&enabled),
                        $"Inventory Quick Throw: source selection success={success}, absent={missing}, enabled={enabled}");
        foreach(var size in new[]{(8,4),(10,6),(1,2),(8,1),(0,4),(8,0),(-1,4)})
        {
            var slot=InventoryQuickThrowRules.LastSlot(size.Item1,size.Item2);
            check(size.Item1>0&&size.Item2>1 ? slot.x==size.Item1-1&&slot.y==size.Item2-1 : slot.x==-1,
                "Inventory Quick Throw: dynamic bottom-right cell excludes hotbar-only/invalid inventory "+size);
        }
        check(InventoryQuickThrowRules.Eligible(50,false,false,true,false),"Inventory Quick Throw: material stack is supported");
        check(InventoryQuickThrowRules.Eligible(1,false,false,true,true),"Inventory Quick Throw: single unequipped equipment instance is supported");
        foreach(var type in new[]{ItemDrop.ItemData.ItemType.Material,ItemDrop.ItemData.ItemType.Consumable,ItemDrop.ItemData.ItemType.Ammo,ItemDrop.ItemData.ItemType.AmmoNonEquipable})
        {
            var item=Item(1);item.m_shared.m_itemType=type;
            check(!InventoryQuickThrowRules.Equipment(item),"Inventory Quick Throw: classification excludes consumable/material/ammunition Recall "+type);
        }
        foreach(var type in new[]{ItemDrop.ItemData.ItemType.OneHandedWeapon,ItemDrop.ItemData.ItemType.Shield,ItemDrop.ItemData.ItemType.Tool,ItemDrop.ItemData.ItemType.Chest})
        {
            var item=Item(1);item.m_shared.m_itemType=type;
            check(InventoryQuickThrowRules.Equipment(item),"Inventory Quick Throw: classification includes supported equipment "+type);
        }
        foreach(var settling in new[]{false,true})
            foreach(var receipt in new[]{false,true})
                foreach(var pending in new[]{false,true})
                    check(InventoryQuickThrowRules.Resolved(settling,receipt,pending)==(!pending&&(!settling||receipt)),
                        $"Inventory Quick Throw: authoritative settlement settling={settling}, receipt={receipt}, pending={pending}");
        foreach(var data in new[]{(0,false,false,true,false),(1,true,false,true,true),(1,false,true,true,true),
            (1,false,false,false,true),(2,false,false,true,true)})
            check(!InventoryQuickThrowRules.Eligible(data.Item1,data.Item2,data.Item3,data.Item4,data.Item5),
                "Inventory Quick Throw: invalid/equipped/quest/unsupported/stacked equipment rejected "+data);
        States(check);
        Permits(check);
        NativeRemoval(check);
        SelectedAmmoRemoval(check);
        ShoulderState(check);
        ShoulderGeometry(check);
        Slots(check);
        MainInventoryLayout(check);
        Inspect(check);
        Config(check);
    }
    private static void ShoulderGeometry(Action<bool,string> check)
    {
        check(QuickThrowSpawnGeometry.Yaw("ArrowFlint",global::Skills.SkillType.Bows)==180f
            &&QuickThrowSpawnGeometry.Yaw("BoltIron",global::Skills.SkillType.Crossbows)==180f
            &&QuickThrowSpawnGeometry.Yaw("SpearBronze",global::Skills.SkillType.Spears)==0f
            &&QuickThrowSpawnGeometry.Yaw("CustomJavelin",global::Skills.SkillType.Spears)==0f
            &&QuickThrowSpawnGeometry.Yaw("SpearCustom",global::Skills.SkillType.None)==0f,
            "Inventory Quick Throw: ammunition and spear orientation use distinct profiles");
        for(var i=0;i<QuickThrowSpawnGeometry.CandidateCount;i++)
        {
            var offset=QuickThrowSpawnGeometry.CandidateOffset(i,UnityEngine.Vector3.forward,UnityEngine.Vector3.right);
            check(i==0?offset==UnityEngine.Vector3.zero:offset.sqrMagnitude>0&&offset.sqrMagnitude<=1,
                "Inventory Quick Throw: candidate offsets remain near the shoulder "+i);
        }
    }
    private static void ShoulderState(Action<bool,string> check)
    {
        var id=Guid.NewGuid().ToString("N");var other=Guid.NewGuid().ToString("N");
        const long now=100*TimeSpan.TicksPerSecond;
        var point=new UnityEngine.Vector3(12.5f,-3.75f,100f);
        var record=QuickThrowShoulderState.Encode(id,-123,42,now,point);
        check(QuickThrowShoulderState.TryDecode(record,42,now,out var op,out var hash,out var aim)&&op==id&&hash==-123
            &&aim.HasValue&&aim.Value==point,
            "Inventory Quick Throw: atomic shoulder state round trips signed prefab hash");
        check(!QuickThrowShoulderState.TryDecode(record,43,now,out _,out _,out _)
            &&!QuickThrowShoulderState.TryDecode(record,42,now+QuickThrowShoulderState.Lifetime+1,out _,out _,out _)
            &&!QuickThrowShoulderState.TryDecode(record,42,now-QuickThrowShoulderState.FutureTolerance-1,out _,out _,out _),
            "Inventory Quick Throw: wrong owner, stale heartbeat and future record rejected");
        var legacy=QuickThrowShoulderState.Encode(id,-123,42,now);
        check(QuickThrowShoulderState.TryDecode(legacy,42,now,out _,out _,out var legacyAim)&&!legacyAim.HasValue,
            "Inventory Quick Throw: legacy shoulder records retain fixed orientation");
        check(!QuickThrowShoulderState.TryDecode(legacy+"|NaN|1|2",42,now,out _,out _,out _)
            &&!QuickThrowShoulderState.TryDecode(legacy+"|1|2",42,now,out _,out _,out _),
            "Inventory Quick Throw: invalid aim coordinates rejected");
        check(!QuickThrowShoulderState.AimChanged(point,point+new UnityEngine.Vector3(0.01f,0,0))
            &&QuickThrowShoulderState.AimChanged(point,point+new UnityEngine.Vector3(0.2f,0,0))
            &&QuickThrowShoulderState.AimChanged(null,point),
            "Inventory Quick Throw: aim updates ignore tiny changes and detect new direction");
        check(QuickThrowShoulderState.MatchesOperation(record,id)&&!QuickThrowShoulderState.MatchesOperation(record,other),
            "Inventory Quick Throw: old session cannot clear a newer shoulder operation");
        foreach(var bad in new[]{"", "junk", new string('x',101), QuickThrowShoulderState.Encode(id,0,42,now),
            QuickThrowShoulderState.Encode(Guid.Empty.ToString("N"),123,42,now)})
            check(!QuickThrowShoulderState.TryDecode(bad,42,now,out _,out _,out _),"Inventory Quick Throw: invalid shoulder state rejected");
    }
    private static void States(Action<bool,string> check)
    {
        var path=new[]{InventoryThrowPhase.Inventory,InventoryThrowPhase.WorldPrepared,InventoryThrowPhase.QuickThrowFlight,
            InventoryThrowPhase.ImpactResolved,InventoryThrowPhase.Returning,InventoryThrowPhase.Recovered};
        for(var from=0;from<path.Length;from++)
        {
            foreach(InventoryThrowPhase to in Enum.GetValues(typeof(InventoryThrowPhase)))
            {
                var state=new InventoryThrowState();
                for(var n=1;n<=from;n++)state.MoveTo(path[n]);
                var expected=from<path.Length-1 && (to>=InventoryThrowPhase.Cancelled || to==path[from+1]);
                check(state.MoveTo(to)==expected,$"Inventory Quick Throw: state {path[from]} -> {to} is guarded");
            }
        }
        foreach(var terminal in new[]{InventoryThrowPhase.Cancelled,InventoryThrowPhase.Destroyed,InventoryThrowPhase.OwnershipLost})
        {
            var state=new InventoryThrowState();state.MoveTo(terminal);
            foreach(InventoryThrowPhase to in Enum.GetValues(typeof(InventoryThrowPhase)))
                check(!state.MoveTo(to),"Inventory Quick Throw: late confirmation cannot resurrect "+terminal+" as "+to);
        }
    }
    private static void Permits(Action<bool,string> check)
    {
        var permits=new InventoryThrowPermits();var order=new TelekinesisRequestOrder();
        var first=Guid.NewGuid().ToString("N");var second=Guid.NewGuid().ToString("N");
        check(order.Accept(10,1)&&permits.Issue(10,first,42,true,100,8),"Inventory Quick Throw: authenticated ordered operation gets one permit");
        check(!order.Accept(10,1)&&!permits.Issue(10,second,42,true,100,8),"Inventory Quick Throw: duplicate request and overlapping extraction are denied");
        check(permits.Consume(20,first,101)==null&&permits.Consume(10,second,101)==null,"Inventory Quick Throw: foreign peer or operation cannot spend permit");
        var permit=permits.Consume(10,first,101);
        check(permit!=null&&permit.Prefab==42&&permit.Recall,"Inventory Quick Throw: permit binds approved prefab and Recall snapshot");
        check(permits.Consume(10,first,101)==null,"Inventory Quick Throw: duplicate acquire cannot authorize a second world object");
        check(permits.Issue(10,second,43,false,102,8)&&permits.Issue(20,first,42,true,102,8),"Inventory Quick Throw: subsequent flight and other player have independent permits");
        permits.Cancel(10,first);
        check(permits.Consume(10,second,103)?.Prefab==43,"Inventory Quick Throw: late cancellation cannot cancel a newer operation");
        permits.Cancel(20,first);
        check(permits.Consume(20,first,103)==null,"Inventory Quick Throw: cancellation before extraction consumes no inventory and invalidates permission");
        permits.Issue(10,first,42,true,104,8);
        check(permits.Consume(10,first,112)==null,"Inventory Quick Throw: expired confirmation cannot spawn an item");
        permits.Issue(10,first,42,true,120,8);permits.Prune(129);
        check(permits.Consume(10,first,129)==null,"Inventory Quick Throw: disconnected or stalled permits expire");
    }
    private static ItemDrop.ItemData Item(int count)=>new ItemDrop.ItemData
    {
        m_stack=count,m_quality=4,m_durability=87.25f,m_variant=2,m_worldLevel=1,
        m_shared=new ItemDrop.ItemData.SharedData{m_name="Inventory test",m_maxStackSize=count>1?50:1}
    };
    private static void NativeRemoval(Action<bool,string> check)
    {
        var absentInventory=new Inventory("No source",null,8,4);
        var absentReceipt=new InventoryRemovalReceipt(absentInventory,Item(1));
        check(!absentReceipt.Confirm(absentInventory,_=>throw new Exception()),"Inventory Quick Throw: source absent before extraction cannot authorize any world item");
        foreach(var count in new[]{1,50})
            foreach(var failure in new[]{"none","callback","publish"})
            {
                var inventory=new Inventory("Inventory throw",null,8,4);
                var source=Item(count);source.m_gridPos=new Vector2i(7,3);source.m_customData["enchantment"]="original";
                inventory.GetAllItems().Add(source);
                var receipt=new InventoryRemovalReceipt(inventory,source);
                ItemDrop.ItemData world=null;var publishes=0;
                void Publish(ItemDrop.ItemData unit)
                {
                    world=unit;publishes++;
                    if(failure=="publish")throw new InvalidOperationException("save failed after world assignment");
                }
                check(!receipt.Confirm(inventory,Publish),"Inventory Quick Throw: no world unit before native removal, count="+count);
                var other=new Inventory("Other player",null,8,4);
                check(!receipt.Confirm(other,Publish),"Inventory Quick Throw: another inventory Changed cannot commit removal");
                // Exercise REAL Inventory.RemoveItem and Changed. Standalone .NET
                // does not install Unity Harmony; invoke the same production receipt
                // at the callback boundary, before injected callback faults.
                inventory.m_onChanged=()=>
                {
                    receipt.Confirm(inventory,Publish);
                    if(failure=="callback")throw new InvalidOperationException("third-party Changed failed");
                };
                try { inventory.RemoveItem(source,1); }
                catch(InvalidOperationException) { }
                check(receipt.Committed&&world!=null&&world.m_stack==1&&publishes==1,
                    $"Inventory Quick Throw: native removal publishes one world unit with {failure}, source count={count}");
                check(count==1 ? !inventory.ContainsItem(source)&&ReferenceEquals(world,source)
                    : inventory.ContainsItem(source)&&source.m_stack==49&&!ReferenceEquals(world,source),
                    "Inventory Quick Throw: exact equipment reference or 49 remaining materials, count="+count);
                check(!receipt.Confirm(inventory,Publish)&&publishes==1,"Inventory Quick Throw: duplicate native confirmation never republishes unit");
                check(world.m_quality==4&&world.m_durability==87.25f&&world.m_variant==2&&world.m_worldLevel==1
                    &&world.m_customData["enchantment"]=="original","Inventory Quick Throw: real ItemData properties and enchantment survive removal");
                if(count>1)
                {
                    world.m_customData["world-only"]="yes";
                    check(!source.m_customData.ContainsKey("world-only"),"Inventory Quick Throw: split material unit has independent native custom data");
                }
            }
        // A native callback moving the remaining source cannot claim a second unit.
        var stackInventory=new Inventory("Moved source",null,8,4);var stack=Item(50);stackInventory.GetAllItems().Add(stack);
        var movedReceipt=new InventoryRemovalReceipt(stackInventory,stack);ItemDrop.ItemData movedWorld=null;
        stackInventory.m_onChanged=()=>{movedReceipt.Confirm(stackInventory,u=>movedWorld=u);stackInventory.GetAllItems().Remove(stack);throw new InvalidOperationException();};
        try { stackInventory.RemoveItem(stack,1); } catch(InvalidOperationException) { }
        check(movedReceipt.Committed&&movedWorld.m_stack==1&&stack.m_stack==49&&!movedReceipt.Confirm(stackInventory,_=>throw new Exception()),
            "Inventory Quick Throw: callback moving remaining stack then throwing does not duplicate removed unit");
    }
    private static void SelectedAmmoRemoval(Action<bool,string> check)
    {
        foreach(var type in new[]{ItemDrop.ItemData.ItemType.Ammo,ItemDrop.ItemData.ItemType.AmmoNonEquipable})
        foreach(var count in new[]{1,55})
        {
            var inventory=new Inventory("Selected ammo",null,8,4);
            var source=Item(count);source.m_shared.m_itemType=type;source.m_equipped=true;
            inventory.GetAllItems().Add(source);
            check(!InventoryQuickThrowRules.BlocksEquippedSource(source)
                &&InventoryQuickThrowRules.Eligible(count,InventoryQuickThrowRules.BlocksEquippedSource(source),false,true,
                    InventoryQuickThrowRules.Equipment(source)),"Inventory Quick Throw: selected ammunition can be thrown "+type);
            var receipt=new InventoryRemovalReceipt(inventory,source);
            ItemDrop.ItemData world=null;
            inventory.m_onChanged=()=>receipt.Confirm(inventory,u=>world=u);
            inventory.RemoveItem(source,1);
            check(receipt.Committed&&world!=null&&world.m_stack==1&&!world.m_equipped,
                "Inventory Quick Throw: extracted ammunition is never equipped in world");
            check(count==1?!inventory.ContainsItem(source):
                inventory.ContainsItem(source)&&source.m_stack==count-1&&source.m_equipped,
                "Inventory Quick Throw: remaining ammunition stack retains selection");
        }
        var weapon=Item(1);weapon.m_shared.m_itemType=ItemDrop.ItemData.ItemType.OneHandedWeapon;weapon.m_equipped=true;
        check(InventoryQuickThrowRules.BlocksEquippedSource(weapon),"Inventory Quick Throw: equipped weapon still blocked");
    }
    private static void Slots(Action<bool,string> check)
    {
        var preferred=new Vector2i(7,3);
        var slot=InventoryQuickThrowRules.RecoverySlot(8,4,preferred,(_,_)=>true);
        check(slot.x==7&&slot.y==3,"Inventory Quick Throw: free original cell has priority over every other cell");
        slot=InventoryQuickThrowRules.RecoverySlot(8,4,preferred,(x,y)=>x==2&&y==1);
        check(slot.x==2&&slot.y==1,"Inventory Quick Throw: occupied origin falls back to another empty cell");
        slot=InventoryQuickThrowRules.RecoverySlot(8,4,preferred,(_,_)=>false);
        check(slot.x==-1,"Inventory Quick Throw: full inventory declines transfer and leaves world item");
        slot=InventoryQuickThrowRules.RecoverySlot(4,2,preferred,(x,y)=>x==3&&y==1);
        check(slot.x==3&&slot.y==1,"Inventory Quick Throw: resized inventory never writes out-of-range original cell");
        foreach(var size in new[]{(0,4),(8,0),(0,0)})
            check(InventoryQuickThrowRules.RecoverySlot(size.Item1,size.Item2,preferred,(_,_)=>true).x==-1,"Inventory Quick Throw: empty grid cannot receive item "+size);
        var inventory=new Inventory("Recovered",null,8,4);var item=Item(1);var world=true;
        var committed=RecallTransferTransaction.Execute(()=>world=false,()=>inventory.AddItem(item,preferred),()=>inventory.ContainsItem(item),
            ()=>world=true,()=>{},_=>{});
        check(committed&&!world&&ReferenceEquals(inventory.GetItemAt(7,3),item)&&!item.m_equipped,
            "Inventory Quick Throw: existing transaction plus real native insertion retains original unequipped instance in source cell");
    }
    private static void Inspect(Action<bool,string> check)
    {
        using var module=ModuleDefinition.ReadModule(typeof(InventoryThrowState).Assembly.Location);
        MethodDefinition Method(string type,string name)=>module.Types.Single(t=>t.Name==type).Methods.Single(m=>m.Name==name);
        bool Calls(MethodDefinition method,string type,string name)=>method.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name==type&&m.Name==name);
        check(!Calls(Method("QuickThrowService","Begin"),"QuickThrowTargeting","Resolve")
            &&!Calls(Method("QuickThrowService","CanPreview"),"QuickThrowTargeting","Resolve")
            &&Calls(Method("QuickThrowService","Begin"),"InventoryQuickThrowSession",".ctor"),"Inventory Quick Throw: inventory is the only source");
        check(Calls(Method("QuickThrowShoulderPreview","Create"),"QuickThrowShoulderPreview","ShoulderRotation")
            &&Calls(Method("QuickThrowShoulderPreview","LateUpdate"),"QuickThrowShoulderPreview","ShoulderRotation"),
            "Inventory Quick Throw: shoulder preview uses the same rotation on spawn and update");
        check(Calls(Method("QuickThrowShoulderPreview","Create"),"SorceryEffectSystem","StartShoulderHold")
            &&Calls(Method("QuickThrowShoulderPreview","Close"),"SorceryEffectSystem","StopShoulderHold")
            &&Calls(Method("QuickThrowShoulderPreview","OnDisable"),"SorceryEffectSystem","StopShoulderHold")
            &&Calls(Method("QuickThrowShoulderPreview","OnDestroy"),"SorceryEffectSystem","StopShoulderHold")
            &&Calls(Method("AbilitySFXController","StartShoulderHold"),"AbilitySFXController","StartHolding")
            &&Calls(Method("AbilitySFXController","StopShoulderHold"),"AbilitySFXController","StopHolding"),
            "Inventory Quick Throw: shoulder preview reuses the normal hold loop and retires it on every exit");
        check(Calls(Method("InventoryQuickThrowSession","RefreshShoulder"),"QuickThrowShoulderState","Publish")
            &&Calls(Method("InventoryQuickThrowSession","FixedTick"),"InventoryQuickThrowSession","RefreshShoulder")
            &&Calls(Method("InventoryQuickThrowSession","Release"),"QuickThrowShoulderState","Clear")
            &&Calls(Method("InventoryQuickThrowSession","End"),"QuickThrowShoulderState","Clear"),
            "Inventory Quick Throw: shoulder ZDO refreshed only while aiming and cleared at release/cancellation");
        check(Calls(Method("SorceryEffectSystem","ObserveShoulders"),"QuickThrowShoulderPreview","Create")
            &&Calls(Method("SorceryEffectSystem","ReadShoulder"),"QuickThrowShoulderState","TryDecode")
            &&Calls(Method("SorceryEffectSystem","ReadShoulder"),"TelekinesisNetworkManager","Get")
            &&Calls(Method("QuickThrowShoulderPreview","Create"),"SorceryEffectSystem","CreateRemoteShoulderAudio")
            &&Calls(Method("SorceryEffectSystem","Shutdown"),"SorceryEffectSystem","ClearShoulders"),
            "Inventory Quick Throw: remote presentation uses the same preview, expires with state, and stops on shutdown");
        check(Calls(Method("InventoryQuickThrowSession","Release"),"TelekinesisNetworkManager","RequestInventory")
            &&!Calls(Method("InventoryQuickThrowSession",".ctor"),"TelekinesisNetworkManager","RequestInventory")
            &&Calls(Method("SorceryInput","Update"),"AbilityController","ReleaseQuickThrow"),"Inventory Quick Throw: only release requests extraction");
        check(Calls(Method("InventoryQuickThrowSession","SourceValid"),"InventoryQuickThrowExtraction","PreviewSourceAvailable")
            &&Calls(Method("InventoryQuickThrowSession","Release"),"InventoryQuickThrowExtraction","SourceAvailable"),
            "Inventory Quick Throw: hold is visual-only; full source validation runs on release and extraction");
        check(Calls(Method("InventoryQuickThrowSession","Release"),"QuickThrowTargeting","Aim")
            &&!Calls(Method("InventoryQuickThrowSession","FixedTick"),"QuickThrowTargeting","Aim"),"Inventory Quick Throw: crosshair captured at release, not after permit latency");
        check(Calls(Method("QuickThrowService","Begin"),"InventoryQuickThrowRules","SourceSlot")
            &&Calls(Method("InventoryQuickThrowExtraction","PreviewSourceAvailable"),"InventoryQuickThrowRules","SourceSlot")
            &&Calls(Method("InventoryQuickThrowExtraction","SourceAvailable"),"InventoryQuickThrowExtraction","PreviewSourceAvailable"),
            "Inventory Quick Throw: selection and extraction validate the same ordinary-grid source");
        check(Calls(Method("InventoryQuickThrowRules","SourceSlot"),"InventoryLayout","NormalRows")
            &&Calls(Method("InventoryQuickThrowRules","InventoryRecoverySlot"),"InventoryLayout","NormalRows")
            &&Calls(Method("RecallTransfer","TryTransfer"),"InventoryQuickThrowRules","InventoryRecoverySlot"),
            "Inventory Quick Throw: optional layout adapter excludes equipment backing rows at extraction and recovery");
        check(Calls(Method("QuickThrowService","Begin"),"QuickThrowDiagnostics","Inventory")
            &&Calls(Method("InventoryQuickThrowExtraction","Blocked"),"QuickThrowDiagnostics","Inventory"),
            "Inventory Quick Throw: diagnostics identify source coordinates and rejected spawn checks");
        check(Calls(Method("InventoryQuickThrowSession","FixedTick"),"QuickThrowSession",".ctor")
            &&Calls(Method("QuickThrowSession","FixedTick"),"TelekinesisThrowController","Launch"),"Inventory Quick Throw: physical launch uses ordinary QuickThrowSession and throw controller");
        check(Calls(Method("RecallHooks","InventoryChanging"),"InventoryQuickThrowExtraction","RecordNativeRemoval"),
            "Inventory Quick Throw: actual pre-callback Changed hook records native removal");
        var loaded=module.Types.Single(t=>t.Name=="TelekinesisItemLocks").NestedTypes.Single(t=>t.Name=="Loaded");
        check(Calls(loaded.Methods.Single(m=>m.Name=="Prefix"),"InventoryQuickThrowExtraction","InitializeShell"),
            "Inventory Quick Throw: actual ItemDrop.Awake prefix captures and zeroes the one factory shell");
        check(Calls(Method("InventoryQuickThrowExtraction","Extract"),"Inventory","RemoveItem")
            &&!Calls(Method("InventoryQuickThrowExtraction","Extract"),"Humanoid","DropItem")
            &&Calls(Method("InventoryQuickThrowExtraction","SourceAvailable"),"InventoryQuickThrowExtraction","Eligible"),"Inventory Quick Throw: native removal preserves item eligibility without unequipping");
        var extraction=module.Types.Single(type=>type.Name=="InventoryQuickThrowExtraction");
        check(!extraction.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="Harmony"&&m.Name=="GetPatchInfo"),
            "Inventory Quick Throw: extraction is independent of unrelated native drop patches");
        check(Calls(Method("InventoryQuickThrowExtraction","SourceAvailable"),"InventoryQuickThrowExtraction","Unequipped")
            &&Calls(Method("InventoryQuickThrowExtraction","Extract"),"ItemDrop","DropItem"),
            "Inventory Quick Throw: native equipment and item factory validations remain");
        check(Calls(Method("InventoryQuickThrowExtraction","SupportedPrefab"),"TelekinesisGeometry","SupportsClosest"),
            "Inventory Quick Throw: unsupported collider shapes cannot escape conservative spawn bounds");
        check(Calls(Method("InventoryQuickThrowExtraction","SupportedPrefab"),"TelekinesisGeometry","PrefabBody")
            &&!Calls(Method("InventoryQuickThrowExtraction","SupportedPrefab"),"Collider","get_attachedRigidbody"),
            "Inventory Quick Throw: prefab eligibility does not require a live physics attachment");
        check(Calls(Method("QuickThrowTargeting","NetworkDistance"),"TelekinesisGeometry","PrefabBody")
            &&!Calls(Method("QuickThrowTargeting","NetworkDistance"),"Collider","get_attachedRigidbody"),
            "Inventory Quick Throw: dedicated-server prefab distance uses hierarchy body membership");
        check(Method("InventoryQuickThrowExtraction","InitializeShell").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="m_itemData")
            &&Method("InventoryQuickThrowExtraction","Extract").Body.ExceptionHandlers.Count(h=>h.HandlerType==Mono.Cecil.Cil.ExceptionHandlerType.Finally)>=2,
            "Inventory Quick Throw: zero shell is initialized before Awake and factory/removal contexts restore on failure");
        check(Calls(Method("InventoryQuickThrowExtraction","Position"),"InventoryQuickThrowExtraction","TryShoulderPosition")
            &&Calls(Method("InventoryQuickThrowExtraction","TryShoulderPosition"),"QuickThrowSpawnGeometry","CandidateOffset")
            &&Calls(Method("InventoryQuickThrowExtraction","TryShoulderPosition"),"QuickThrowSpawnGeometry","Free")
            &&Calls(Method("InventoryQuickThrowExtraction","Extract"),"InventoryQuickThrowExtraction","LiveShoulderFree")
            &&Calls(Method("InventoryQuickThrowExtraction","LiveShoulderFree"),"QuickThrowSpawnGeometry","Free"),
            "Inventory Quick Throw: candidate and live-shell checks share precise shape geometry");
        check(Calls(Method("QuickThrowSpawnGeometry","Free"),"Physics","OverlapSphere")
            &&Calls(Method("QuickThrowSpawnGeometry","Free"),"Physics","ComputePenetration")
            &&Calls(Method("QuickThrowSpawnGeometry","Free"),"QuickThrowSpawnGeometry","TerrainClear")
            &&Calls(Method("QuickThrowSpawnGeometry","Free"),"QuickThrowSpawnGeometry","ClearPath")
            &&Calls(Method("QuickThrowSpawnGeometry","TerrainClear"),"Physics","ClosestPoint")
            &&Calls(Method("QuickThrowSpawnGeometry","ClearPath"),"Physics","RaycastAll"),
            "Inventory Quick Throw: broadphase is followed by real collider penetration and terrain/path checks");
        check(Calls(Method("QuickThrowShoulderPreview","ShoulderRotation"),"QuickThrowSpawnGeometry","Rotation")
            &&Calls(Method("InventoryQuickThrowExtraction","TryShoulderPosition"),"QuickThrowSpawnGeometry","Rotation")
            &&Calls(Method("InventoryQuickThrowExtraction","Extract"),"InventoryQuickThrowExtraction","TryShoulderPosition"),
            "Inventory Quick Throw: visual and physical spawn share the orientation profile");
        check(Calls(Method("QuickThrowShoulderPreview","LateUpdate"),"QuickThrowSpawnGeometry","SampleAim")
            &&Calls(Method("QuickThrowShoulderPreview","LateUpdate"),"Quaternion","Slerp")
            &&Calls(Method("QuickThrowSpawnGeometry","Rotation"),"QuickThrowSpawnGeometry","AimDirection")
            &&Calls(Method("SorceryEffectSystem","ObserveShoulders"),"QuickThrowShoulderPreview","SetRemoteAim"),
            "Inventory Quick Throw: owner and observers interpolate aim-aware orientation");
        check(Calls(Method("InventoryQuickThrowSession","RefreshShoulder"),"QuickThrowShoulderState","AimChanged"),
            "Inventory Quick Throw: aim publication is rate-limited and change-triggered");
        check(Calls(Method("TelekinesisServer","QueueInventoryAcquire"),"InventoryThrowPermits","Consume")
            &&Calls(Method("TelekinesisServer","CompleteInventoryAcquires"),"ZDO","get_DataRevision"),"Inventory Quick Throw: server consumes once and waits for native creation/data revision");
        check(Calls(Method("TelekinesisServer","Acquire"),"TelekinesisReservationBook","Reserve")
            &&Calls(Method("TelekinesisServer","CompleteLaunch"),"TelekinesisServer","ItemResult"),"Inventory Quick Throw: server uses existing reservation and authoritative launch receipt");
        check(Method("TelekinesisServer","Receipt").Body.Instructions.Any(i=>i.Operand is string s&&s==SorceryZdoKeys.Telekinesis.CommittedLease),
            "Inventory Quick Throw: successful damage requires persisted commit marker before Recall settlement");
        var tick=Method("InventoryQuickThrowFlight","Tick");
        check(Calls(tick,"ItemDrop","LoadFromZDO")&&Calls(tick,"RecallService","BeginInventoryReturn")
            &&Calls(tick,"TelekinesisNetworkManager","PendingItem"),"Inventory Quick Throw: Recall waits for server result, revision, item correction and flight cleanup");
        check(!Calls(tick,"ItemDrop","DropItem")&&!Calls(tick,"Inventory","AddItem")&&!Calls(tick,"Object","Instantiate"),
            "Inventory Quick Throw: outbound observer cannot reconstruct a lost or foreign-owned item");
        check(Calls(Method("RecallService","BeginInventoryReturn"),"RecallState","MoveTo")
            &&Calls(Method("RecallFlight","Tick"),"RecallTransfer","TryTransfer"),"Inventory Quick Throw: physical ItemDrop enters existing Recall flight/transfer without fake Projectile");
        check(Method("RecallFlight","Tick").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="InventoryOperation")
            &&Calls(Method("RecallFlight","Tick"),"RecallEquipment","TryEquip"),"Inventory Quick Throw: autoequip has an explicit inventory-operation gate while native weapon Recall keeps its path");
        using var native=ModuleDefinition.ReadModule(typeof(Inventory).Assembly.Location);
        var remove=native.Types.Single(t=>t.Name=="Inventory").Methods.Single(m=>m.Name=="RemoveItem"&&m.Parameters.Count==1&&m.Parameters[0].ParameterType.Name=="ItemData");
        var calls=remove.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(Array.FindIndex(calls,m=>m.Name=="Remove")<Array.FindIndex(calls,m=>m.Name=="Changed"),
            "Inventory Quick Throw: installed native removal mutates before Changed receipt");
        var drop=native.Types.Single(t=>t.Name=="ItemDrop").Methods.Single(m=>m.Name=="DropItem");
        check(Calls(drop,"ItemData","Clone")&&Calls(drop,"ItemDrop","Save"),"Inventory Quick Throw: verified native factory clones its zero-count receipt then saves it");
    }
    private static void Config(Action<bool,string> check)
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"ReddeqsUtilitySorcery.csproj")))directory=directory.Parent;
        var file=new ConfigFile(Path.Combine(directory.FullName,".tools/inventory-quick-throw-check.cfg"),false){SaveOnConfigSet=false};
        var quick=new QuickThrowConfig(file);var recall=new RecallConfig(file);
        check(quick.InventoryFallbackEnabled.Value && recall.InventoryQuickThrowRecallEnabled.Value,
            "Inventory Quick Throw: authored defaults retain inventory fallback and equipment Recall");
        var parsed=ConfigReloadValidation.Parse("[QuickThrow]\nInventoryFallbackEnabled = false\n[Recall]\nInventoryQuickThrowRecallEnabled = false",file,_=>true);
        check(parsed.Count==0&&quick.InventoryFallbackEnabled.Value&&recall.InventoryQuickThrowRecallEnabled.Value,
            "Inventory Quick Throw: old config flags cannot disable fixed mechanics");
    }
    private static void MainInventoryLayout(Action<bool,string> check)
    {
        // Simulate only the external plugin's NormalRows callback. Inventories,
        // items and both production source/recovery methods are the real code.
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        var bridge=typeof(InventoryLayout);
        var initialized=bridge.GetField("initialized",flags);
        var rows=bridge.GetField("normalRows",flags);
        var oldInitialized=initialized.GetValue(null);var oldRows=rows.GetValue(null);
        try
        {
            initialized.SetValue(null,true);
            rows.SetValue(null,new Func<Inventory,int>(inventory=>inventory.GetHeight()-2));
            foreach(var count in new[]{50,1})
            {
                var inventory=new Inventory("AzuEPI backing grid",null,8,6);
                var source=Item(count);source.m_gridPos=new Vector2i(7,3);
                var extra=Item(1);extra.m_gridPos=new Vector2i(7,5);
                inventory.GetAllItems().Add(source);inventory.GetAllItems().Add(extra);
                var slot=InventoryQuickThrowRules.SourceSlot(inventory);
                check(slot.x==7&&slot.y==3&&ReferenceEquals(inventory.GetItemAt(slot.x,slot.y),source),
                    "Inventory Quick Throw: stone stack/equipment in visible last cell beats hidden AzuEPI cells, count="+count);
                check(source.m_stack==count&&inventory.GetAllItems().Count==2,
                    "Inventory Quick Throw: grid selection itself does not mutate inventory, count="+count);
                inventory.GetAllItems().Remove(source);
                check(inventory.GetItemAt(slot.x,slot.y)==null&&ReferenceEquals(inventory.GetItemAt(7,5),extra),
                    "Inventory Quick Throw: empty ordinary source never falls through to extra equipment/quick slots");
            }
            var full=new Inventory("Full main grid, empty equipment rows",null,8,6);
            for(var y=0;y<4;y++)for(var x=0;x<8;x++)
            {var item=Item(1);item.m_gridPos=new Vector2i(x,y);full.GetAllItems().Add(item);}
            var preferred=new Vector2i(7,3);
            check(InventoryQuickThrowRules.InventoryRecoverySlot(full,preferred).x==-1,
                "Inventory Quick Throw: free hidden equipment cells cannot turn a full main bag into a recovery destination");
            full.GetAllItems().Remove(full.GetItemAt(2,1));
            var recovered=InventoryQuickThrowRules.InventoryRecoverySlot(full,preferred);
            check(recovered.x==2&&recovered.y==1,"Inventory Quick Throw: occupied origin falls back only to a free ordinary cell with AzuEPI");
            full.GetAllItems().Remove(full.GetItemAt(7,3));
            recovered=InventoryQuickThrowRules.InventoryRecoverySlot(full,preferred);
            check(recovered.x==7&&recovered.y==3,"Inventory Quick Throw: original ordinary slot keeps priority over earlier empty cells with AzuEPI");
            recovered=InventoryQuickThrowRules.InventoryRecoverySlot(full,new Vector2i(7,5));
            check(recovered.x==2&&recovered.y==1,"Inventory Quick Throw: formerly saved backing-cell coordinates are not eligible for new inventory returns");
            var grown=new Inventory("Dynamic ordinary rows",null,10,8);
            var grownSlot=InventoryQuickThrowRules.SourceSlot(grown);
            check(grownSlot.x==9&&grownSlot.y==5,"Inventory Quick Throw: visible source follows dynamic width and ordinary row count, not a hard-coded vanilla slot");
            rows.SetValue(null,null);
            var vanilla=new Inventory("Vanilla layout",null,8,4);
            var vanillaSlot=InventoryQuickThrowRules.SourceSlot(vanilla);
            check(vanillaSlot.x==7&&vanillaSlot.y==3,"Inventory Quick Throw: without optional layout provider source is width-1, height-1");
        }
        finally {rows.SetValue(null,oldRows);initialized.SetValue(null,oldInitialized);}
        var pluginRoot=Environment.GetEnvironmentVariable("BEPINEX_PATH");
        var path=pluginRoot==null?null:Path.Combine(pluginRoot,"plugins","Azumatt-AzuExtendedPlayerInventory","AzuExtendedPlayerInventory.dll");
        if(path!=null&&File.Exists(path))
        {
            using var azu=ModuleDefinition.ReadModule(path);
            var method=azu.Types.Single(t=>t.FullName=="AzuEPI.Core.InventoryHandlers.Layout").Methods.Single(m=>m.Name=="NormalRows");
            var calls=method.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
            check(method.IsPublic&&method.IsStatic&&method.Parameters.Count==1&&method.Parameters[0].ParameterType.Name=="Inventory"
                &&calls.Any(m=>m.DeclaringType.Name=="Inventory"&&m.Name=="GetHeight")
                &&calls.Any(m=>m.DeclaringType.FullName=="AzuEPI.API"&&m.Name=="GetAddedRows")
                &&method.Body.Instructions.Any(i=>i.OpCode==Mono.Cecil.Cil.OpCodes.Sub),
                "Inventory Quick Throw: installed AzuEPI 2.6.6 NormalRows API subtracts its own added equipment rows from native height");
            var posGuard=azu.Types.SelectMany(t=>t.NestedTypes).Single(t=>t.Name=="AddItem_Pos_Guard_Patch").Methods.Single(m=>m.Name=="Prefix");
            check(posGuard.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="IsHiddenCell"),
                "Inventory Quick Throw: installed AzuEPI insertion guard distinguishes hidden cells from ordinary explicit-slot insertion");
        }
    }
}
