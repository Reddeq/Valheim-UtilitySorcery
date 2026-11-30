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
            var result = QuickThrowTargeting.Resolve(player, Config.SearchRadius.Value, out _, out _, out var noTarget, QuickThrowCombatSettings.Capture(Config));
            if (result.Success) return true;
            if (!InventoryQuickThrowRules.UseInventory(result.Success, noTarget, Config.InventoryFallbackEnabled.Value)) return false;
            var inventory = player.GetInventory();
            var slot = InventoryQuickThrowRules.SourceSlot(inventory);
            var item = slot.x >= 0 ? inventory.GetItemAt(slot.x, slot.y) : null;
            return RecallService.Current?.Ready == true && Utils.GetMainCamera() && InventoryQuickThrowExtraction.Eligible(item)
                && InventoryQuickThrowExtraction.Position(player, item.m_dropPrefab, out _, diagnostics: false);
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
            var result=QuickThrowTargeting.Resolve(context.Player,Config.SearchRadius.Value,out var target,out var aim,out var noTarget,settings);
            if(InventoryQuickThrowRules.UseInventory(result.Success,noTarget,Config.InventoryFallbackEnabled.Value))
            {
                var inventory=context.Player.GetInventory();
                var slot=InventoryQuickThrowRules.SourceSlot(inventory);
                var item=slot.x>=0?inventory.GetItemAt(slot.x,slot.y):null;
                QuickThrowDiagnostics.Inventory("Source slot="+slot.x+","+slot.y+" grid="+inventory.GetWidth()+"x"+inventory.GetHeight()
                    +" mainRows="+(slot.y+1)+" item="+(item?.m_dropPrefab?item.m_dropPrefab.name:"empty")+" stack="+(item?.m_stack??0));
                var reason=RecallService.Current?.Ready!=true?"HooksUnavailable":!Utils.GetMainCamera()?"CameraUnavailable"
                    :item==null?"SourceSlotEmpty":!InventoryQuickThrowExtraction.Eligible(item)?"UnsupportedSource"
                    :!InventoryQuickThrowExtraction.Position(context.Player,item.m_dropPrefab,out _)?"SpawnBlocked":null;
                if(reason==null)
                {
                    context.StartSession(new InventoryQuickThrowSession(context,telekinesis,settings,item,slot));
                    return AbilityResult.Succeeded();
                }
                QuickThrowDiagnostics.Inventory("Rejected reason="+reason);
            }
            if(!result.Success){QuickThrowDiagnostics.AttemptFailed("ItemSelectionFailed:"+result.Failure);return result;}
            context.StartSession(new QuickThrowSession(context,telekinesis,target,aim,settings));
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
