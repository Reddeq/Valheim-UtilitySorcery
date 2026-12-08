using System;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowService
    {
        internal static QuickThrowService Current { get; private set; }
        internal readonly QuickThrowConfig Config;
        private readonly SorceryPersistence progression;
        private bool failed;
        internal bool Operational=>!failed&&Config.Enabled.Value;
        internal QuickThrowService(QuickThrowConfig config,SorceryPersistence progression)
        { Config=config;this.progression=progression;Current=this; }
        private bool Enabled(Player player) => Operational && PlayerAuthority.IsLocalOwner(player)
            &&TelekinesisNetworkManager.Current&&TelekinesisNetworkManager.Current.Config.Enabled.Value
            && !player.IsDead()&&!player.IsTeleporting()&&!player.InCutscene()&&!player.IsSitting()
            && progression.IsAwakened(player)&&progression.AbilityAssigned(player,AbilityIds.Telekinesis)
            && progression.ModifierEnabled(player,AbilityIds.Telekinesis,ModifierIds.QuickThrow);
        internal bool Available(Player player) => Enabled(player) && progression.SelectedAbility(player)==AbilityIds.Telekinesis;
        internal bool InventorySourceEnabled(Player player) => Config.InventoryFallbackEnabled.Value && Enabled(player);
        internal void Publish(Player player)
        {
            if(failed)return;
            if(!PlayerAuthority.IsLocalOwner(player))return;
            var zdo=player.GetComponent<ZNetView>().GetZDO();var enabled=Available(player);
            var power = AbilityBalanceRuntime.Power(player, AbilityIds.Telekinesis, ModifierIds.QuickThrow);
            if(zdo.GetBool(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,false)!=enabled
                || zdo.GetInt(SorceryZdoKeys.Telekinesis.QuickThrowPower, 0) != power)
            {
                zdo.Set(SorceryZdoKeys.Telekinesis.QuickThrowPower, power);
                zdo.Set(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,enabled);
                ZDOMan.instance?.ForceSendZDO(zdo.m_uid);
            }
        }
        internal void Disable(Exception error,ManualLogSource log)
        {
            if(failed)return;failed=true;
            log.LogError("Quick Throw disabled after state publication failure; ordinary Telekinesis remains available: "+error);
        }
        internal bool CanPreview(Player player)
        {
            var network = TelekinesisNetworkManager.Current;
            if (!Available(player) || !network || !network.Ready || network.InventoryPending
                || Concentration.ConcentrationService.Current?.CanSpend(player, AbilityBalanceRuntime.Get(player, AbilityIds.Telekinesis, ModifierIds.QuickThrow).Cost) != true) return false;
            if (!Config.InventoryFallbackEnabled.Value) return false;
            var inventory = player.GetInventory();
            var slot = InventoryQuickThrowRules.SourceSlot(inventory);
            var item = slot.x >= 0 ? inventory.GetItemAt(slot.x, slot.y) : null;
            // Aiming is visual-only. The heavier shape/candidate search is
            // performed on release and after the server permit, not in HUD polling.
            return RecallService.Current?.Ready == true && Utils.GetMainCamera() && InventoryQuickThrowExtraction.Eligible(item);
        }

        internal AbilityResult Begin(AbilityContext context,TelekinesisConfig telekinesis)
        {
            if(!Available(context.Player)||!telekinesis.Enabled.Value||!TelekinesisNetworkManager.Current.Ready)return AbilityResult.Failed(AbilityFailure.Rejected);
            Publish(context.Player);
            var cost = AbilityBalanceRuntime.Get(context.Player, AbilityIds.Telekinesis, ModifierIds.QuickThrow).Cost;
            if(Concentration.ConcentrationService.Current?.CanSpend(context.Player, cost) != true)
            {QuickThrowDiagnostics.AttemptFailed("InsufficientConcentration");return AbilityResult.Failed(AbilityFailure.InsufficientConcentration);}
            var settings=QuickThrowCombatSettings.Capture(Config);
            if(TelekinesisNetworkManager.Current.InventoryPending)return AbilityResult.Failed(AbilityFailure.Rejected);
            if(!Config.InventoryFallbackEnabled.Value)return AbilityResult.Failed(AbilityFailure.Rejected);
            var inventory=context.Player.GetInventory();
            var slot=InventoryQuickThrowRules.SourceSlot(inventory);
            var item=slot.x>=0?inventory.GetItemAt(slot.x,slot.y):null;
            QuickThrowDiagnostics.Inventory("Source slot="+slot.x+","+slot.y+" item="+(item?.m_dropPrefab?item.m_dropPrefab.name:"empty"));
            if(RecallService.Current?.Ready!=true || !Utils.GetMainCamera())
            {QuickThrowDiagnostics.Rejected("AimHooksOrCameraUnavailable");return AbilityResult.Failed(AbilityFailure.InvalidTarget);}
            if(!InventoryQuickThrowExtraction.Eligible(item))
            {
                var reason=item==null?"SourceSlotEmpty":item.m_shared==null?"MissingItemData":InventoryQuickThrowRules.BlocksEquippedSource(item)?"SourceEquipped":
                    item.m_shared.m_questItem?"QuestItem":item.m_stack<=0?"EmptyStack":
                    !InventoryQuickThrowExtraction.SupportedPrefab(item.m_dropPrefab)?"UnsupportedPrefab":
                    "UnsupportedStack";
                QuickThrowDiagnostics.Rejected("Aim"+reason+" item="+(item?.m_dropPrefab?item.m_dropPrefab.name:"empty")
                    +" type="+item?.m_shared?.m_itemType+" stack="+item?.m_stack);
                return AbilityResult.Failed(AbilityFailure.InvalidTarget);
            }
            settings.Lift=false;
            context.StartSession(new InventoryQuickThrowSession(context,telekinesis,settings,item,slot));
            return AbilityResult.Succeeded();
        }
        internal void Dispose()
        {
            var player=Player.m_localPlayer;
            if(PlayerAuthority.IsLocalOwner(player))player.GetComponent<ZNetView>().GetZDO().Set(SorceryZdoKeys.Telekinesis.QuickThrowAvailable,false);
            if(Current==this)Current=null;
        }
    }
}
