using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;
using Mono.Cecil;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Input;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Localization;

internal static class TranceInfoPanelChecks
{
    internal static void Fragments(Action<bool, string> check)
    {
        using var module = ModuleDefinition.ReadModule(typeof(TranceLayout).Assembly.Location);
        var constructor = module.Types.Single(t => t.Name == "TranceInfoPanelView").Methods.Single(m => m.IsConstructor && !m.IsStatic);
        bool Calls(string type, string name) => constructor.Body.Instructions
            .Any(i => i.Operand is MethodReference call && call.DeclaringType.Name == type && call.Name == name);
        const string iconPath = "effects/glow.png";
        check(constructor.Body.Instructions.Any(i => Equals(i.Operand, iconPath)
                && i.Next?.Operand is MethodReference call
                && call.DeclaringType.Name == "TranceAssetRegistry" && call.Name == "Get")
            && !Calls("ObjectDB", "GetItemPrefab") && !Calls("ItemData", "GetIcon"),
            "Trance fragments: fixed header uses its own transparent icon, independent of native item registration");
        using var icon = typeof(TranceLayout).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Trance.effects.glow.png");
        check(icon != null && icon.Length > 0, "Trance fragments: header icon is embedded in the compiled mod");
        check(TranceLayout.InfoFragmentGap >= 8
            && TranceLayout.InfoFragmentTextWidth + TranceLayout.InfoFragmentGap + TranceLayout.InfoFragmentIconSize <= TranceLayout.InfoFragmentHeaderWidth,
            "Trance fragments: count and right-edge icon occupy separate non-overlapping rectangles");
        check(Calls("Text", "set_resizeTextForBestFit") && Calls("Text", "set_resizeTextMinSize")
            && Calls("Text", "set_resizeTextMaxSize") && Calls("Text", "set_verticalOverflow"),
            "Trance fragments: long balances fit within the count rectangle instead of spilling onto the icon");
    }
    internal static void Run(Action<bool, string> check)
    {
        Fragments(check);
        using var mod = ModuleDefinition.ReadModule(typeof(TranceLayout).Assembly.Location);
        MethodDefinition Method(string type, string name) => mod.Types.Single(t => t.Name == type).Methods.SingleOrDefault(m => m.Name == name);
        bool Calls(MethodDefinition method, string type, string name) => method != null && method.HasBody
            && method.Body.Instructions.Any(i => i.Operand is MethodReference r && r.DeclaringType.Name == type && r.Name == name);
        var mark = Method("SorceryUI", "RenderMark");
        check(!mark.Body.Instructions.Any(i => Equals(i.Operand, SorceryLocalizationKeys.UI.MarkAwakened)
                || Equals(i.Operand, SorceryLocalizationKeys.UI.ConcentrationRested)
                || Equals(i.Operand, SorceryLocalizationKeys.UI.ConcentrationResting))
            && mark.Body.Instructions.Any(i => Equals(i.Operand, SorceryLocalizationKeys.UI.ConcentrationRegen)),
            "Trance Mark: retain base regeneration without awakened/Rested/Resting rows");
        check(mark.Body.Instructions.Count(i => i.Operand is MethodReference r && r.DeclaringType.Name == "TranceInfoPanelView"
                && r.Name == "KeyboardBinding") == 2
            && Calls(Method("SorceryUI", "Update"), "SorceryUI", "UpdateKeyBinding")
            && mod.Types.Single(t => t.Name == "SorceryUI").Methods.Any(m => m.Name == "Close"
                && Calls(m, "SorceryUI", "CancelKeyBinding")),
            "Trance Mark: two live rebinding controls, processed only while open and cleared on exit");
        check(TranceKeyBinding.TryCapture(k => k == KeyCode.F, k => k == KeyCode.LeftControl, out var shortcut)
            && shortcut.MainKey == KeyCode.F && shortcut.Modifiers.SequenceEqual(new[] { KeyCode.LeftControl }),
            "Trance Mark: capture a new key and its held shortcut modifiers");
        check(!TranceKeyBinding.TryCapture(k => k == KeyCode.Escape || k == KeyCode.Mouse0 || k == KeyCode.Mouse1 || k == KeyCode.LeftShift,
                _ => false, out _), "Trance Mark: Escape, primary mouse clicks and standalone modifiers cannot become bindings");
        foreach (var key in new[] { KeyCode.Mouse2, KeyCode.Mouse3, KeyCode.Mouse4 })
        {
            check(TranceKeyBinding.TryCapture(k => k == key, _ => false, out var mouseShortcut)
                && mouseShortcut.MainKey == key && GameplayShortcut.IsDown(mouseShortcut, k => k == key, _ => false)
                && !GameplayShortcut.IsDown(mouseShortcut, _ => false, k => k == key),
                "Trance Mark: physical mouse button can be rebound and triggers once on press");
        }
        check(GameplayShortcut.MouseButtonIndex(KeyCode.Mouse3) == 3
            && GameplayShortcut.MouseButtonIndex(KeyCode.Mouse4) == 4
            && GameplayShortcut.MouseButtonIndex(KeyCode.G) == -1,
            "Trance Mark: Mouse 4/5 correspond to Unity's zero-based Mouse3/4");
        check(TranceKeyBinding.Conflicts(shortcut, new KeyboardShortcut(KeyCode.F, KeyCode.LeftAlt))
            && !TranceKeyBinding.Conflicts(shortcut, new KeyboardShortcut(KeyCode.H)),
            "Trance Mark: shared main keys conflict even with different modifiers");
        UnityEngine.UI.ColorBlock Palette(bool textured, bool reduced) =>
            TranceInfoPanelView.ControlColors(textured, reduced);
        foreach (bool textured in new[] { true, false })
        {
            var regular = Palette(textured, false);
            var quiet = Palette(textured, true);
            foreach (var palette in new[] { regular, quiet })
            {
                float peak = textured ? 104f / 255f : 1f;
                float hoverAlpha = peak * palette.highlightedColor.a;
                float downAlpha = peak * palette.pressedColor.a;
                check(palette.normalColor.a == 0f && palette.disabledColor.a == 0f &&
                    palette.selectedColor.a == 0f && palette.colorMultiplier == 1f,
                    "no idle, disabled or leftover selected backing in a trance card");
                check(hoverAlpha >= .12f && downAlpha >= hoverAlpha + .08f && downAlpha <= .40f &&
                    palette.highlightedColor.g > palette.pressedColor.g && palette.fadeDuration == 0f,
                    "hover shows a cool wash and pressing immediately deepens it");
            }
            check(quiet.highlightedColor.a < regular.highlightedColor.a &&
                quiet.pressedColor.a < regular.pressedColor.a,
                "reduced presentation remains readable without the full contact intensity");
        }
        var style = Method("TranceInfoPanelView", "StyleControl");
        var actionButton = Method("TranceInfoPanelView", "ActionButton");
        check(Calls(actionButton, "TranceInfoPanelView", "StyleControl") &&
            Calls(style, "TranceInfoPanelView", "ControlColors") &&
            Calls(style, "TranceAssetRegistry", "Get") &&
            Calls(style, "LocalPresentationSettings", "get_Reduced") &&
            Calls(style, "Selectable", "set_targetGraphic") && Calls(style, "Selectable", "set_colors") &&
            Calls(style, "Color", "get_white") &&
            style.Body.Instructions.Any(i => Equals(i.Operand, "effects/glow.png")) &&
            !Calls(actionButton, "Selectable", "set_targetGraphic"),
            "one nontransparent image receives the tint instead of darkening the button label");
        check(Calls(actionButton, "TranceWidgets", "Button") &&
            Calls(Method("TranceWidgets", "Button"), "TranceWidgets", "AddClickSound") &&
            new[] { ".ctor", "Action", "DetailAction", "KeyboardBinding" }.All(name =>
                Calls(Method("TranceInfoPanelView", name), "TranceInfoPanelView", "ActionButton")) &&
            new[] { "Label", "Statistics", "Separator", "StyleText", "SetFragments" }.All(name =>
                !Calls(Method("TranceInfoPanelView", name), "TranceInfoPanelView", "StyleControl")),
            "only clickable actions, including Close and the shortcut value, opt into feedback");
        var panelCtor = Method("TranceInfoPanelView", ".ctor");
        check(Calls(panelCtor, "TranceInfoPanelView", "ScrollColors"),
            "scroll handle has separate immediate hover and drag colors");
        check(panelCtor.Body.Instructions.Any(i => i.Operand is GenericInstanceMethod add &&
                add.Name == "AddComponent" && add.GenericArguments.Any(t => t.Name == "TranceScrollbarClickSound")) &&
            Calls(Method("TranceScrollbarClickSound", "OnPointerDown"), "TranceWidgets", "PlayClickSound") &&
            Calls(Method("TranceScrollbarClickSound", "OnPointerDown"), "Selectable", "IsInteractable"),
            "scrollbar uses the native click on a valid pointer press, not continuous value changes");
        check(Calls(Method("TranceWidgets", "AddClickSound"), "TranceWidgets", "ClickPrefab") &&
            Calls(Method("TranceWidgets", "PlayClickSound"), "TranceWidgets", "ClickPrefab"),
            "card selectables and scrollbar share the same native click prefab");
        var scrollTint = TranceInfoPanelView.ScrollColors(UnityEngine.UI.ColorBlock.defaultColorBlock);
        var handle = TranceInfoPanelView.ScrollHandleInk;
        var idle = handle * scrollTint.normalColor;
        var hot = handle * scrollTint.highlightedColor;
        var down = handle * scrollTint.pressedColor;
        check(Mathf.Abs(idle.a - .525f) < .001f && hot.a > idle.a && down.a > idle.a &&
            hot.g > down.g + .2f && scrollTint.fadeDuration == 0f,
            "scrollbar keeps idle opacity and clearly distinguishes drag after tinting");
        var perception = Method("TranceInfoPanelView", "PerceptionToggle").Body.Instructions;
        var checkboxPosition = perception.SkipWhile(i => !Equals(i.Operand, "Checkbox"))
            .First(i => i.Operand is MethodReference r && r.DeclaringType.Name == "Vector2" && r.Name == ".ctor");
        var imageCount = perception.Count(i => i.Operand is MethodReference r
            && r.DeclaringType.Name == "TranceWidgets" && r.Name == "Image");
        check(Equals(checkboxPosition.Previous.Operand, 0f) && imageCount == 2,
            $"Trance perception: only the frame and fill of the left checkbox, centered beside the label (images: {imageCount}, y: {checkboxPosition.Previous.Operand})");
        foreach (string toggleName in new[] { "PerceptionToggle", "VisibilityToggle" })
        {
            var rowMethod = Method("TranceInfoPanelView", toggleName);
            var ops = rowMethod.Body.Instructions;
            int OpIndex(string name) => ops.ToList().FindIndex(i => i.Operand is MethodReference call && call.Name == name);
            check(OpIndex("set_isOn") >= 0 && OpIndex("AddClickSound") > OpIndex("set_isOn") &&
                OpIndex("AddListener") > OpIndex("AddClickSound"),
                toggleName + ": native click registers after initial state and before the user action");
            check(Calls(rowMethod, "TranceInfoPanelView", "StyleControl") &&
                !Calls(rowMethod, "Selectable", "set_targetGraphic") &&
                ops.Any(i => i.Operand is GenericInstanceMethod add && add.Name == "AddComponent" &&
                    add.GenericArguments.Any(t => t.FullName == "UnityEngine.UI.Image")),
                toggleName + ": one row surface takes hover and press, not the transparent checkbox");
            check(ops.Count(i => i.Operand is FieldReference field && field.DeclaringType.Name == "Toggle" &&
                    field.Name == "graphic" && i.OpCode.Code == Mono.Cecil.Cil.Code.Stfld) == 1 &&
                ops.Any(i => i.Operand is FieldReference mode && mode.Name == "toggleTransition" &&
                    i.OpCode.Code == Mono.Cecil.Cil.Code.Stfld && i.Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0) &&
                ops.Count(i => i.Operand is MethodReference call && call.Name == "AddListener") == 1 &&
                ops.Count(i => i.Operand is MethodReference image && image.DeclaringType.Name == "TranceWidgets" &&
                    image.Name == "Image") == 2,
                toggleName + ": retain one state mark, one callback and no duplicate category dot");
        }
        check(Calls(Method("SorceryUI", "ShowInfo"), "TranceInfoPanelView", "SetFragments"),
            "Trance: every information page refreshes the fixed fragment counter");
        check(Method("SorceryUI", "RenderLevels") == null
            && Calls(Method("SorceryUI", "RenderMarkUpgrade"), "TranceInfoPanelView", "Action")
            && !Calls(Method("SorceryUI", "RenderMarkUpgrade"), "TranceInfoPanelView", "DetailAction")
            && !Method("TranceInfoPanelView", "Statistics").Body.Instructions
                .Any(i => Equals(i.Operand, SorceryLocalizationKeys.UI.StatsHeading)),
            "Trance: only Mark upgrades remain and statistics have no duplicate skill heading");
        var selectOps = Method("SorceryUI", "SelectAstralNode").Body.Instructions.ToList();
        int RouteIndex(string name) => selectOps.FindIndex(i => i.Operand is MethodReference call &&
            call.DeclaringType.Name == "SorceryUI" && call.Name == name);
        int openAt = RouteIndex("BeginSlotAssignment");
        int selectAt = RouteIndex("Select");
        check(openAt >= 0 && openAt < selectAt && RouteIndex("AssignChosenAbility") >= 0 &&
            RouteIndex("AssignChosenAbility") < openAt &&
            !Calls(Method("SorceryUI", "ActivateAstralNode"), "SorceryUI", "BeginSlotAssignment") &&
            Calls(Method("SorceryUI", "BeginSlotAssignment"), "TranceSlotFan", "CanOpen") &&
            !Calls(Method("SorceryUI", "BeginSlotAssignment"), "ProgressionService", "AssignSlot"),
            "first empty-slot click opens the fan before selection without writing or waiting for a second click");
        check(Calls(Method("SorceryUI", "BeginSlotAssignment"), "TranceAstral2DView", "OpenMarkGroup") &&
            !Calls(Method("SorceryUI", "BeginSlotAssignment"), "TranceAstral2DView", "Back") &&
            !Calls(Method("SorceryUI", "SelectAstralNode"), "TranceAstral2DView", "Back") &&
            Calls(Method("SorceryUI", "AssignChosenAbility"), "TranceAstral2DView", "ConfirmSlot") &&
            Calls(Method("SorceryUI", "Update"), "SorceryUI", "CancelSlotAssignment") &&
            !Calls(Method("SorceryUI", "CancelSlotAssignment"), "ProgressionService", "AssignSlot"),
            "Trance fan keeps the Mark open on choice and cancels without a write");
        check(Calls(Method("SorceryUI", "RenderSlot"), "TranceInfoPanelView", "Action") &&
            Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "Select") &&
            Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "AssignChosenAbility") &&
            !Calls(Method("SorceryUI", "ActivateAstralNode"), "SorceryUI", "AssignChosenAbility") &&
            Calls(Method("SorceryUI", "ActivateAstralNode"), "ProgressionService", "AssignSlot") &&
            Calls(Method("SorceryUI", "AssignChosenAbility"), "ProgressionService", "AssignSlot"),
            "single clicks open and choose; double click still clears occupied slots or confirms ability-first assignment");
        check(Calls(Method("SorceryUI", "RenderLockedSlot"), "SorceryProgressionEconomy", "SlotCost")
            && Calls(Method("SorceryUI", "RenderLockedSlot"), "TranceInfoPanelView", "Action")
            && !Calls(Method("SorceryUI", "RenderDebugSlots"), "SorceryProgressionEconomy", "SlotCost"),
            "Trance: locked-slot purchase and its price live on the slot page, not the Mark");
        var visibility = Method("TranceInfoPanelView", "VisibilityToggle");
        check(visibility.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "actions")
            && !visibility.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "details")
            && Calls(Method("TranceInfoPanelView", "End"), "TranceLayout", "InfoDetailsHeight"),
            "Trance: Mark visibility is fixed and the details viewport reserves enough footer space");
        check(!Calls(Method("TranceInfoPanelView", "End"), "Transform", "GetChild"),
            "Trance: footer layout never enumerates Unity children pending deferred destruction");
        check(!mod.Types.Single(t => t.Name == "SorceryUI").Methods.Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Any(i => Equals(i.Operand, SorceryLocalizationKeys.UI.TranceUnassign))
            && !Calls(Method("SorceryUI", "BeginAbilityAssignment"), "ProgressionService", "AssignSlot"),
            "Trance: ability page and double click cannot clear its assigned slots");
        check(Calls(Method("SorceryUI", "AssignChosenAbility"), "SorceryProgression", "FindAbility")
            && !Calls(Method("SorceryUI", "AssignChosenAbility"), "SorceryUI", "Purchase")
            && !Calls(Method("SorceryUI", "AssignChosenAbility"), "SorceryUI", "ToggleModifier"),
            "Trance: choosing an ability requires learning and never buys or toggles a modifier");
        check(Method("SorceryUI", "AssignChosenAbility").Body.Instructions
            .Any(i => Equals(i.Operand, SorceryLocalizationKeys.UI.TranceChooseAbility)),
            "Trance: clicking a modifier during slot assignment prompts for an ability instead of misreporting its learning state");
        foreach (var count in new[] { 0, 1, 2, 3, 4 })
        {
            var bottom = TranceLayout.InfoDetailsTop - TranceLayout.InfoDetailsHeight(count);
            var notice = TranceLayout.InfoNoticeY(count);
            check(TranceLayout.InfoDetailsHeight(count) > 0 && notice + 29 < bottom && TranceLayout.InfoDetailsTop < 362,
                "Trance: details, notice and currency header do not overlap with " + count + " actions");
            if (count == 0) continue;
            check(TranceLayout.InfoActionY(0, count) + 22 < notice - 29
                && TranceLayout.InfoActionY(count - 1, count) - 22 > -373,
                "Trance: fixed actions stay between notice and Close with " + count + " actions");
            for (var i = 1; i < count; i++)
                check(TranceLayout.InfoActionY(i - 1, count) - TranceLayout.InfoActionY(i, count) > 44,
                    "Trance: footer rows have separate click targets with " + count + " actions");
        }
        int? Resolve(PlayerSorceryData state, int? page) => TranceSlotPages.Resolve(state, page);
        var selection = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        selection.slots.Add(new AbilitySlotState { id = 7 });
        check(Resolve(selection, -2) == -2, "Trance slots: unopened selection remains locked");
        selection.slots.Add(new AbilitySlotState { id = 12 });
        check(Resolve(selection, -2) == 12 && Resolve(selection, 7) == 7 && Resolve(selection, null) == null,
            "Trance slots: asynchronous unlock resolves the selected position to its actual saved ID");
        selection.slots.RemoveAt(1);
        check(Resolve(selection, 12) == null && Resolve(selection, -3) == -3,
            "Trance slots: removed saved IDs are cleared without changing other locked positions");
        check(Calls(Method("SorceryUI", "Render"), "TranceSlotPages", "Resolve")
            && Calls(Method("SorceryUI", "ShowInfo"), "TranceSlotPages", "Resolve"),
            "Trance slots: both selection and hover details reconcile delayed slot unlocks");
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(data);
        SorceryProgression.Learn(data, "shift");
        data.fragments = 300;
        var before = SorceryDataCodec.Serialize(data);
        check(SorceryProgressionEconomy.SlotCost(1) == 50 &&
            SorceryProgressionEconomy.SlotCost(2) == 250 &&
            SorceryProgressionEconomy.SlotCost(3) == 0 &&
            !SorceryProgressionEconomy.BuySlot(data, 2) &&
            SorceryDataCodec.Serialize(data) == before,
            "Trance slots: 50/250 displayed costs preserve sequential buying without charging the third slot early");
        check(SorceryProgressionEconomy.BuySlot(data, 1) && data.fragments == 250
            && SorceryProgressionEconomy.BuySlot(data, 2) && data.fragments == 0
            && data.slotFragmentsSpent == 300,
            "Trance slots: normal purchases open one slot each and charge the current fixed prices");
        before = SorceryDataCodec.Serialize(data);
        check(!SorceryProgressionEconomy.BuySlot(data, 2) && SorceryDataCodec.Serialize(data) == before,
            "Trance slots: replay cannot purchase or charge twice");
        check(SorceryProgression.Assign(data, 1, "shift") && SorceryProgression.Assign(data, 2, "shift")
            && SorceryProgression.Assign(data, 2, null) && data.slots[0].abilityId == "shift" && data.slots[1].abilityId == null,
            "Trance slots: clearing the chosen slot preserves another slot with the same ability");
        before = SorceryDataCodec.Serialize(data);
        check(!SorceryProgression.Assign(data, 2, "unlearned") && !SorceryProgression.Assign(data, 99, "shift")
            && SorceryDataCodec.Serialize(data) == before,
            "Trance slots: unknown ability and missing target leave progression untouched");

        var book = new ReddeqsUtilitySorcery.Abilities.AbilityRegistry(_ => { });
        var sight = new ReddeqsUtilitySorcery.Abilities.Clairvoyance.ClairvoyanceAbility();
        book.Register(sight);
        var state = new PlayerSorceryData();
        state.slots.Add(new AbilitySlotState { id = 7, abilityId = sight.Definition.Id });
        state.slots.Add(new AbilitySlotState { id = 42 });
        int Number(int id) => TranceSlotFan.Number(state, id);
        bool Can(int id, string fromAbility = null) => TranceSlotFan.CanOpen(book, state, id, fromAbility);
        check(Number(42) == 2 && Number(7) == 0 && Number(-2) == 0 && Number(99) == 0 && !Can(42),
            "locked, occupied, missing and no-choice cases cannot arm a fan");
        state.learnedAbilities.Add(new LearnedAbilityState { id = "unknown-to-registry" });
        check(!Can(42), "unregistered save entries are not choices");
        state.learnedAbilities.Add(new LearnedAbilityState { id = sight.Definition.Id });
        var untouched = SorceryDataCodec.Serialize(state);
        check(Can(42) && !Can(7), "a learned ability can be reused in a second slot");
        check(!Can(42, sight.Definition.Id) && !Can(-2) && !Can(99) &&
            SorceryDataCodec.Serialize(state) == untouched,
            "checking a first click never writes or hijacks ability-first assignment");
        state.slots[1].abilityId = sight.Definition.Id;
        check(!Can(42), "a slot filled during picking cannot be overwritten by the fan");
        check(Calls(Method("SorceryUI", "RenderSlot"), "TranceSlotFan", "CanOpen") &&
            Calls(Method("SorceryUI", "Render"), "TranceSlotFan", "CanOpen") &&
            Calls(Method("SorceryUI", "AssignChosenAbility"), "TranceSlotFan", "Number"),
            "Trance fan rechecks a real empty slot and rejects an empty selection list");
    }
}
