using System;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamMarkerTypesUI : MonoBehaviour
    {
        private static DreamMarkerTypesUI current;
        internal static bool Opened => current && current.root;
        private static int lastCloseFrame = -1;
        internal static bool BlocksInput => Opened || lastCloseFrame == Time.frameCount;
        private RectTransform root;
        private DreamSpawnMarker marker;
        private bool inputHeld;
        private HashSet<string> selected;
        private readonly Dictionary<string,Button> buttons = new Dictionary<string,Button>(StringComparer.Ordinal);
        internal static bool Open(DreamSpawnMarker source)
        {
            var editor=DreamRoomShowroom.Current;
            if(Opened || !source || source.MarkerId==null || !editor || !editor.Editing
                || SorceryUI.GameplayBlocked || !GUIManager.CustomGUIFront)return false;
            current=editor.GetComponent<DreamMarkerTypesUI>() ?? editor.gameObject.AddComponent<DreamMarkerTypesUI>();
            current.marker=source;current.selected=new HashSet<string>(source.Types,StringComparer.Ordinal);
            try
            {
                current.root=TranceWidgets.Rect("Dream marker types",GUIManager.CustomGUIFront.transform,Vector2.zero,new Vector2(430,400));
                current.root.gameObject.AddComponent<Image>().color=new Color(.055f,.05f,.04f,.98f);
                GUIManager.BlockInput(true);current.inputHeld=true;
                current.Render();return true;
            }
            catch(Exception error) {current.Close();Debug.LogError("[DreamShowroom] Marker menu failed: "+error);return false;}
        }
        private void Render()
        {
            var title=TranceWidgets.Text(root,SorceryLocalizationKeys.Dreams.MarkerTypesTitle,24,TranceWidgets.Ink);
            title.rectTransform.anchoredPosition=new Vector2(0,-26);title.alignment=TextAnchor.MiddleCenter;
            int row=0;
            foreach(var name in Enum.GetNames(typeof(DreamMarkerType)))
            {
                var type=name;
                var button=TranceWidgets.Button(root,type,()=>Toggle(type),true,null);
                var rect=button.GetComponent<RectTransform>();rect.sizeDelta=new Vector2(320,36);
                rect.anchoredPosition=new Vector2(0,105-row++*42);buttons.Add(type,button);
            }
            var note=TranceWidgets.Text(root,SorceryLocalizationKeys.Dreams.MarkerTypesMinimum,16,TranceWidgets.Ink);
            note.rectTransform.anchoredPosition=new Vector2(0,-308);note.alignment=TextAnchor.MiddleCenter;
            var apply=TranceWidgets.Button(root,SorceryLocalizationKeys.Dreams.MarkerTypesApply,Apply,true,null).GetComponent<RectTransform>();
            apply.sizeDelta=new Vector2(170,36);apply.anchoredPosition=new Vector2(-96,-170);
            var cancel=TranceWidgets.Button(root,"$menu_cancel",Close,true,null).GetComponent<RectTransform>();
            cancel.sizeDelta=new Vector2(170,36);cancel.anchoredPosition=new Vector2(96,-170);
            Refresh();
        }
        private void Toggle(string type)
        {
            if(selected.Contains(type)) {if(selected.Count==1)return;selected.Remove(type);} else selected.Add(type);
            Refresh();
        }
        private void Refresh()
        {
            foreach(var pair in buttons)
            {
                bool active=selected.Contains(pair.Key);
                pair.Value.interactable=!active || selected.Count>1;
                pair.Value.GetComponentInChildren<Text>().text=(active?"[x] ":"[ ] ")+pair.Key;
            }
        }
        private void Apply()
        {
            try {DreamRoomShowroom.Current.SetTypes(marker,selected.ToArray());Close();}
            catch(Exception error) {Debug.LogError("[DreamShowroom] Marker selection was not saved: "+error);}
        }
        private void Update()
        {
            if(!root){if(inputHeld)Close();return;}
            var editor=DreamRoomShowroom.Current;var player=Player.m_localPlayer;
            if(!editor || !editor.Editing || !marker || !marker.isActiveAndEnabled || !player || player.IsDead()
                || Vector3.Distance(player.transform.position,marker.transform.position)>5 || ZInput.GetKeyDown(KeyCode.Escape))Close();
        }
        internal static void CloseCurrent() {if(current)current.Close();}
        private void Close()
        {
            if(root || inputHeld)lastCloseFrame=Time.frameCount;
            if(root){root.gameObject.SetActive(false);Destroy(root.gameObject);}
            root=null;marker=null;selected=null;buttons.Clear();
            if(inputHeld){inputHeld=false;GUIManager.BlockInput(false);}
        }
        private void OnDisable()=>Close();
        private void OnDestroy(){Close();if(current==this)current=null;}
    }
}
