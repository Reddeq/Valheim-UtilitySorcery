using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    [DisallowMultipleComponent]
    internal sealed class QuickThrowInventoryIndicator : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<InventoryGrid,List<InventoryElement>> Elements =
            AccessTools.FieldRefAccess<InventoryGrid,List<InventoryElement>>("m_elements");
        private TranceAssetRegistry assets;
        private ManualLogSource log;
        private Color tint;
        private RectTransform root;
        private Image rune,glow;
        private Player owner;
        private Inventory inventory;
        private InventoryGui gui;
        private InventoryElement element;
        private bool failed;

        internal void Initialize(SorceryEffectRegistry effects,ManualLogSource logger)
        {
            Release();assets?.Dispose();failed=false;
            log=logger;tint=effects.Resolve(AbilityIds.Telekinesis).Primary;
            assets=new TranceAssetRegistry(logger,effects);
        }
        private void LateUpdate()
        {
            if(failed || assets==null)return;
            try { Refresh(); }
            catch(Exception error)
            {
                // A replaced/unsupported inventory UI must not disable Quick Throw
                // or repeatedly log a cosmetic failure every frame.
                failed=true;Release();log.LogWarning("Quick Throw inventory indicator disabled: "+error);
            }
        }
        private void Refresh()
        {
            var current=InventoryGui.instance;var player=Player.m_localPlayer;
            if(!current || !InventoryGui.IsVisible() || !PlayerAuthority.IsWorldReady
                ||QuickThrowService.Current?.InventorySourceEnabled(player)!=true)
            { Hide();return; }
            var grid=current.m_playerGrid;var source=player.GetInventory();
            if(!grid || !grid.gameObject.activeInHierarchy || !ReferenceEquals(grid.GetInventory(),source))
            { Hide();return; }
            // The exact gameplay source, including AzuEPI's ordinary-row adapter.
            // Neither item occupancy nor the container inventory participates.
            var slot=InventoryQuickThrowRules.SourceSlot(source);
            var cell=FindCell(Elements(grid),slot);
            var parent=Background(cell);
            if(!parent || !parent.gameObject.activeInHierarchy){Hide();return;}
            if(!root || owner!=player || !ReferenceEquals(inventory,source) || gui!=current || element!=cell || root.parent!=parent)
            {
                Release();
                if(!Create(parent))return;
                owner=player;inventory=source;gui=current;element=cell;
            }
            root.gameObject.SetActive(true);
            Animate(Time.unscaledTime);
        }
        private void Animate(float seconds)
        {
            var color=tint;color.a=Opacity(seconds);rune.color=color;
            color.a*=0.35f;glow.color=color;
        }
        internal static InventoryElement FindCell(List<InventoryElement> cells,Vector2i position)
        {
            if(cells==null || position.x<0 || position.y<0)return null;
            foreach(var cell in cells)
                if(cell && cell.gameObject.activeInHierarchy && cell.Position.x==position.x && cell.Position.y==position.y)return cell;
            return null;
        }
        internal static float Opacity(float seconds)=>0.2f-0.05f*(float)Math.Cos(seconds*(2*Math.PI/2.5));

        // A target graphic renders before its children. Use it only when the
        // icon renders later, so custom UI hierarchies cannot cover item data.
        internal static RectTransform Background(InventoryElement cell)
        {
            if(!cell || !cell.m_button || !cell.m_icon)return null;
            var graphic=cell.m_button.targetGraphic;
            if(!graphic || graphic==cell.m_icon)return null;
            var background=graphic.rectTransform;var icon=cell.m_icon.transform;
            if(!background.IsChildOf(cell.transform) || !icon.IsChildOf(cell.transform))return null;
            if(icon.IsChildOf(background))return background;
            var backgroundBranch=(Transform)background;var iconBranch=icon;
            while(backgroundBranch.parent!=cell.transform)backgroundBranch=backgroundBranch.parent;
            while(iconBranch.parent!=cell.transform)iconBranch=iconBranch.parent;
            return backgroundBranch.GetSiblingIndex()<iconBranch.GetSiblingIndex()?background:null;
        }
        private bool Create(RectTransform parent)
        {
            var sprite=assets.Rune(AbilityIds.Telekinesis);var halo=assets.Get("effects/glow.png");
            if(!sprite || !halo){failed=true;return false;}
            root=new GameObject("UtilitySorceryQuickThrowSource",typeof(RectTransform),typeof(LayoutElement)).GetComponent<RectTransform>();
            root.SetParent(parent,false);root.SetAsFirstSibling();
            Fit(root,0);root.GetComponent<LayoutElement>().ignoreLayout=true;
            glow=CreateImage("Glow",halo,0);rune=CreateImage("Rune",sprite,0.1f);
            return true;
        }
        private Image CreateImage(string name,Sprite sprite,float inset)
        {
            var image=new GameObject(name,typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(root,false);Fit(image.rectTransform,inset);
            image.sprite=sprite;image.preserveAspect=true;image.raycastTarget=false;
            var color=tint;color.a=0;image.color=color;
            return image;
        }
        private static void Fit(RectTransform rect,float inset)
        {
            rect.anchorMin=new Vector2(inset,inset);rect.anchorMax=new Vector2(1-inset,1-inset);
            rect.offsetMin=rect.offsetMax=Vector2.zero;
        }
        private void Hide()
        {
            if(root)root.gameObject.SetActive(false);
            // A character/inventory switch must not retain the previous cell.
            if(!root || gui!=InventoryGui.instance || owner!=Player.m_localPlayer
                ||owner && !ReferenceEquals(inventory,owner.GetInventory()))Release();
        }
        private void Release()
        {
            if(root){root.gameObject.SetActive(false);Destroy(root.gameObject);}
            root=null;rune=null;glow=null;owner=null;inventory=null;gui=null;element=null;
        }
        private void OnDisable()=>Release();
        private void OnDestroy(){Release();assets?.Dispose();assets=null;}
    }
}
