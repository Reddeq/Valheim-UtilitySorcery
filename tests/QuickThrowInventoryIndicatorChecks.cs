using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.UI;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class QuickThrowInventoryIndicatorChecks
{
    internal static void Run(Action<bool,string> check)
    {
        check(Near(QuickThrowInventoryIndicator.Opacity(0),.15f)
            &&Near(QuickThrowInventoryIndicator.Opacity(1.25f),.25f)
            &&Near(QuickThrowInventoryIndicator.Opacity(2.5f),.15f),"Inventory rune: smooth 15–25% pulse repeats every 2.5 seconds");
        var bounded=true;
        for(var i=0;i<1000;i++)
        {
            var alpha=QuickThrowInventoryIndicator.Opacity(i*.037f);
            bounded&=alpha>=.14999f&&alpha<=.25001f;
        }
        check(bounded,"Inventory rune: pulse remains within its opacity limits");
        var source=InventoryQuickThrowRules.LastSlot(8,4);
        check(source.x==7&&source.y==3,"Inventory rune: vanilla source is the bottom-right ordinary cell");
        using var mod=ModuleDefinition.ReadModule(typeof(QuickThrowInventoryIndicator).Assembly.Location);
        MethodDefinition Method(string type,string name)=>mod.Types.Single(t=>t.Name==type).Methods.Single(m=>m.Name==name);
        bool Calls(MethodDefinition m,string type,string name)=>m.Body.Instructions.Any(i=>i.Operand is MethodReference r&&r.DeclaringType.Name==type&&r.Name==name);
        var refresh=Method("QuickThrowInventoryIndicator","Refresh");
        check(Calls(refresh,"InventoryQuickThrowRules","SourceSlot")&&Calls(refresh,"QuickThrowService","InventorySourceEnabled")
            &&!Calls(refresh,"Inventory","GetItemAt"),"Inventory rune: uses the gameplay source and modifier state even for an empty cell");
        check(Calls(Method("QuickThrowService","Available"),"QuickThrowService","Enabled")
            &&Calls(Method("QuickThrowService","Available"),"SorceryPersistence","SelectedAbility")
            &&Calls(Method("QuickThrowService","InventorySourceEnabled"),"QuickThrowService","Enabled")
            &&!Calls(Method("QuickThrowService","Enabled"),"SorceryPersistence","SelectedAbility"),
            "Inventory rune: visibility shares capability checks while ordinary activation keeps its selected-ability requirement");
        check(Calls(Method("QuickThrowService","Enabled"),"SorceryPersistence","ModifierEnabled")
            &&Calls(Method("QuickThrowService","Enabled"),"SorceryPersistence","AbilityAssigned"),
            "Inventory rune: learned/enabled modifier and assigned Telekinesis remain required");
        check(Calls(Method("QuickThrowInventoryIndicator","FindCell"),"InventoryElement","get_Position")
            &&!Calls(Method("QuickThrowInventoryIndicator","FindCell"),"Transform","GetChild"),
            "Inventory rune: matches native cell coordinates rather than hierarchy/list order");
        check(Calls(refresh,"InventoryGrid","GetInventory")&&Calls(refresh,"InventoryGui","IsVisible"),
            "Inventory rune: only the visible main player inventory participates");
        check(Calls(Method("QuickThrowInventoryIndicator","Create"),"Transform","SetAsFirstSibling")
            &&Calls(Method("QuickThrowInventoryIndicator","CreateImage"),"Graphic","set_raycastTarget"),
            "Inventory rune: background insertion and non-blocking Images are wired into creation");
        check(Calls(Method("QuickThrowInventoryIndicator","OnDisable"),"QuickThrowInventoryIndicator","Release")
            &&Calls(Method("QuickThrowInventoryIndicator","OnDestroy"),"TranceAssetRegistry","Dispose"),
            "Inventory rune: disabling releases the UI; destruction releases owned sprite resources");
        check(Calls(Method("QuickThrowInventoryIndicator","Initialize"),"QuickThrowInventoryIndicator","Release")
            &&Calls(Method("QuickThrowInventoryIndicator","Initialize"),"TranceAssetRegistry","Dispose"),
            "Inventory rune: repeated initialization first releases previous images and sprite ownership");
        var indicator=mod.Types.Single(t=>t.Name=="QuickThrowInventoryIndicator");
        check(!indicator.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>()
            .Any(r=>r.Name=="Send"||r.Name=="RemoveItem"||r.Name=="AddItem"||r.Name=="SetOwner"),
            "Inventory rune: component has no inventory mutations or network messages");
        using var native=ModuleDefinition.ReadModule(typeof(InventoryGrid).Assembly.Location);
        check(native.Types.Single(t=>t.Name=="InventoryGrid").Fields.Any(f=>f.Name=="m_elements"&&f.FieldType.FullName.Contains("InventoryElement"))
            &&native.Types.Single(t=>t.Name=="InventoryElement").Properties.Any(p=>p.Name=="Position"),
            "Inventory rune: private grid list and public cell Position verified against the installed game");
    }
    private static bool Near(float a,float b)=>Math.Abs(a-b)<.00001f;
}
