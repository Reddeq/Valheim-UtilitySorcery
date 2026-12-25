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
        private static bool Unequipped(Player player,ItemDrop.ItemData source)=>HiddenLeft!=null && HiddenRight!=null
            &&(InventoryQuickThrowRules.Ammunition(source) || !player.IsItemEquiped(source)) && !player.IsEquipActionQueued(source)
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
            && InventoryQuickThrowRules.Eligible(item.m_stack,InventoryQuickThrowRules.BlocksEquippedSource(item),item.m_shared.m_questItem,
                SupportedPrefab(item.m_dropPrefab),InventoryQuickThrowRules.Equipment(item));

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

        internal static bool Position(Player player, GameObject prefab, out Vector3 position, bool diagnostics = true, bool shoulder = false, Vector3? aim = null)
        {
            if(shoulder)return TryShoulderPosition(player,prefab,out position,out _,diagnostics,aim);
            var direction=player.GetLookDir(); direction.y=0;
            if(direction.sqrMagnitude<0.01f)direction=player.transform.forward;
            direction.Normalize();
            var radius=TelekinesisNetworkObject.Radius(prefab)+0.05f;
            position=player.GetCenterPoint()+direction*(radius+0.8f)+Vector3.up*0.15f;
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
        private static bool TryShoulderPosition(Player player,GameObject prefab,out Vector3 position,out Quaternion rotation,bool diagnostics,Vector3? aim)
        {
            position=ShoulderPosition(player,prefab);
            var origin=position;
            rotation=QuickThrowSpawnGeometry.Rotation(player,prefab,position,aim);
            var radius=TelekinesisNetworkObject.Radius(prefab)+0.05f;
            string reason=null;
            for(var i=0;i<QuickThrowSpawnGeometry.CandidateCount;i++)
            {
                var candidate=origin+QuickThrowSpawnGeometry.CandidateOffset(i,player.transform.forward,player.transform.right);
                var pose=QuickThrowSpawnGeometry.Rotation(player,prefab,candidate,aim);
                if(!QuickThrowSpawnGeometry.Free(player,prefab,candidate,pose,radius,null,out reason))continue;
                position=candidate;rotation=pose;return true;
            }
            return diagnostics && Blocked("NoFreeShoulderPosition item="+prefab.name+" last="+reason);
        }
        private static bool LiveShoulderFree(Player player,GameObject prefab,ItemDrop drop)
        {
            if(!drop)return false;
            if(QuickThrowSpawnGeometry.Free(player,drop.gameObject,drop.transform.position,drop.transform.rotation,
                TelekinesisNetworkObject.Radius(prefab)+0.05f,drop,out var reason))return true;
            return Blocked("LiveShoulder item="+prefab.name+" "+reason);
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

        internal static ItemDrop Extract(Player player,ItemDrop.ItemData source,Vector2i slot,string operation,InventoryThrowState state,QuickThrowCombatSettings combat,Vector3 aim)
        {
            var inventory=player.GetInventory();
            if(RecallService.Current?.Ready!=true || !SourceAvailable(player,inventory,source,slot)
                || !TryShoulderPosition(player,source.m_dropPrefab,out var position,out var rotation,true,aim))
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
                    drop=ItemDrop.DropItem(receipt,0,position,rotation);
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
                    ||!LiveShoulderFree(player,source.m_dropPrefab,drop))return null;
                var target=TelekinesisTargets.Resolve(drop.GetComponent<Rigidbody>());
                var sync=drop.GetComponent<ZSyncTransform>();
                if(target==null || !target.AllowsQuickThrow || !sync || !sync.enabled || !sync.m_syncPosition || !sync.m_syncRotation
                    || !QuickThrowTargeting.Spatial(target,player.transform.position,player.GetEyePoint(),
                        QuickThrowService.Current.Config.SearchRadius.Value,player.GetPlayerID(),combat))
                {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=ShellNotSuitable");return null;}
                drop.OnPlayerDrop();
                view.GetZDO().Set(SorceryZdoKeys.Telekinesis.InventoryOperation,operation);
                // Validate again after native object creation and its callbacks.
                if(!SourceAvailable(player,inventory,source,slot))
                {QuickThrowDiagnostics.Inventory("ExtractionRejected operation="+operation+" reason=SourceChanged");return null;}
                // Preserve the selected stack; only deselect its final unit.
                if(InventoryQuickThrowRules.Ammunition(source) && source.m_stack==1
                    && (source.m_equipped || player.IsItemEquiped(source)))
                {
                    player.UnequipItem(source,false);
                    if(!SourceAvailable(player,inventory,source,slot) || source.m_equipped
                        || player.IsItemEquiped(source))
                    {QuickThrowDiagnostics.Rejected("AmmoSelectionCouldNotClear");return null;}
                }
                // Native callbacks may have moved the shell or introduced an
                // obstacle. Recheck its actual pose before the one-unit commit.
                if(!LiveShoulderFree(player,source.m_dropPrefab,drop))return null;
                removal=new Removal{Receipt=new InventoryRemovalReceipt(inventory,source),Drop=drop,State=state};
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
        // Presentation is visual only. Real extraction rechecks native item
        // eligibility and queued/hidden equipment before the transaction.
        internal static bool PreviewSourceAvailable(Player player,Inventory inventory,ItemDrop.ItemData source,Vector2i slot)
        {
            if(!player || inventory==null || source==null || !PlayerAuthority.IsLocalOwner(player)
                || player.IsDead() || player.IsTeleporting() || !ReferenceEquals(player.GetInventory(),inventory))return false;
            var last=InventoryQuickThrowRules.SourceSlot(inventory);
            return last.x==slot.x && last.y==slot.y && slot.x>=0 && slot.y>=0
                && ReferenceEquals(inventory.GetItemAt(slot.x,slot.y),source) && source.m_stack>0
                && !InventoryQuickThrowRules.BlocksEquippedSource(source);
        }
        internal static bool SourceAvailable(Player player,Inventory inventory,ItemDrop.ItemData source,Vector2i slot)
        {
            if(!PreviewSourceAvailable(player,inventory,source,slot))
            {QuickThrowDiagnostics.Rejected("SourceChanged");return false;}
            if(!Eligible(source)){QuickThrowDiagnostics.Rejected("UnsupportedSource");return false;}
            if(!Unequipped(player,source)){QuickThrowDiagnostics.Rejected("EquippedHiddenOrQueued");return false;}
            // Extraction uses ItemDrop.DropItem and the native removal receipt.
            // Do not inspect unrelated Humanoid.DropItem Harmony patches.
            return true;
        }
    }
}
