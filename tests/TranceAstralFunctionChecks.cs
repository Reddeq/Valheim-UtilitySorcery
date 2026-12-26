using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.UI;

internal static class TranceAstralFunctionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var assembly = ModuleDefinition.ReadModule(typeof(TranceLayout).Assembly.Location);
        TypeDefinition Type(string name) => assembly.Types.Single(t => t.Name == name);
        MethodDefinition Method(string type, string name) =>
            Type(type).Methods.Single(m => m.Name == name);
        MethodDefinition CloseWithFade() =>
            Type("SorceryUI").Methods.Single(m =>
                m.Name == "Close" && m.Parameters.Count == 1);
        bool Calls(MethodDefinition method, string target, string name) =>
            method.HasBody && method.Body.Instructions.Any(i =>
                i.Operand is MethodReference call &&
                call.DeclaringType.Name == target && call.Name == name);

        var ui = Type("SorceryUI");
        var render = Method("SorceryUI", "Render");
        var panel = Type("TranceInfoPanelView");
        var view = Type("TranceAstral2DView");
        check(Calls(render, "TranceAstral2DView", ".ctor") &&
            Calls(render, "TranceInfoPanelView", ".ctor") &&
            Calls(render, "TranceInfoPanelView", "AttachFog"),
            "one screen-space trance view with fog writing and original actions");
        check(Calls(render, "TranceMistVfx", "SetLightningAbilities") &&
            Calls(Method("TranceLightningGraphic", "Update"), "LocalPresentationSettings", "get_Reduced") &&
            Calls(CloseWithFade(), "TranceMistVfx", "StopLightning"),
            "Trance refreshes learned lightning colors, respects reduced effects and stops on close");
        check(Calls(Method("TranceMistVfx", "ConfigureTextClearing"), "TranceLightningGraphic", "BindClouds") &&
            Calls(Method("TranceMistVfx", "ClearTextClearing"), "TranceLightningGraphic", "ReleaseClouds"),
            "Cloud illumination follows the lifetime of the optional trance fog shader");
        check(Calls(Method("TranceLightningGraphic", "MakeBolt"), "TranceDischarge", "Generate") &&
            !Calls(Method("TranceLightningGraphic", "OnPopulateMesh"), "TranceDischarge", "Generate"),
            "Lightning chooses a fresh silhouette on a new pulse, never on a layout rebuild");
        check(!assembly.Types.Any(t => t.Name == "TranceAstralView" ||
            t.Name == "TranceRuneCircleView" ||
            t.Name == "TranceAstralGlyphIgnition" ||
            t.Name == "TranceAstralTextFade" ||
            t.Name == "TranceNodeView"),
            "unused 3D renderer, legacy circle, and glyph mesh effects were removed");
        check(Calls(Method("TranceAstral2DView", "Sync"), "TranceAstral2DView",
                "SameStructure") &&
            !view.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is MethodReference m &&
                    (m.DeclaringType.Name == "ProgressionService" ||
                     m.DeclaringType.Name == "LevelProgressionService" ||
                     m.DeclaringType.Name == "ResourceProgressionService")),
            "runes reuse UI Images and cannot mutate player progression");
        check(Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "Select") &&
            Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "AssignChosenAbility") &&
            !Calls(Method("SorceryUI", "SelectAstralNode"), "SorceryUI", "ToggleModifier") &&
            Calls(Method("SorceryUI", "ActivateAstralNode"), "SorceryUI", "ToggleModifier") &&
            Calls(Method("SorceryUI", "ActivateAstralNode"), "SorceryUI", "BeginAbilityAssignment") &&
            Calls(Method("SorceryUI", "ToggleModifier"), "ProgressionService", "SetModifier"),
            "single click navigates, double click uses existing validated modifier/slot actions");
        check(Calls(Method("TranceInfoPanelView", "Begin"), "TranceFogWriting",
                "CaptureOutgoing") &&
            Calls(Method("TranceInfoPanelView", "Begin"), "TranceFogWriting", "Pulse") &&
            Calls(Method("TranceInfoPanelView", "StyleText"), "TranceFogWriting",
                "Register"),
            "old page dissolves independently while new page appears on the fog");
        check(Calls(Method("TranceInfoPanelView", "SetDockedReveal"),
                "TranceFogWriting", "SetEntryOpacity") &&
            Calls(Method("TranceInfoPanelView", "End"),
                "TranceFogWriting", "SetRestPositions"),
            "new page animation is separate from the original dive");
        check(Calls(Method("SorceryUI", "Update"), "TranceInfoPanelView",
                "ContainsPointer") &&
            Calls(Method("SorceryUI", "ShowInfo"), "TranceInfoPanelView",
                "Begin") &&
            Calls(Method("SorceryUI", "ShowInfo"), "TranceInfoPanelView",
                "End"),
            "rune picking does not pass through the text panel");
        check(Calls(Method("TranceFogWriting", "Pulse"), "TranceFogWriting", "PageInk") &&
            Calls(Method("TranceFogWriting", "CaptureOutgoing"), "TranceFogWriting", "FadeOutgoing") &&
            Calls(Method("TranceFogWriting", "Update"), "TranceFogWriting", "FadeOutgoing"),
            "neither the incoming nor the outgoing page flashes the wrong opacity");
        var lights = Method("TranceAstral2DView", "UpdateHighlights");
        check(Calls(lights, "TranceAstral2DLayout", "Flash") &&
            Calls(lights, "LocalPresentationSettings", "get_Reduced") &&
            Calls(Method("TranceAstral2DView", "TryClick"), "TranceAstral2DView", "Light") &&
            !Calls(lights, "Transform", "set_localScale") &&
            !Calls(lights, "RectTransform", "set_anchoredPosition"),
            "rune click changes light only, not scale or position");
        check(Calls(Method("TranceAstral2DView", "Sync"), "TranceAstral2DView", "SyncFan") &&
            Calls(Method("TranceAstral2DView", "Tick"), "TranceAstral2DView", "PositionFan") &&
            Calls(Method("TranceAstral2DView", "HoverRune"), "TranceAstral2DView", "HoverFan"),
            "trance fan uses live slot geometry and captures hover before the background");
        var clickOps = Method("TranceAstral2DView", "TryClick").Body.Instructions;
        int ClickCall(string name) => clickOps.ToList().FindIndex(i =>
            i.Operand is MethodReference call && call.Name == name);
        check(ClickCall("TryFanChoice") >= 0 && ClickCall("TryFanChoice") < ClickCall("ClickKey") &&
            ClickCall("TryFanChoice") < ClickCall("Back") && ClickCall("TryFanChoice") < ClickCall("RootKey"),
            "slot choices bypass navigation and the ordinary double-click detector");
        // Unity reference versions may expose camera callbacks as delegate
        // fields rather than C# events. Accept either IL representation,
        // but require actual stores or event add/remove calls.
        bool WritesCallback(MethodDefinition method,string name,bool add) =>
            Calls(method,"Camera",(add?"add_":"remove_")+name) ||
            method.Body.Instructions.Any(i => i.OpCode.Code==Mono.Cecil.Cil.Code.Stsfld
                && i.Operand is FieldReference field && field.DeclaringType.Name=="Camera" && field.Name==name)
            && Calls(method,"Delegate",add?"Combine":"Remove");
        var nativeDive = Type("TranceNativeCameraDive");
        check(Calls(CloseWithFade(), "TranceExitDive", "Begin") &&
            Calls(Method("TranceExitDive", "Initialize"), "TranceNativeCameraDive", ".ctor") &&
            Calls(Method("TrancePlayerFocus", "Initialize"), "TranceNativeCameraDive", ".ctor") &&
            Calls(Method("TranceExitDive", "Update"), "TranceNativeCameraDive", "Restore") &&
            Calls(Method("TrancePlayerFocus", "Update"), "TranceNativeCameraDive", "Restore") &&
            WritesCallback(nativeDive.Methods.Single(m => m.IsConstructor),"onPreCull",true) &&
            WritesCallback(nativeDive.Methods.Single(m => m.IsConstructor),"onPostRender",true) &&
            WritesCallback(Method("TranceNativeCameraDive", "Dispose"),"onPreCull",false) &&
            WritesCallback(Method("TranceNativeCameraDive", "Dispose"),"onPostRender",false) &&
            Calls(Method("TranceNativeCameraDive", "AfterRender"), "TranceNativeCameraDive", "Restore") &&
            !new[] { Type("TranceExitDive"), Type("TrancePlayerFocus"), nativeDive }
                .SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is MethodReference call && call.DeclaringType.Name == "Camera" && call.Name == "Render"),
            "trance reuses native camera render callbacks and restores the pose without auxiliary rendering");
        check(!assembly.Types.Any(t => t.Name == "ResourceProgressionService") &&
            !ui.Methods.Any(m => m.Name == "Purchase") &&
            !Type("SorceryProgressionEconomy").Methods.Any(m => m.Name == "BuyModifier" || m.Name == "ModifierCost"),
            "ordinary modifier purchases are removed from both UI and economy");
        check(!ui.Methods.Any(m => m.Name == "RenderLevels") &&
            Calls(Method("SorceryUI", "RenderMarkUpgrade"),
                "TranceInfoPanelView", "Action") &&
            Calls(Method("SorceryUI", "RenderLockedSlot"),
                "TranceInfoPanelView", "Action"),
            "obsolete power progression is absent, Mark and slot purchases remain available");
    }
}
