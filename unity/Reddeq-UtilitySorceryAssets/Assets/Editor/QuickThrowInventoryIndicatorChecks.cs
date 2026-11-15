using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Real Unity UI/InventoryElement fixtures, without starting Valheim or a world.
public static class QuickThrowInventoryIndicatorChecks
{
    private const BindingFlags Flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    public static void Run()
    {
        GameObject host=null,cell=null;var checks=0;var exitCode=0;
        try
        {
            var mod=Assembly.Load("UtilitySorcery");var game=Assembly.Load("assembly_valheim");
            var indicatorType=mod.GetType("ReddeqsUtilitySorcery.UI.QuickThrowInventoryIndicator",true);
            var elementType=game.GetType("InventoryElement",true);
            var registryType=mod.GetType("ReddeqsUtilitySorcery.Effects.SorceryEffectRegistry",true);
            var definitionType=mod.GetType("ReddeqsUtilitySorcery.Effects.AbilityEffectDefinition",true);
            var loggerType=Assembly.Load("BepInEx").GetType("BepInEx.Logging.ManualLogSource",true);
            var registry=Activator.CreateInstance(registryType,true);
            var palette=new Color(85f/255,207f/255,1);
            var definition=Activator.CreateInstance(definitionType,Flags,null,new object[]{palette,Color.blue,Color.white,
                "ReddeqsUtilitySorcery.Assets.telekinesis.png"},null);
            registryType.GetMethod("Register",Flags).Invoke(registry,new[]{"telekinesis",definition});
            host=new GameObject("Indicator fixture host");
            var indicator=(MonoBehaviour)host.AddComponent(indicatorType);indicator.enabled=false;
            indicatorType.GetMethod("Initialize",Flags).Invoke(indicator,new[]{registry,Activator.CreateInstance(loggerType,new object[]{"InventoryRuneChecks"})});
            cell=new GameObject("Empty native inventory cell",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image),typeof(Button));
            var rect=cell.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(64,64);
            var background=cell.GetComponent<Image>();cell.GetComponent<Button>().targetGraphic=background;
            var icon=new GameObject("Item icon",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));icon.transform.SetParent(cell.transform,false);
            var element=cell.AddComponent(elementType);
            elementType.GetField("m_button",Flags).SetValue(element,cell.GetComponent<Button>());
            elementType.GetField("m_icon",Flags).SetValue(element,icon.GetComponent<Image>());
            var positionType=elementType.GetProperty("Position",Flags).PropertyType;
            elementType.GetProperty("Position",Flags).SetValue(element,Activator.CreateInstance(positionType,new object[]{7,3}));
            var list=(IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(elementType));
            var hidden=new GameObject("Inactive native cell");hidden.transform.SetParent(cell.transform,false);
            var hiddenElement=hidden.AddComponent(elementType);
            elementType.GetProperty("Position",Flags).SetValue(hiddenElement,Activator.CreateInstance(positionType,new object[]{7,3}));
            hidden.SetActive(false);
            list.Add(null);list.Add(hiddenElement);list.Add(element); // Ignore list order and inactive stale cells.
            Require(ReferenceEquals(indicatorType.GetMethod("FindCell",Flags).Invoke(null,new object[]{list,Activator.CreateInstance(positionType,new object[]{7,3})}),element),
                "native cell Position survives reordered lists",ref checks);
            var parent=(RectTransform)indicatorType.GetMethod("Background",Flags).Invoke(null,new[]{element});
            Require(parent==rect,"native root background is recognized",ref checks);
            Require((bool)indicatorType.GetMethod("Create",Flags).Invoke(indicator,new object[]{parent}),"existing embedded rune and glow create successfully",ref checks);
            var root=(RectTransform)indicatorType.GetField("root",Flags).GetValue(indicator);
            Require(root.GetSiblingIndex()==0&&icon.transform.GetSiblingIndex()>0,"item icon stays above the rune",ref checks);
            Require(root.GetComponentsInChildren<Image>().Length==2,"one rune and one soft halo, without duplicate images",ref checks);
            foreach(var image in root.GetComponentsInChildren<Image>())
                Require(!image.raycastTarget&&image.preserveAspect,"image cannot intercept drag, clicks or tooltips",ref checks);
            var rune=(Image)indicatorType.GetField("rune",Flags).GetValue(indicator);
            indicatorType.GetMethod("Animate",Flags).Invoke(indicator,new object[]{1.25f});
            Require(Mathf.Abs(rune.color.a-.25f)<.0001f&&rune.color.r==palette.r&&rune.color.g==palette.g&&rune.color.b==1,
                "actual rune Image uses the shared cyan palette and 25 percent peak opacity",ref checks);
            Require(rune.rectTransform.anchorMin==new Vector2(.1f,.1f)&&rune.rectTransform.anchorMax==new Vector2(.9f,.9f),
                "rune is inset and scales with the cell",ref checks);
            Require(rect.sizeDelta==new Vector2(64,64)&&root.GetComponent<LayoutElement>().ignoreLayout,
                "existing slot dimensions/layout stay unchanged",ref checks);
            var instance=root.GetInstanceID();root.gameObject.SetActive(false);root.gameObject.SetActive(true);
            Require(root.GetInstanceID()==instance&&root.childCount==2,"hide/reopen reuses the same images",ref checks);
            UnityEngine.Object.DestroyImmediate(root.gameObject); // Simulate native grid/UI destruction in edit mode.
            indicatorType.GetMethod("Release",Flags).Invoke(indicator,null);
            Require(!root&&indicatorType.GetField("root",Flags).GetValue(indicator)==null,"destroyed native UI clears the cell reference",ref checks);
            // A UI replacement may put the button's highlight after the item.
            var foreground=new GameObject("Foreground selection",typeof(RectTransform),typeof(Image));foreground.transform.SetParent(cell.transform,false);
            cell.GetComponent<Button>().targetGraphic=foreground.GetComponent<Image>();
            Require(indicatorType.GetMethod("Background",Flags).Invoke(null,new[]{element})==null,"unknown foreground graphics cannot cover the item icon",ref checks);
            Debug.Log("InventoryRuneChecks PASSED checks="+checks);
        }
        catch(Exception error){Debug.LogException(error);exitCode=1;}
        finally
        {
            if(host)UnityEngine.Object.DestroyImmediate(host);
            if(cell)UnityEngine.Object.DestroyImmediate(cell);
        }
        EditorApplication.Exit(exitCode);
    }
    private static void Require(bool value,string message,ref int count)
    {if(!value)throw new InvalidOperationException(message);count++;Debug.Log("InventoryRuneChecks PASS "+message);}
}
