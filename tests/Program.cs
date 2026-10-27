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

    private static void Main()
    {
        ShiftNamingChecks.Run(Check);
        InternalIdentifierChecks.Run(Check);
        PrefabIdChecks.Run(Check);
        TranceLayoutChecks.Run(Check);
        ConfigReloadChecks.Run(Check);
        ProgressionFoundationChecks.Run(Check);
        MarkClaimChecks.Run(Check);
        EarlyProgressionChecks.Run(Check);
        RunicBearChecks.Run(Check);
        TelekineticBindingsChecks.Run(Check);
        DefensiveShiftChecks.Run(Check);
        PassiveIndicatorChecks.Run(Check);
        OffensiveShiftChecks.Run(Check);
        TranceAudioChecks.Run(Check);
        AudioChecks.Run(Check);
        EffectsChecks.Run(Check);
        MarkReactionChecks.Run(Check);
        SorceryVisualChecks.Run(Check);
        InventoryRecoveryChecks.Run(Check);
        TelekinesisChecks.Run(Check);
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
        Check(ShiftBalance.Interpolate(0f, 10f, 20f) == 10f, "skill 0 range is 10 m");
        Check(ShiftBalance.Interpolate(50f, 10f, 20f) == 15f, "skill 50 range is 15 m");
        Check(ShiftBalance.Interpolate(100f, 10f, 20f) == 20f, "skill 100 range is 20 m");
        Check(ShiftBalance.Interpolate(0f, 20f, 10f) == 20f, "skill 0 cost is 20 Eitr");
        Check(ShiftBalance.Interpolate(50f, 20f, 10f) == 15f, "skill 50 cost is 15 Eitr");
        Check(ShiftBalance.Interpolate(100f, 20f, 10f) == 10f, "skill 100 cost is 10 Eitr");
        Check(ShiftBalance.Interpolate(25f, 20f, 10f) == 17.5f, "fractional cost remains a float");
        Check(ShiftBalance.Interpolate(-10f, 10f, 20f) == 10f, "negative skill clamps to zero");
        Check(ShiftBalance.Interpolate(110f, 10f, 20f) == 20f, "over-cap skill clamps to 100");
        Check(ShiftBalance.Interpolate(50f, 4f, 8f) == 6f, "custom balance endpoints are used");
        Throws<ArgumentOutOfRangeException>(() => ShiftBalance.Interpolate(float.NaN, 10f, 20f), "invalid skill rejected");
        Throws<ArgumentOutOfRangeException>(() => ShiftBalance.Interpolate(0f, float.NaN, 20f), "invalid config rejected");
        Check(default(AbilityCastSettings).EitrCost == 0f && default(AbilityCastSettings).SkillGain == 0f,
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
        var focuses = new ReddeqsUtilitySorcery.Equipment.SorceryFocusRegistry();
        Check(!focuses.TryGetStats("missing", out _), "unknown prefab cannot satisfy Focus classification");
        Check(!focuses.TryGetStats(null, out _), "null prefab is not a Focus");
        var bonus = 20f;
        focuses.Register("test_focus", () => new ReddeqsUtilitySorcery.Equipment.SorceryFocusStats(bonus));
        Check(focuses.TryGetStats("test_focus", out var focus) && focus.MaxEitrBonus == 20f,
            "registered Focus owns its configured Eitr stat");
        bonus = 40f;
        Check(focuses.TryGetStats("test_focus", out focus) && focus.MaxEitrBonus == 40f,
            "Focus stat responds to config changes without accumulating a bonus");
        Check(!focuses.TryGetStats("TEST_FOCUS", out _), "prefab identity is ordinal and independent of localization");
        focuses.Register("second_focus", () => new ReddeqsUtilitySorcery.Equipment.SorceryFocusStats(5f));
        Check(focuses.TryGetStats("second_focus", out focus) && focus.MaxEitrBonus == 5f,
            "a second definition needs no ability-specific changes");
        Throws<ArgumentException>(() => focuses.Register("test_focus", () => default), "duplicate Focus ID is rejected");
        Throws<ArgumentException>(() => focuses.Register("", () => default), "empty Focus ID is rejected");
        Throws<ArgumentNullException>(() => focuses.Register("invalid", null), "missing Focus stat provider is rejected");
        Throws<ArgumentOutOfRangeException>(() => new ReddeqsUtilitySorcery.Equipment.SorceryFocusStats(-1f), "negative Focus bonus is rejected");
        Throws<ArgumentOutOfRangeException>(() => new ReddeqsUtilitySorcery.Equipment.SorceryFocusStats(float.NaN), "NaN Focus bonus is rejected");
        Throws<ArgumentOutOfRangeException>(() => new ReddeqsUtilitySorcery.Equipment.SorceryFocusStats(float.PositiveInfinity), "infinite Focus bonus is rejected");
        Check(!focuses.TryGetVisual("test_focus", out _), "legacy Focus definition remains valid without a visual");
        Check(!focuses.TryGetVisual(null, out _), "missing replicated Focus ID has no visual");
        Check(!focuses.TryGetVisual("unregistered_remote_id", out _), "unknown remote Focus cannot create a visual");
        var visual = new ReddeqsUtilitySorcery.Equipment.SorceryFocusVisualDefinition("test_visual",
            new Vector3(0f, 0.025f, -0.07f), Vector3.zero, Vector3.one);
        focuses.Register("visual_focus", () => new ReddeqsUtilitySorcery.Equipment.SorceryFocusStats(20f), visual);
        Check(focuses.Contains("visual_focus") && focuses.TryGetVisual("visual_focus", out var selectedVisual)
            && ReferenceEquals(selectedVisual, visual), "stable Focus ID resolves its own visual definition");
        Check(visual.PrefabId == "test_visual", "equipped item ID is independent of rendering prefab ID");
        Check(focuses.TryGetStats("visual_focus", out focus) && focus.MaxEitrBonus == 20f,
            "adding a visual preserves the gameplay stat provider");
        Check(!focuses.TryGetVisual("VISUAL_FOCUS", out _), "replicated Focus ID uses ordinal identity");
        Throws<ArgumentException>(() => new ReddeqsUtilitySorcery.Equipment.SorceryFocusVisualDefinition("",
            Vector3.zero, Vector3.zero, Vector3.one), "empty visual prefab ID is rejected");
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
        var iconSource = new Color32[256 * 256];
        for (var y = 32; y < 224; ++y) iconSource[y * 256 + 128] = new Color32(255, 255, 255, 255);
        var iconPixels = ReddeqsUtilitySorcery.Items.SorcerersMarkIconPixels.Build(iconSource, 256, 256);
        Check(iconPixels.Length == 256 * 256, "inventory rune icon retains full canvas dimensions");
        Check(iconPixels[128 * 256 + 128].a > 150, "inventory rune core remains readable after resampling");
        Check(iconPixels[128 * 256 + 134].a > 0 && iconPixels[128 * 256 + 134].a < iconPixels[128 * 256 + 128].a,
            "inventory rune has a faint blurred halo beyond the sharp core");
        Check(iconPixels[0].a == 0 && iconPixels[255 * 256 + 255].a == 0, "inventory icon corners stay transparent");
        var iconCore = iconPixels[128 * 256 + 128];
        Check(iconCore.b > iconCore.g && iconCore.g > iconCore.r, "inventory rune tint is pale blue");
        Throws<ArgumentException>(() => ReddeqsUtilitySorcery.Items.SorcerersMarkIconPixels.Build(iconSource, 1, 1),
            "invalid inventory icon dimensions are rejected");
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
        Check(!a.firstMarkClaimed && a.learnedAbilities.Count == 0, "initiation does not automatically give Mark or learn Shift");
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
        a.firstMarkClaimed = true;
        SorceryProgression.Initiate(a);
        Check(a.firstMarkClaimed, "reopening never resets free Mark claim");
        var json = SorceryDataCodec.Serialize(a);
        var restored = SorceryDataCodec.Deserialize(json, out var repaired);
        Check(restored.version == 2 && restored.initiated && restored.firstMarkClaimed
            && restored.highestUnlockedMarkTier == 1 && SorceryProgression.Selected(restored) == "shift"
            && SorceryProgression.Parameter(restored, "shift", "airShift"), "all progression model fields round-trip through JSON");
        Check(SorceryProgression.SetParameter(restored, "shift", "airShift", false)
            && !SorceryProgression.Parameter(restored, "shift", "airShift"), "modifier OFF is explicit and persists");
        Check(SorceryProgression.Assign(restored, 1, null) && SorceryProgression.Selected(restored) == null,
            "emptying a slot disables casting without forgetting the learned ability");
        var legacy = new PlayerSorceryData { version = 1 };
        legacy.abilities.shift.airShiftEnabled = true;
        SorceryProgression.MigrateVersionOne(legacy);
        Check(legacy.version == 2 && !legacy.initiated && !legacy.firstMarkClaimed, "v1 migration requires new initiation and keeps reward unclaimed");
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
        for (var level = 0; level <= 100; level++)
        {
            var accumulator = level == 100 ? 0f : (float)(requirement(level) * 0.37);
            var total = ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(level, accumulator, requirement);
            ReddeqsUtilitySorcery.Skills.SkillProgressMath.Decode(total, requirement, out var decodedLevel, out var decodedAccumulator);
            Check(Math.Abs(ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(decodedLevel, decodedAccumulator, requirement) - total)
                < Math.Max(0.0001, total * 0.000001), "native XP curve round-trip at level " + level);
            ReddeqsUtilitySorcery.Skills.SkillProgressMath.Decode(total * 0.9, requirement, out decodedLevel, out decodedAccumulator);
            var after = ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(decodedLevel, decodedAccumulator, requirement);
            Check(Math.Abs(after - total * 0.9) < Math.Max(0.0001, total * 0.000001), "Mark cost removes exactly 10% total progress at level " + level);
        }
        var brokenPayload = "{\"version\":2,\"initiated\":true,\"firstMarkClaimed\":false,\"highestUnlockedMarkTier\":1,\"activeSlot\":1}";
        var recovered = SorceryDataCodec.Deserialize(brokenPayload, out var recoveredPayload);
        Check(recoveredPayload && recovered.slots.Count == 1 && recovered.slots[0].id == 1
            && recovered.initiated && !recovered.firstMarkClaimed && recovered.highestUnlockedMarkTier == 1,
            "exact observed Unity save recovers initiation without changing reward claim");
        Check(SorceryProgression.Learn(recovered, "shift") && SorceryProgression.Assign(recovered, 1, "shift"),
            "recovered character can learn and assign Shift");
        recovered.firstMarkClaimed = true;
        var recoveredReload = SorceryDataCodec.Copy(recovered);
        Check(recoveredReload.firstMarkClaimed && SorceryProgression.Selected(recoveredReload) == "shift",
            "production codec preserves learned slot and free Mark claim across reload");
        var claimedPayload = brokenPayload.Replace("\"firstMarkClaimed\":false", "\"firstMarkClaimed\":true");
        var claimedRecovery = SorceryDataCodec.Deserialize(claimedPayload, out var recoveredClaimed);
        Check(recoveredClaimed && claimedRecovery.firstMarkClaimed, "recovery never reopens an already claimed free Mark");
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
        var fractional = ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(23.7f, 2.5f, requirement);
        ReddeqsUtilitySorcery.Skills.SkillProgressMath.Decode(fractional * 0.9, requirement, out var reducedLevel, out var reducedAccumulator);
        Check(Math.Abs(ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(reducedLevel, reducedAccumulator, requirement) / fractional - 0.9) < 0.000001,
            "fractional level after vanilla death penalty retains exact XP cost");
        Throws<ArgumentOutOfRangeException>(() => ReddeqsUtilitySorcery.Skills.SkillProgressMath.Total(float.NaN, 0, requirement),
            "invalid native skill state cannot be charged");
        Throws<ArgumentOutOfRangeException>(() => ReddeqsUtilitySorcery.Skills.SkillProgressMath.Decode(-1, requirement, out _, out _),
            "XP conversion cannot create negative progress");
    }

    private sealed class TestAbility : IUtilityAbility
    {
        public AbilityDefinition Definition { get; }
        public TestAbility(string id) => Definition = new AbilityDefinition(id, "$name", "$description");
        public AbilityResult Validate(AbilityContext context) => AbilityResult.Succeeded();
        public AbilityResult Execute(AbilityContext context) => AbilityResult.Succeeded();
    }
}
