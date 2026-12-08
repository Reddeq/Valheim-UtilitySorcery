using System;
using System.Reflection;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal static class InventoryQuickThrowExtraction
    {
        private sealed class Removal
        {
            internal InventoryRemovalReceipt Receipt;
            internal ItemDrop Drop;
            internal InventoryThrowState State;
        }
        private sealed class Creation
        {
            internal string Prefab;
            internal ItemDrop.ItemData Receipt;
            internal ItemDrop Shell;
        }
        [ThreadStatic] private static Removal active;
        [ThreadStatic] private static Creation creating;
        private static readonly FieldInfo HiddenLeft=AccessTools.Field(typeof(Humanoid),"m_hiddenLeftItem"),
            HiddenRight=AccessTools.Field(typeof(Humanoid),"m_hiddenRightItem");
        private static readonly MethodInfo NativeDrop=AccessTools.Method(typeof(Humanoid),nameof(Humanoid.DropItem),
            new[]{typeof(Inventory),typeof(ItemDrop.ItemData),typeof(int)});
        private static bool Unequipped(Player player,ItemDrop.ItemData source)=>HiddenLeft!=null && HiddenRight!=null
            &&!player.IsItemEquiped(source) && !player.IsEquipActionQueued(source)
            &&!ReferenceEquals(HiddenLeft.GetValue(player),source)&&!ReferenceEquals(HiddenRight.GetValue(player),source);

        // Scoped to ONE native factory invocation. Set zero BEFORE ItemDrop.Awake
        // and retain the shell even if Awake/onDrop/Save later throws. No global
        // prefab edit, replacement equipment instance or scene search is involved.
        internal static void InitializeShell(ItemDrop drop)
        {
            var pending=creating;
            if(pending==null || pending.Shell || Utils.GetPrefabName(drop.gameObject)!=pending.Prefab)return;
            pending.Shell=drop;
            drop.m_itemData=pending.Receipt;
        }

        internal static bool SupportedPrefab(GameObject prefab)
        {
            if(!prefab || !prefab.GetComponent<ItemDrop>() || !QuickThrowTargeting.SupportedPrefab(prefab)
                ||prefab.GetComponentsInChildren<Rigidbody>().Length!=1)return false;
            var body=prefab.GetComponent<Rigidbody>();var solid=false;
            foreach(var collider in prefab.GetComponentsInChildren<Collider>())
            {
                if(!collider.enabled||collider.isTrigger)continue;
                if(TelekinesisGeometry.PrefabBody(collider)!=body || !TelekinesisGeometry.SupportsClosest(collider))return false;
                solid=true;
            }
            return solid;
        }
        internal static bool Eligible(ItemDrop.ItemData item) => item != null && item.m_shared != null
            && InventoryQuickThrowRules.Eligible(item.m_stack,item.m_equipped,item.m_shared.m_questItem,
                SupportedPrefab(item.m_dropPrefab),InventoryQuickThrowRules.Equipment(item));

        private static bool DropPolicyKnown(Player player,Inventory inventory,ItemDrop.ItemData source)
        {
            if(NativeDrop==null){QuickThrowDiagnostics.Rejected("NativeDropUnavailable");return false;}
            var patches=Harmony.GetPatchInfo(NativeDrop);
            if(patches==null)return true;
            // There is no public CanDrop event. Calling an unknown third-party
            // prefix by reflection could itself unequip/consume an item. Decline
            // extraction instead of bypassing an opaque drop protection.
            foreach(var prefix in patches.Prefixes)
            {
                if(IsKnownDropObserver(prefix.PatchMethod))continue;
                if(prefix.owner=="reddeq.dreams" && IsDreamDropPrefix(prefix.PatchMethod))
                {
                    if(DreamDropAllowed(prefix.PatchMethod,player,inventory,source))continue;
                    QuickThrowDiagnostics.Rejected("DreamsDropDenied");return false;
                }
                QuickThrowDiagnostics.Rejected("DropPolicyUnavailable owner="+prefix.owner+" type="+prefix.PatchMethod?.DeclaringType?.FullName+" method="+prefix.PatchMethod);return false;
            }
            return true;
        }
        // Dreams 0.13.4's native prefix checks scope and CanDrop, then enters a
        // spawn scope. Never execute that prefix directly. For ordinary-world
        // items only, ask its actual policy and leave native factory hooks intact.
        internal static bool IsDreamDropPrefix(MethodInfo prefix)
        {
            if(prefix==null || !prefix.IsStatic || prefix.Name!="Prefix" || prefix.ReturnType!=typeof(bool))return false;
            var boundary=prefix.DeclaringType?.DeclaringType;
            if(prefix.DeclaringType?.Name!="Drop" || boundary==null ||
                (boundary.FullName!="ReddeqsDreams.DreamItemBoundary" &&
                 boundary.FullName!="ReddeqsUtilitySorcery.Dreams.DreamItemBoundary"))return false;
            var parameters=prefix.GetParameters();
            if(parameters.Length!=4 || parameters[0].ParameterType!=typeof(Humanoid)
                || parameters[1].ParameterType!=typeof(Inventory) || parameters[2].ParameterType!=typeof(ItemDrop.ItemData)
                || !parameters[3].IsOut || !parameters[3].ParameterType.IsByRef)return false;
            var state=Nullable.GetUnderlyingType(parameters[3].ParameterType.GetElementType());
            return state!=null && state.Assembly==boundary.Assembly
                && state.FullName==boundary.Namespace+".DreamSpawnScope+Stamp";
        }
        private static bool DreamDropAllowed(MethodInfo prefix,Player player,Inventory inventory,ItemDrop.ItemData source)
        {
            try
            {
                var boundary=prefix.DeclaringType.DeclaringType;
                if(!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("reddeq.dreams",out var plugin)
                    || !plugin.Instance || plugin.Instance.GetType().Assembly!=boundary.Assembly)return false;
                const BindingFlags flags=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
                var run=boundary.GetMethod("Run",flags,null,new[]{typeof(Inventory)},null);
                var canDrop=boundary.GetMethod("CanDrop",flags,null,new[]{typeof(Humanoid),typeof(ItemDrop.ItemData)},null);
                var context=boundary.Assembly.GetType(boundary.Namespace+".DreamCharacterContext");
                var isDream=context?.GetMethod("IsDreamInventory",flags,null,new[]{typeof(Player)},null);
                if(run?.ReturnType!=typeof(string) || canDrop?.ReturnType!=typeof(bool) || isDream?.ReturnType!=typeof(bool))return false;
                // Dream-owned inventory requires additional spawn-scope handling.
                // Fail closed there until that separate integration is implemented.
                if(!string.IsNullOrEmpty((string)run.Invoke(null,new object[]{inventory}))
                    || (bool)isDream.Invoke(null,new object[]{player}))return false;
                return (bool)canDrop.Invoke(null,new object[]{player,source});
            }
            catch(Exception error)
            {
                QuickThrowDiagnostics.Rejected("DreamsPolicyUnavailable "+error.GetBaseException().Message);
                return false;
            }
        }
        internal static bool IsKnownDropObserver(MethodInfo prefix)
        {
            // Verified against installed Pixler 0.4.5: this scope only records
            // GetPlayerID in a thread context and restores it in a finalizer. It
            // neither vetoes DropItem nor changes its item, amount or result.
            // Match the actual method and signature, never trust a Harmony owner ID.
            if(prefix==null || !prefix.IsStatic || prefix.ReturnType!=typeof(void) || prefix.Name!="Prefix"
                ||prefix.DeclaringType?.FullName!="PixlerValheim.Summoning.DropOwnerScope"
                ||prefix.DeclaringType.Assembly.GetName().Name!="PixlerValheim")return false;
            var parameters=prefix.GetParameters();
            return parameters.Length==2 && parameters[0].ParameterType==typeof(Humanoid)
                &&parameters[1].Name=="__state" && parameters[1].IsOut && parameters[1].ParameterType==typeof(long).MakeByRefType();
        }

        // Inventory.RemoveItem mutates BEFORE Changed. This receipt runs before any
        // native Changed callback can move an item or throw. Never infer a commit
        // merely from an absent reference after arbitrary third-party callbacks.
        internal static void RecordNativeRemoval(Inventory inventory)
        {
            var removal=active;
            removal?.Receipt.Confirm(inventory,unit=>
            {
                removal.Drop.m_itemData=unit;
                removal.State.MoveTo(InventoryThrowPhase.WorldPrepared);
                try { ItemDrop.SaveToZDO(unit,removal.Drop.GetComponent<ZNetView>().GetZDO()); }
                catch(Exception error)
                {
                    // Preserve the real unit on the shell and let native Changed
                    // finish updating weight/callbacks. The caller retries Save.
                    TelekinesisNetworkManager.Current?.Log.LogError("Inventory Quick Throw could not persist the removed world unit: "+error);
                }
            });
        }

        internal static bool Position(Player player, GameObject prefab, out Vector3 position, bool diagnostics = true, bool shoulder = false)
        {
            var direction=player.GetLookDir(); direction.y=0;
            if(direction.sqrMagnitude<0.01f)direction=player.transform.forward;
            direction.Normalize();
            var radius=TelekinesisNetworkObject.Radius(prefab)+0.05f;
            position=shoulder?ShoulderPosition(player,prefab):player.GetCenterPoint()+direction*(radius+0.8f)+Vector3.up*0.15f;
            if(!TelekinesisThrowMath.Finite(position)||radius>2
                ||!TelekinesisPermissions.Allowed(player.GetPlayerID(),player.transform.position,position,radius))return diagnostics && Blocked("SpawnPositionOrPermission");
            // A conservative enclosing sphere is intentional: reject narrow spaces
            // rather than spawning thin equipment through a wall or character.
            foreach(var hit in Physics.RaycastAll(player.GetEyePoint(),position-player.GetEyePoint(),
                Vector3.Distance(position,player.GetEyePoint())+radius,Physics.AllLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider.gameObject.layer!=LayerMask.NameToLayer("Water") && hit.collider.GetComponentInParent<Player>()!=player)
                    return diagnostics && Blocked("SpawnPath collider="+hit.collider.name+" layer="+LayerMask.LayerToName(hit.collider.gameObject.layer));
            return Free(position,radius,null,diagnostics);
        }
        internal static Vector3 ShoulderPosition(Player player,GameObject prefab)
        {
            var radius=TelekinesisNetworkObject.Radius(prefab)+0.05f;
            return player.GetEyePoint()-player.transform.right*(radius+0.65f)+player.transform.forward*0.20f+Vector3.up*0.12f;
        }
        private static bool Free(Vector3 position,float radius,ItemDrop self,bool diagnostics = true)
        {
            foreach(var collider in Physics.OverlapSphere(position,radius,Physics.AllLayers,QueryTriggerInteraction.Collide))
                if(collider.enabled && collider.gameObject.layer!=LayerMask.NameToLayer("Water")
                    &&(!collider.isTrigger||collider.GetComponentInParent<Character>())
                    &&(!self||collider.GetComponentInParent<ItemDrop>()!=self))
                    return diagnostics && Blocked("SpawnOverlap collider="+collider.name+" layer="+LayerMask.LayerToName(collider.gameObject.layer));
            // Terrain meshes are one-sided; an overlap alone misses deep burial.
            foreach(var hit in Physics.RaycastAll(position+Vector3.up*(radius+10),Vector3.down,radius*2+10,
                LayerMask.GetMask("terrain"),QueryTriggerInteraction.Ignore))
                if(hit.point.y>position.y-radius)return diagnostics && Blocked("SpawnTerrain");
            return true;
        }
        private static bool Blocked(string reason) { QuickThrowDiagnostics.Inventory("Rejected reason="+reason);QuickThrowDiagnostics.Rejected(reason);return false; }

        // Same zero-count native factory as inventory extraction. A split never
        // exposes an extra unit while the original stack still contains it.
        internal static ItemDrop WorldShell(Player player,ItemDrop.ItemData source)
        {
            if(!SupportedPrefab(source.m_dropPrefab)||!Position(player,source.m_dropPrefab,out var position))return null;
            var receipt=source.Clone();receipt.m_stack=0;receipt.m_equipped=false;
            var scope=new Creation{Prefab=source.m_dropPrefab.name,Receipt=receipt};
            var previous=creating;creating=scope;ItemDrop drop=null;var success=false;
            try
            {
                drop=ItemDrop.DropItem(receipt,0,position,Quaternion.identity);
                var view=drop?drop.GetComponent<ZNetView>():null;
                success=drop && ReferenceEquals(drop,scope.Shell) && view && view.IsValid() && view.IsOwner()
                    &&drop.m_itemData.m_stack==0 &&Free(position,TelekinesisNetworkObject.Radius(source.m_dropPrefab)+0.05f,drop);
                if(success)
                {
                    success=false;drop.OnPlayerDrop();success=true;
                }
                return success?drop:null;
            }
            finally
            {
                creating=previous;
                if(!success && scope.Shell)ZNetScene.instance.Destroy(scope.Shell.gameObject);
            }
        }

        internal static ItemDrop Extract(Player player,ItemDrop.ItemData source,Vector2i slot,string operation,InventoryThrowState state,QuickThrowCombatSettings combat)
        {
            var inventory=player.GetInventory();
            if(RecallService.Current?.Ready!=true || !SourceAvailable(player,inventory,source,slot)
                || !Position(player,source.m_dropPrefab,out var position,shoulder:true))
            {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=SourceOrPositionChanged");return null;}
            ItemDrop drop=null;
            Removal removal=null;
            var previous=active;
            try
            {
                // Native factory receives only a ZERO-count receipt. Its internal
                // Clone cannot expose a second unit of the inventory item. Equipment
                // is assigned by exact reference only at the removal commit below.
                var receipt=source.Clone(); receipt.m_stack=0; receipt.m_equipped=false;
                var creation=new Creation{Prefab=source.m_dropPrefab.name,Receipt=receipt};
                var previousCreation=creating;creating=creation;
                try
                {
                    drop=ItemDrop.DropItem(receipt,0,position,Quaternion.identity);
                    if(!drop || !ReferenceEquals(drop,creation.Shell))
                    {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=ShellNotCaptured");return null;}
                }
                finally
                {
                    creating=previousCreation;
                    if(!drop)drop=creation.Shell;
                    else if(creation.Shell && !ReferenceEquals(drop,creation.Shell))ZNetScene.instance.Destroy(creation.Shell.gameObject);
                }
                var view=drop?drop.GetComponent<ZNetView>():null;
                if(!view||!view.IsValid()||!view.IsOwner()||drop.m_itemData.m_stack!=0
                    ||!Free(position,TelekinesisNetworkObject.Radius(source.m_dropPrefab)+0.05f,drop))return null;
                var target=TelekinesisTargets.Resolve(drop.GetComponent<Rigidbody>());
                var sync=drop.GetComponent<ZSyncTransform>();
                if(target==null || !target.AllowsQuickThrow || !sync || !sync.enabled || !sync.m_syncPosition || !sync.m_syncRotation
                    || !QuickThrowTargeting.Spatial(target,player.transform.position,player.GetEyePoint(),
                        QuickThrowService.Current.Config.SearchRadius.Value,player.GetPlayerID(),combat))
                {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=ShellNotSuitable");return null;}
                drop.OnPlayerDrop();
                removal=new Removal{Receipt=new InventoryRemovalReceipt(inventory,source),Drop=drop,State=state};
                view.GetZDO().Set(SorceryZdoKeys.Telekinesis.InventoryOperation,operation);
                // Validate again after native object creation and its callbacks.
                if(!SourceAvailable(player,inventory,source,slot))
                {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=SourceChanged");return null;}
                active=removal;
                inventory.RemoveItem(source,1);
            }
            catch(Exception error)
            {
                TelekinesisNetworkManager.Current?.Log.LogError("Inventory Quick Throw extraction stopped; no automatic reconstruction: "+error);
            }
            finally
            {
                active=previous;
                // Never delete an object after a confirmed removal, even if a save,
                // a Changed callback or subsequent network request failed.
                if(drop && removal?.Receipt.Committed!=true && drop.m_itemData.m_stack==0)
                    ZNetScene.instance.Destroy(drop.gameObject);
            }
            if(removal?.Receipt.Committed!=true)
            {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=NoRemovalReceipt");return null;}
            if(drop && drop.GetComponent<ZNetView>().IsOwner())
            {
                ItemDrop.SaveToZDO(drop.m_itemData,drop.GetComponent<ZNetView>().GetZDO());
                ZDOMan.instance.ForceSendZDO(drop.GetComponent<ZNetView>().GetZDO().m_uid);
            }
            return drop;
        }
        // Presentation must not depend on opaque native DropItem hooks or a
        // transient queued equip action. Real extraction still checks both.
        internal static bool PreviewSourceAvailable(Player player,Inventory inventory,ItemDrop.ItemData source,Vector2i slot)
        {
            if(!player || inventory==null || source==null || !PlayerAuthority.IsLocalOwner(player)
                || player.IsDead() || player.IsTeleporting() || !ReferenceEquals(player.GetInventory(),inventory))return false;
            var last=InventoryQuickThrowRules.SourceSlot(inventory);
            return last.x==slot.x && last.y==slot.y && slot.x>=0 && slot.y>=0
                && ReferenceEquals(inventory.GetItemAt(slot.x,slot.y),source) && source.m_stack>0
                && !source.m_equipped;
        }
        internal static bool SourceAvailable(Player player,Inventory inventory,ItemDrop.ItemData source,Vector2i slot)
        {
            if(!PreviewSourceAvailable(player,inventory,source,slot))
            {QuickThrowDiagnostics.Rejected("SourceChanged");return false;}
            if(!Eligible(source)){QuickThrowDiagnostics.Rejected("UnsupportedSource");return false;}
            if(!Unequipped(player,source)){QuickThrowDiagnostics.Rejected("EquippedHiddenOrQueued");return false;}
            return DropPolicyKnown(player,inventory,source);
        }
    }
}
