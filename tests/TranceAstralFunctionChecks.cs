using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.UI;

internal static class TranceAstralFunctionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(Math.Abs(TranceAstralTextFade.Opacity(0f) - .2f) < .0001f &&
            Math.Abs(TranceAstralTextFade.Opacity(TranceAstralTextFade.FadeSeconds) - 1f) < .0001f,
            "astral writing fades in gently without appearing as a UI panel");
        check(TranceAstralTextFade.Opacity(.09f) <
            TranceAstralTextFade.Opacity(.25f) &&
            TranceAstralTextFade.Opacity(10f) == 1f,
            "astral writing animation is monotonic and finishes");

        using var mod = ModuleDefinition.ReadModule(typeof(TranceLayout).Assembly.Location);
        var ui = mod.Types.Single(t => t.Name == "SorceryUI");
        var panel = mod.Types.Single(t => t.Name == "TranceInfoPanelView");
        var view = mod.Types.Single(t => t.Name == "TranceAstralView");
        MethodDefinition Method(TypeDefinition type, string name) =>
            type.Methods.Single(m => m.Name == name);
        bool Calls(MethodDefinition method, string targetType, string targetMethod) =>
            method.Body.Instructions.Any(i => i.Operand is MethodReference call &&
                call.DeclaringType.Name == targetType && call.Name == targetMethod);

        check(Calls(Method(ui, "Render"), "TranceInfoPanelView", ".ctor") &&
            Calls(Method(ui, "Render"), "SorceryUI", "ShowInfo"),
            "astral Trance uses the existing information/action renderer");
        check(Calls(Method(ui, "SelectAstralNode"), "SorceryUI", "AssignChosenAbility") &&
            Calls(Method(ui, "SelectAstralNode"), "SorceryUI", "Select"),
            "single-click rune selection preserves server-validated slot assignment");
        check(Calls(Method(ui, "RenderMarkUpgrade"), "LevelProgressionService", "Purchase") &&
            Calls(Method(ui, "RenderLevels"), "LevelProgressionService", "SelectPower") &&
            Calls(Method(ui, "RenderLockedSlot"), "LevelProgressionService", "BuySlot"),
            "the astral panel reuses Mark, power and slot purchases without duplicating logic");
        check(Calls(Method(ui, "ToggleModifier"), "ProgressionService", "SetModifier") &&
            Calls(Method(ui, "RenderSlot"), "ProgressionService", "AssignSlot"),
            "modifier toggles and slot operations still use the existing progression service");
        check(Calls(Method(ui, "RefreshInformation"), "ResourceProgressionService", "Inspect"),
            "astral details refresh resource availability without requiring a click");
        check(Calls(Method(panel, "ActionButton"), "TranceWidgets", "Button") &&
            Calls(Method(panel, "ActionButton"), "Selectable", "set_targetGraphic") &&
            Calls(Method(panel, "StyleAstralText"), "GameObject", "AddComponent"),
            "transparent native buttons have glowing labels and normal mouse interaction");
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
            Calls(Method(ui, "BeginAbilityAssignment"), "TranceAstralView", "OpenMarkGroup"),
            "ability assignment opens the Mark slot constellation without purchasing");
        check(!view.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is MethodReference call &&
                (call.DeclaringType.Name == "LevelProgressionService" ||
                call.DeclaringType.Name == "ProgressionService" ||
                call.DeclaringType.Name == "ResourceProgressionService")),
            "3D rune renderer cannot mutate player progression or fragment balances");
    }
}