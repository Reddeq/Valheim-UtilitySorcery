using ReddeqsUtilitySorcery.Core;
using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Input;
using UnityEngine;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Shift;
using ReddeqsUtilitySorcery.Progression;

// Tests use the real compiled mod; no Valheim/Jotunn/Unity stand-ins.
internal static class Program
{
    private static int checks;

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        checks++;
        System.Console.WriteLine("PASS: " + description);
    }

    private static void Throws<T>(Action action, string description) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true, description); return; }
        throw new Exception("FAIL: " + description);
    }

    private static void Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--trance-fragments")
        { TranceInfoPanelChecks.Fragments(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--trance-ui")
        { TranceInfoPanelChecks.Run(Check);   System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--astral-trance")
        { TranceAstralChecks.Run(Check); TranceAstralFunctionChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-merchant-cells")
        { DreamMerchantCellChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-enemy-loot")
        { DreamEnemyLootChecks.Run(Check); DreamPickupFeedbackChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-potion-balance")
        { DreamPotionBalanceChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if(args.Length==1&&args[0]=="--quick-throw-inventory-indicator")
        {QuickThrowInventoryIndicatorChecks.Run(Check);QuickThrowChecks.Run(Check);System.Console.WriteLine("Passed "+checks+" checks.");return;}
        if (args.Length == 1 && args[0] == "--dream-item-boundary")
        { DreamItemBoundaryChecks.RunChecks(Check); DreamPersistenceChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-ammo-slot")
        { DreamAmmoSlotChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-world-merchant")
        { DreamWorldMerchantChecks.Run(Check); DreamRepairChecks.Run(Check); DreamNpcVisualChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-awakening")
        { DreamAwakeningProgressionChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if(args.Length==1&&args[0]=="--telekinesis-damage-rework")
        {TelekinesisDamageReworkChecks.Run(Check);TelekinesisDamageBalanceChecks.Run(Check);System.Console.WriteLine("Passed "+checks+" checks.");return;}
        if (args.Length == 1 && args[0] == "--dream-repairs")
        { DreamRepairChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-arena-pedestals")
        { DreamArenaPedestalChecks.Run(Check); DreamCandleChecks.Run(Check); DreamWakeChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-wave-rewards")
        { DreamWaveRewardChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--inventory-quick-throw")
        {
            InventoryQuickThrowChecks.Run(Check); QuickThrowChecks.Run(Check); QuickThrowCombatChecks.Run(Check);
            RecallChecks.Run(Check); RecallStabilizationChecks.Run(Check); RecallHandVfxChecks.Run(Check);
            TelekinesisNetworkChecks.Run(Check); TelekinesisThrowChecks.Run(Check); ConfigReloadChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks."); return;
        }
        if (args.Length == 1 && args[0] == "--dream-balance")
        { DreamBalanceChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-guidance")
        { DreamGuidanceChecks.Run(Check); DreamNavigationChecks.Tracking(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-npc-visuals")
        { DreamNpcVisualChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-veil-clouds")
        { DreamVeilCloudChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-veil")
        { DreamVeilChecks.Run(Check); DreamNavigationChecks.Tracking(Check); DreamNavigationChecks.Caps(Check); DreamLayoutCompatibilityChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-isolation")
        { DreamEntityIsolationChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-restrictions")
        { DreamGameplayRestrictionChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-navigation")
        { DreamNavigationChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check); DreamTransitionChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-navigation-tracking")
        { DreamNavigationChecks.Tracking(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-navigation-caps")
        { DreamNavigationChecks.Caps(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-runtime-fixes")
        { DreamRuntimeFixChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-fragments")
        { DreamProgressionChecks.Fragments(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-challenges")
        { DreamProgressionChecks.Fragments(Check); DreamProgressionChecks.Floors(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-progression")
        { DreamProgressionChecks.Fragments(Check); DreamProgressionChecks.Floors(Check); DreamProgressionChecks.Loot(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-candle")
        { DreamCandleChecks.Run(Check); DreamWakeChecks.Run(Check); DreamTransitionChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check); DreamMusicChecks.Run(Check); DreamArenaChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-wake")
        { DreamWakeChecks.Run(Check); DreamTransitionChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--vertical-shift")
        {
            VerticalShiftChecks.Run(Check);
            ZeroLevelProgressionChecks.Run(Check);
            ConcentrationBalanceChecks.Run(Check);
            AbilityStatsChecks.Run(Check);
            OffensiveShiftChecks.Run(Check);
            DefensiveShiftChecks.Run(Check);
            EffectsChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--dream-loading")
        { DreamLoadingChecks.Run(Check); DreamPreparationChecks.Run(Check); DreamEntryChecks.Run(Check); DreamTransitionChecks.Run(Check); DreamPersistenceChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check); DreamInteriorLightingChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-loading-cost")
        { DreamLoadingChecks.Cost(); return; }
        if (args.Length == 1 && args[0] == "--dream-region-occupancy")
        { DreamRegionOccupancyChecks.Run(Check); DreamPersistenceChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-marker-yaw")
        { DreamMarkerYawChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-transition")
        { DreamTransitionChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-safe-rooms")
        { DreamSafeRoomChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-generator13")
        { DreamGenerator13Checks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-entry")
        { DreamEntryChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-size-start")
        { DreamSizeStartChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-showroom-endcaps")
        { DreamShowroomEndCapChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-multi-markers")
        { DreamMultiMarkerChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-pickup")
        { DreamPickupChecks.Run(Check); DreamPersistenceChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-population")
        { DreamPopulationChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-showroom-navigation")
        { DreamSpawnPointChecks.Navigation(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-showroom-material")
        { DreamSpawnPointChecks.ToolMaterial(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-spawn-points")
        { DreamSpawnPointChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-preparation")
        { DreamPreparationChecks.Run(Check); DreamGraphChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check); DreamArenaIntegrationChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-rooms")
        { DreamRoomExpansionChecks.Run(Check); DreamCatalogChecks.Run(Check); DreamEndCapChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-upgrades")
        { DreamUpgradeChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-economy")
        { DreamEconomyChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-loot")
        { DreamLootChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-ambient")
        { DreamAmbientChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-music")
        { DreamMusicChecks.Run(Check); System.Console.WriteLine("Passed " + checks + " checks."); return; }
        if (args.Length == 1 && args[0] == "--dream-atmosphere")
        {
            DreamMusicChecks.Run(Check); DreamInteriorLightingChecks.Run(Check); DreamRenderLifecycleChecks.Run(Check);
            DreamArenaIntegrationChecks.Run(Check); DreamLayoutCompatibilityChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks."); return;
        }
        if (args.Length == 1 && args[0] == "--arena-visuals")
        { DreamArenaSurfaceChecks.Run(Check); DreamArenaIntegrationChecks.Run(Check); DreamRenderLifecycleChecks.Run(Check); return; }
        if (args.Length == 1 && args[0] == "--checkpoint-cost")
        { DreamCheckpointCostChecks.Run(Check); return; }
        if (args.Length == 1 && args[0] == "--dream-fixes")
        { DreamRenderLifecycleChecks.Run(Check); DreamArenaIntegrationChecks.Run(Check); DreamArenaValidationChecks.Run(Check); return; }
        if (args.Length == 1 && args[0] == "--arenas")
        {
            DreamArenaChecks.Run(Check);
            DreamArenaIntegrationChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--interaction-prompts")
        {
            InteractionPromptChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--dreams")
        {
            DreamItemBoundaryChecks.RunChecks(Check);
            DreamVeilChecks.Run(Check);
            DreamGameplayRestrictionChecks.Run(Check);
            DreamNavigationChecks.Run(Check);
            DreamAmbientChecks.Run(Check);
            DreamMusicChecks.Run(Check);
            DreamInteriorLightingChecks.Run(Check);
            DreamArenaSurfaceChecks.Run(Check);
            DreamArenaValidationChecks.Run(Check);
            DreamRenderLifecycleChecks.Run(Check);
            DreamArenaChecks.Run(Check);
            DreamArenaIntegrationChecks.Run(Check);
            InteractionPromptChecks.Run(Check);
            DreamPreparationChecks.Run(Check);
            DreamGraphChecks.Run(Check);
            DreamFloorChecks.Run(Check);
            DreamPersistenceChecks.Run(Check);
            DreamRegionOccupancyChecks.Run(Check);
            DreamEndCapChecks.Run(Check);
            DreamLayoutCompatibilityChecks.Run(Check);
            DreamGeneratorV4Checks.Run(Check);
            DreamCatalogChecks.Run(Check);
            DreamRoomExpansionChecks.Run(Check);
            DreamRegionAllocatorChecks.Run(Check);
        DreamEntityIsolationChecks.Run(Check);
#if DREAM_DIAGNOSTICS
            DreamTraversalGridChecks.Run(Check);
#endif
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--telekinesis-progression")
        {
            TelekinesisProgressionChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--balance")
        {
            ConcentrationBalanceChecks.Run(Check);
            TelekinesisProgressionChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--zero-progression")
        {
            ZeroLevelProgressionChecks.Run(Check);
            ConcentrationCleanupChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--concentration")
        {
            ConcentrationChecks.Run(Check);
            ConcentrationProgressionChecks.Run(Check);
            ConcentrationBalanceChecks.Run(Check);
            ConcentrationIntegrationChecks.Run(Check);
            ConcentrationPurchaseChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--surface-glow")
        {
            SurfaceGlowChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--suspension")
        {
            SuspensionChecks.Run(Check);
            TelekinesisNetworkChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        if (args.Length == 1 && args[0] == "--ability-stats")
        {
            AbilityStatsChecks.Run(Check);
            System.Console.WriteLine("Passed " + checks + " checks.");
            return;
        }
        DreamAwakeningProgressionChecks.Run(Check);
        DreamItemBoundaryChecks.RunChecks(Check);
        DreamGameplayRestrictionChecks.Run(Check);
        DreamVeilChecks.Run(Check);
        DreamNavigationChecks.Run(Check);
        DreamArenaSurfaceChecks.Run(Check);
        DreamArenaValidationChecks.Run(Check);
        DreamRenderLifecycleChecks.Run(Check);
        DreamArenaChecks.Run(Check);
        DreamArenaIntegrationChecks.Run(Check);
        InteractionPromptChecks.Run(Check);
        DreamPreparationChecks.Run(Check);
        DreamGraphChecks.Run(Check);
        DreamFloorChecks.Run(Check);
        DreamPersistenceChecks.Run(Check);
        DreamRegionOccupancyChecks.Run(Check);
        DreamEndCapChecks.Run(Check);
        DreamLayoutCompatibilityChecks.Run(Check);
        DreamGeneratorV4Checks.Run(Check);
        DreamCatalogChecks.Run(Check);
        DreamRoomExpansionChecks.Run(Check);
        DreamRegionAllocatorChecks.Run(Check);
#if DREAM_DIAGNOSTICS
        DreamTraversalGridChecks.Run(Check);
#endif
        ConcentrationChecks.Run(Check);
        ZeroLevelProgressionChecks.Run(Check);
        VerticalShiftChecks.Run(Check);
        TelekinesisProgressionChecks.Run(Check);
        ConcentrationCleanupChecks.Run(Check);
        ConcentrationProgressionChecks.Run(Check);
        ConcentrationBalanceChecks.Run(Check);
        ConcentrationIntegrationChecks.Run(Check);
        ConcentrationPurchaseChecks.Run(Check);
        SurfaceGlowChecks.Run(Check);
        AbilityStatsChecks.Run(Check);
        AbilitySkillChecks.Run(Check);
        TelekinesisModifierBalanceChecks.Run(Check);
        ShiftNamingChecks.Run(Check);
        InternalIdentifierChecks.Run(Check);
        PrefabIdChecks.Run(Check);
        TranceInfoPanelChecks.Run(Check);
        
        
        TranceAstralChecks.Run(Check);
        TranceAstralFunctionChecks.Run(Check);
        ConfigReloadChecks.Run(Check);
        ProgressionFoundationChecks.Run(Check);
        PermanentMarkChecks.Run(Check);
        EarlyProgressionChecks.Run(Check);
        RunicBearChecks.Run(Check);
        RunicBearSpawnAudioChecks.Run(Check);
        TelekineticBindingsChecks.Run(Check);
        DefensiveShiftChecks.Run(Check);
        PassiveIndicatorChecks.Run(Check);
        OffensiveShiftChecks.Run(Check);
        TranceAudioChecks.Run(Check);
        AudioChecks.Run(Check);
        TelekinesisSfxChecks.Run(Check);
        EffectsChecks.Run(Check);
        ShockwaveChecks.Run(Check);
        MarkReactionChecks.Run(Check);
        SorceryVisualChecks.Run(Check);
        TelekinesisChecks.Run(Check);
        ImpulseChecks.Run(Check);
        RecallChecks.Run(Check);
        RecallStabilizationChecks.Run(Check);
        RecallHandVfxChecks.Run(Check);
        QuickThrowChecks.Run(Check);
        InventoryQuickThrowChecks.Run(Check);
        SuspensionChecks.Run(Check);
        QuickThrowCombatChecks.Run(Check);
        TelekinesisThrowChecks.Run(Check);
        TelekinesisNetworkChecks.Run(Check);
        var errors = new List<string>();
        var registry = new AbilityRegistry(errors.Add);
        Check(registry.GetNextId(null) == null, "empty registry has no selection");
        Check(registry.GetNextId("removed") == null, "empty registry tolerates unknown selection");
        Check(!registry.TryGet(null, out _), "null lookup fails safely");
        Check(!registry.TryGet("missing", out _), "unknown lookup fails safely");

        var zeta = new TestAbility("zeta");
        registry.Register(zeta);
        Check(registry.GetNextId(null) == "zeta", "one ability selects first");
        Check(registry.GetNextId("zeta") == "zeta", "one ability cycles to itself");
        Check(registry.TryGet("zeta", out var found) && ReferenceEquals(found, zeta), "lookup returns registered ability");
        Check(!registry.TryGet("ZETA", out _), "IDs use ordinal case-sensitive comparison");

        registry.Register(new TestAbility("alpha"));
        registry.Register(new TestAbility("middle"));
        Check(registry.GetNextId("zeta") == "alpha", "switch follows explicit registration order");
        Check(registry.GetNextId("alpha") == "middle", "switch reaches third ability");
        Check(registry.GetNextId("middle") == "zeta", "switch wraps");
        Check(registry.GetNextId("removed") == "zeta", "unknown selection recovers to first");
        Throws<InvalidOperationException>(() => registry.Register(new TestAbility("alpha")), "duplicate ID rejected");
        Check(errors.Count == 1 && errors[0].Contains("alpha"), "duplicate logs offending ID once");
        Check(registry.OrderedIds.Count == 3 && registry.TryGet("zeta", out found) && ReferenceEquals(found, zeta),
            "failed registration preserves registry");
        Throws<NotSupportedException>(() => ((IList<string>)registry.OrderedIds).Add("injected"), "enumeration cannot mutate order");
        Throws<ArgumentNullException>(() => registry.Register(null), "null registration rejected");
        Throws<ArgumentException>(() => new TestAbility(" "), "blank ID rejected");
        Throws<ArgumentException>(() => new TestAbility(" padded "), "ambiguous padded ID rejected");
        Throws<ArgumentException>(() => new AbilityDefinition("id", "literal", "$description"), "metadata requires localization tokens");

        Check(!default(AbilityResult).Success, "uninitialized result cannot signal success");
        Check(AbilityResult.Succeeded().Success && AbilityResult.Succeeded().Failure == AbilityFailure.None,
            "explicit success");
        Check(!AbilityResult.Failed(AbilityFailure.Rejected).Success
            && AbilityResult.Failed(AbilityFailure.Rejected).Failure == AbilityFailure.Rejected, "explicit rejection");
        Throws<ArgumentException>(() => AbilityResult.Failed(AbilityFailure.None), "failure cannot use success reason");
        Check(default(AbilityCastSettings).ConcentrationCost == 0f && default(AbilityCastSettings).SkillGain == 0f,
            "existing abilities retain zero resource and XP effects");
        Throws<ArgumentOutOfRangeException>(() => new AbilityCastSettings(-1f, 0f, 0f), "negative resource cost rejected");
        Throws<ArgumentOutOfRangeException>(() => new AbilityCastSettings(0f, float.NaN, 0f), "NaN cooldown rejected");
        Throws<ArgumentOutOfRangeException>(() => new AbilityCastSettings(0f, 0f, float.PositiveInfinity), "infinite XP rejected");
        var cooldowns = new AbilityCooldowns();
        Check(cooldowns.IsReady("shift", 10f), "new ability is ready");
        cooldowns.Start("shift", 10f, 2f);
        Check(!cooldowns.IsReady("shift", 11.99f), "cooldown prevents early reuse");
        Check(cooldowns.IsReady("shift", 12f), "cooldown expires at exact boundary");
        Check(cooldowns.IsReady("other", 10f), "cooldown is isolated by ability ID");
        var otherPlayerCooldowns = new AbilityCooldowns();
        Check(otherPlayerCooldowns.IsReady("shift", 11f), "Player A cooldown does not block Player B Shift");
        otherPlayerCooldowns.Start("shift", 11f, 5f);
        Check(cooldowns.IsReady("shift", 12f) && !otherPlayerCooldowns.IsReady("shift", 12f),
            "simultaneous players retain independent cooldown end times");
        cooldowns.Start("shift", 12f, 0f);
        Check(!otherPlayerCooldowns.IsReady("shift", 12f), "Player A recast cannot reset Player B cooldown");
        Check(new AbilityCooldowns().IsReady("shift", 0f), "new character lifetime has no stale cooldown");
        Check(cooldowns.IsReady("shift", 12f), "zero cooldown allows immediate reuse");
        var firstCharacter = new PlayerSorceryData { version = 1 };
        var secondCharacter = new PlayerSorceryData { version = 1 };
        Check(!firstCharacter.abilities.shift.airShiftEnabled, "Air Shift defaults locked");
        firstCharacter.abilities.shift.airShiftEnabled = true;
        Check(!secondCharacter.abilities.shift.airShiftEnabled, "modifier objects are not shared by characters");
        Check(new PlayerSorceryData().version == 0, "missing serialized version cannot silently become version 1");
        var down = new HashSet<KeyCode> { KeyCode.G };
        var held = new HashSet<KeyCode> { KeyCode.G, KeyCode.W, KeyCode.LeftShift, KeyCode.Mouse1 };
        var plain = new KeyboardShortcut(KeyCode.G);
        var modified = new KeyboardShortcut(KeyCode.G, KeyCode.LeftControl);
        Check(GameplayShortcut.IsDown(plain, down.Contains, held.Contains), "cast while moving, sprinting and blocking");
        held.Add(KeyCode.A);
        held.Add(KeyCode.Space);
        Check(GameplayShortcut.IsDown(plain, down.Contains, held.Contains), "diagonal movement and jump do not block cast");
        Check(!GameplayShortcut.IsDown(modified, down.Contains, held.Contains), "required modifier remains mandatory");
        held.Add(KeyCode.LeftControl);
        Check(GameplayShortcut.IsDown(modified, down.Contains, held.Contains), "modified shortcut works while other inputs are held");
        var twoModifiers = new KeyboardShortcut(KeyCode.G, KeyCode.LeftControl, KeyCode.LeftAlt);
        Check(!GameplayShortcut.IsDown(twoModifiers, down.Contains, held.Contains), "all required modifiers must be held");
        held.Add(KeyCode.LeftAlt);
        Check(GameplayShortcut.IsDown(twoModifiers, down.Contains, held.Contains), "multiple modifiers permit extra held keys");
        down.Clear();
        Check(!GameplayShortcut.IsDown(plain, down.Contains, held.Contains), "holding cast key does not repeatedly cast");
        down.Add(KeyCode.LeftControl);
        Check(!GameplayShortcut.IsDown(modified, down.Contains, held.Contains), "pressing modifier after held main key does not cast");
        down.Add(KeyCode.H);
        Check(GameplayShortcut.IsDown(new KeyboardShortcut(KeyCode.H), down.Contains, held.Contains), "switch ability also works during movement");
        Check(!GameplayShortcut.IsDown(KeyboardShortcut.Empty, down.Contains, held.Contains), "unbound shortcut remains disabled");
        Check(!ShiftSurfacePolicy.IsSuitable(true, 1f, 0.01f, 0f, 0.01f),
            "upward Air Shift from flat ground does not select the starting floor");
        Check(!ShiftSurfacePolicy.IsSuitable(true, 0.1f, 0f, 0f, 0.01f),
            "even a slight upward Air Shift ignores same-level ground");
        Check(!ShiftSurfacePolicy.IsSuitable(true, 0.5f, 5f, 2f, 0.01f),
            "upward Air Shift does not snap onto lower ground");
        Check(ShiftSurfacePolicy.IsSuitable(true, 0.5f, 0f, 3f, 0.01f),
            "reachable elevated roof retains priority during upward Air Shift");
        Check(!ShiftSurfacePolicy.IsSuitable(true, 1f, 3.01f, 3f, 0.01f),
            "upward Air Shift can depart a roof without selecting it again");
        Check(!ShiftSurfacePolicy.IsSuitable(true, 0.5f, 0f, 0.005f, 0.01f),
            "contact-height jitter does not make the starting floor an elevated target");
        Check(ShiftSurfacePolicy.IsSuitable(false, 0.5f, 0f, 0f, 0.01f),
            "surface-only Shift keeps its existing ground fallback");
        Check(ShiftSurfacePolicy.IsSuitable(true, 0f, 0f, 0f, 0.01f),
            "horizontal Air Shift still prefers ordinary ground");
        Check(ShiftSurfacePolicy.IsSuitable(true, -0.5f, 5f, 0f, 0.01f),
            "downward Air Shift still prefers lower supporting surfaces");
        foreach (var resource in new[] {
            ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.SorcerersMarkRune,
            ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.ShiftRune })
        using (var embedded = typeof(ReddeqsUtilitySorcery.Core.ModConstants).Assembly.GetManifestResourceStream(resource))
        {
            Check(embedded != null, resource + " is embedded in the actual mod DLL");
            var pngHeader = new byte[26];
            Check(embedded.Read(pngHeader, 0, pngHeader.Length) == pngHeader.Length, "embedded rune contains PNG metadata");
            Check(pngHeader[0] == 137 && pngHeader[1] == 80 && pngHeader[2] == 78 && pngHeader[3] == 71,
                "embedded rune has PNG signature");
            Check(pngHeader[16] == 0 && pngHeader[17] == 0 && pngHeader[18] == 1 && pngHeader[19] == 0
                && pngHeader[20] == 0 && pngHeader[21] == 0 && pngHeader[22] == 1 && pngHeader[23] == 0,
                "embedded rune retains 256 by 256 dimensions");
            Check(pngHeader[24] == 8 && pngHeader[25] == 6, "embedded PNG retains eight-bit RGBA transparency");
        }
        ProgressionChecks();
        System.Console.WriteLine("Passed " + checks + " checks.");
    }

    private static void ProgressionChecks()
    {
        var a = new PlayerSorceryData { version = 2 };
        var b = new PlayerSorceryData { version = 2 };
        Check(SorceryProgression.Selected(a) == null, "uninitiated character cannot cast");
        Check(!SorceryProgression.Learn(a, "shift"), "learning requires initiation");
        Check(SorceryProgression.Initiate(a) && a.slots.Count == 1 && a.highestUnlockedMarkTier == 1,
            "initiation opens only Slot 1 and Tier 1");
        Check(!a.FirstAwakeningCompleted && a.learnedAbilities.Count == 0, "debug initiation does not awaken or learn Shift");
        Check(SorceryProgression.Initiate(a) && a.slots.Count == 1, "reopening cannot duplicate slots");
        Check(!SorceryProgression.Assign(a, 1, "shift"), "unlearned ability cannot be assigned");
        Check(SorceryProgression.Learn(a, "shift") && !SorceryProgression.Learn(a, "shift"), "learning is idempotent");
        Check(SorceryProgression.Selected(a) == null, "learning alone does not select an ability");
        Check(SorceryProgression.Assign(a, 1, "shift") && SorceryProgression.Selected(a) == "shift", "assigned learned ability becomes usable");
        Check(!SorceryProgression.SetParameter(b, "shift", "airShift", true), "unlearned modifiers cannot be changed");
        Check(!SorceryProgression.SetParameter(a, "shift", "airShift", true), "learning an ability does not grant its modifier");
        Check(SorceryProgression.LearnModifier(a, "shift", "airShift"), "modifier learning is separate from activation");
        Check(SorceryProgression.SetParameter(a, "shift", "airShift", true)
            && SorceryProgression.Parameter(a, "shift", "airShift"), "learned parameter can be enabled");
        Check(!b.initiated && b.slots.Count == 0 && !SorceryProgression.Parameter(b, "shift", "airShift"),
            "player A cannot change player B progression");
        SorceryProgression.Initiate(a);
        var json = SorceryDataCodec.Serialize(a);
        var restored = SorceryDataCodec.Deserialize(json, out var repaired);
        Check(restored.version == 2 && restored.initiated
            && restored.highestUnlockedMarkTier == 1 && SorceryProgression.Selected(restored) == "shift"
            && SorceryProgression.Parameter(restored, "shift", "airShift"), "all progression model fields round-trip through JSON");
        Check(SorceryProgression.SetParameter(restored, "shift", "airShift", false)
            && !SorceryProgression.Parameter(restored, "shift", "airShift"), "modifier OFF is explicit and persists");
        Check(SorceryProgression.Assign(restored, 1, null) && SorceryProgression.Selected(restored) == null,
            "emptying a slot disables casting without forgetting the learned ability");
        var legacy = new PlayerSorceryData { version = 1 };
        legacy.abilities.shift.airShiftEnabled = true;
        SorceryProgression.MigrateVersionOne(legacy);
        Check(legacy.version == 2 && !legacy.initiated && !legacy.FirstAwakeningCompleted, "v1 migration requires new initiation and does not grant awakening");
        SorceryProgression.Initiate(legacy);
        SorceryProgression.Learn(legacy, "shift");
        Check(SorceryProgression.Parameter(legacy, "shift", "airShift"), "legacy Air Shift survives migration and learning");
        a.slots.Add(new AbilitySlotState { id = 3, abilityId = "second" });
        a.slots.Add(new AbilitySlotState { id = 2 });
        SorceryProgression.Learn(a, "second");
        Check(SorceryProgression.Switch(a) && a.activeSlot == 3 && SorceryProgression.Switch(a) && a.activeSlot == 1,
            "slot switching is deterministic and skips empty slots");
        Check(SorceryProgression.LearnModifier(a, "shift", "second_parameter")
            && SorceryProgression.SetParameter(a, "shift", "second_parameter", true)
            && SorceryProgression.Parameter(a, "shift", "airShift")
            && SorceryProgression.Parameter(a, "shift", "second_parameter"), "one ability supports independent parameters");
        Func<int, double> requirement = level => Math.Pow(level + 1, 1.5) * 0.5 + 0.5;
        Check(ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(0, 0, requirement) == 0,
            "native XP diagnostic starts at zero");
        Check(ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(1, 2, requirement) == requirement(0) + 2,
            "native XP diagnostic includes completed levels and current accumulator");
        var copy = SorceryDataCodec.Copy(a);
        copy.slots[0].abilityId = null;
        copy.learnedAbilities[0].parameters[0].enabled = false;
        Check(a.slots[0].abilityId == "shift" && SorceryProgression.Parameter(a, "shift", "airShift"),
            "production snapshot isolates nested lists and modifier state");
        Check(json.Contains("\"slots\"") && json.Contains("\"learnedAbilities\"") && json.Contains("\"parameters\""),
            "production serialized JSON actually includes nested progression fields");
        var legacyReload = SorceryDataCodec.Copy(new PlayerSorceryData { version = 1,
            abilities = new AbilityModifiers { shift = new ShiftModifierState { airShiftEnabled = true } } });
        SorceryProgression.MigrateVersionOne(legacyReload);
        SorceryProgression.Initiate(legacyReload);
        SorceryProgression.Learn(legacyReload, "shift");
        Check(SorceryProgression.Parameter(legacyReload, "shift", "airShift"), "production codec retains the versioned Air Shift boolean state");
        Throws<ArgumentOutOfRangeException>(() => ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(float.NaN, 0, requirement),
            "invalid native skill state cannot be reported as valid XP");
    }

    private sealed class TestAbility : IUtilityAbility
    {
        public AbilityDefinition Definition { get; }
        public TestAbility(string id) => Definition = new AbilityDefinition(id, "$name", "$description");
        public AbilityResult Validate(AbilityContext context) => AbilityResult.Succeeded();
        public AbilityResult Execute(AbilityContext context) => AbilityResult.Succeeded();
    }
}
