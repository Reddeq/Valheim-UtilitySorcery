using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.UI;

internal static class TranceAstralFunctionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(Math.Abs(TranceAstralTextFade.Opacity(0f) - .7f) < .0001f &&
            Math.Abs(TranceAstralTextFade.Opacity(TranceAstralTextFade.FadeSeconds) - 1f) < .0001f,
            "astral writing fades in gently without appearing as a UI panel");
        check(TranceAstralTextFade.Opacity(.09f) <
            TranceAstralTextFade.Opacity(.25f) &&
            TranceAstralTextFade.Opacity(10f) == 1f,
            "astral writing animation is monotonic and finishes");
        check(TranceAstralGlyphIgnition.Reveal(-.2f, 0f) == 0f &&
            TranceAstralGlyphIgnition.Reveal(
                TranceAstralGlyphIgnition.RevealSeconds, 1f) == 1f,
            "mist writing begins invisible and ends fully readable");
        check(TranceAstralGlyphIgnition.Reveal(.3f, 0f) >
            TranceAstralGlyphIgnition.Reveal(.3f, 1f),
            "letters ignite progressively across each line instead of fading in as one box");
        check(TranceAstralGlyphIgnition.Flash(.35f, .5f) > .5f &&
            TranceAstralGlyphIgnition.Flash(1.3f, .5f) == 0f,
            "ignition produces a short bright flare without persistent flicker");


        using var mod = ModuleDefinition.ReadModule(typeof(TranceLayout).Assembly.Location);
        var ui = mod.Types.Single(t => t.Name == "SorceryUI");
        var panel = mod.Types.Single(t => t.Name == "TranceInfoPanelView");
        var view = mod.Types.Single(t => t.Name == "TranceAstral2DView");
        MethodDefinition Method(TypeDefinition type, string name) =>
            type.Methods.Single(m => m.Name == name);
        bool Calls(MethodDefinition method, string targetType, string targetMethod) =>
            method.Body.Instructions.Any(i => i.Operand is MethodReference call &&
                call.DeclaringType.Name == targetType && call.Name == targetMethod);

        var closeWithFade = ui.Methods.Single(m =>
            m.Name == "Close" && m.Parameters.Count == 1);
        var exit = mod.Types.Single(t => t.Name == "TranceExitDive");
        check(Calls(closeWithFade, "TranceExitDive", "Begin") &&
            Calls(Method(exit, "LateUpdate"), "TranceExitDive", "RenderPreview"),
            "astral close starts an independent temporary reverse camera");
        check(Calls(Method(ui, "Render"), "TranceAstral2DView", ".ctor") &&
            !Calls(Method(ui, "Render"), "TranceAstralView", ".ctor"),
            "astral mode creates screen-space runes, never the old 3D rune scene");
        check(Calls(Method(view, "Sync"), "TranceAstral2DView", "SameStructure"),
            "astral view reuses 2D Images instead of rebuilding them on selection");
        check(Calls(Method(ui, "Render"), "TranceInfoPanelView", ".ctor") &&
            Calls(Method(ui, "Render"), "SorceryUI", "ShowInfo") &&
            Calls(Method(ui, "Render"), "TranceInfoPanelView", "AttachFog"),
            "2.5D uses the existing progression panel with GPU fog writing attached");
        check(Calls(Method(panel, "StyleAstralText"), "TranceFogWriting", "Register") &&
            Calls(Method(panel, "Begin"), "TranceFogWriting", "Pulse") &&
            Calls(Method(panel, "Begin"), "TranceFogWriting", "CaptureOutgoing"),
            "new ghost writing cross-dissolves existing UI objects without per-letter effects");
        check(Calls(Method(ui, "SelectAstralNode"), "SorceryUI", "AssignChosenAbility") &&
            Calls(Method(ui, "SelectAstralNode"), "SorceryUI", "Select"),
            "single-click rune selection preserves server-validated slot assignment");
        check(Calls(Method(ui, "RenderMarkUpgrade"), "TranceInfoPanelView", "Action") &&
            Calls(Method(ui, "RenderLevels"), "TranceInfoPanelView", "Action") &&
            Calls(Method(ui, "RenderLockedSlot"), "TranceInfoPanelView", "Action"),
            "Mark, power and slot actions are offered through the same existing panel");
        // Actual service calls are inside the action callbacks, which the
        // C# compiler lowers into closure methods (not the Render* method IL).
        check(Calls(Method(ui, "ToggleModifier"), "ProgressionService", "SetModifier") &&
            Calls(Method(ui, "AssignChosenAbility"), "ProgressionService", "AssignSlot") &&
            Calls(Method(ui, "Purchase"), "ResourceProgressionService", "Purchase"),
            "modifier toggles, slot assignment and unlocking use the existing services");
        check(Calls(Method(ui, "RefreshInformation"), "ResourceProgressionService", "Inspect"),
            "astral details refresh resource availability without requiring a click");
        check(Calls(Method(panel, "ActionButton"), "TranceWidgets", "Button") &&
            Calls(Method(panel, "ActionButton"), "Selectable", "set_targetGraphic") &&
            Calls(Method(panel, "StyleAstralText"), "GameObject", "AddComponent"),
            "legacy fog-text renderer remains available without affecting classic info buttons");
        check(Calls(Method(ui, "Update"), "TranceInfoPanelView", "ContainsAstralPointer"),
            "clicking the text panel never selects a rune behind it");
        check(Calls(Method(ui, "ShowInfo"), "TranceInfoPanelView", "Begin") &&
            Calls(Method(ui, "ShowInfo"), "TranceInfoPanelView", "End"),
            "all astral information pages render through the original detail pipeline");
        check(Calls(Method(ui, "RenderMark"), "TranceInfoPanelView", "VisibilityToggle") &&
            Calls(Method(ui, "RenderLevels"), "TranceInfoPanelView", "Action") &&
            Calls(Method(ui, "RenderMarkUpgrade"), "TranceInfoPanelView", "Action"),
            "visibility, power and Mark actions stay available in the mist view");
        check(Method(view, "OpenMarkGroup").Body.Instructions.Any(i =>
                Equals(i.Operand, "@mark")) &&
            Calls(Method(ui, "BeginAbilityAssignment"), "TranceAstral2DView", "OpenMarkGroup"),
            "ability assignment opens the Mark slot constellation without purchasing");
        check(!view.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference call &&
                (call.DeclaringType.Name == "LevelProgressionService" ||
                call.DeclaringType.Name == "ProgressionService" ||
                call.DeclaringType.Name == "ResourceProgressionService")),
            "2D rune renderer cannot mutate player progression or fragment balances");
    }
}