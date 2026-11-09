using Jotunn.Managers;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamRunUI : MonoBehaviour
    {
        private RectTransform root;
        private Text number;
        private int lastFloor=-1;
        private long lastFragments=-1;
        private void OnEnable()=>LocalizationManager.OnLocalizationAdded+=RefreshLanguage;
        private void OnDisable() {LocalizationManager.OnLocalizationAdded-=RefreshLanguage;if(root)root.gameObject.SetActive(false);}
        private void RefreshLanguage()=>lastFloor=-1;
        private void LateUpdate()
        {
            var run=DreamRunManager.Current?.DisplayRun;
            if(run==null || !Hud.instance || !GUIManager.CustomGUIFront)
            {if(root)root.gameObject.SetActive(false);return;}
            if(!root || root.parent!=GUIManager.CustomGUIFront.transform)
            {
                if(root)Destroy(root.gameObject);
                root=TranceWidgets.Rect("Dream HUD",GUIManager.CustomGUIFront.transform,Vector2.zero,new Vector2(640,44));
                root.anchorMin=root.anchorMax=new Vector2(.5f,1);root.anchoredPosition=new Vector2(0,-85);
                number=TranceWidgets.Text(root,"",21,TranceWidgets.Ink);TranceWidgets.Stretch(number.rectTransform);
                number.alignment=TextAnchor.MiddleCenter;number.raycastTarget=false;lastFloor=-1;
            }
            root.gameObject.SetActive(!Hud.IsUserHidden() && Hud.instance.IsVisible());
            long fragments = DreamFragments.Count(Player.m_localPlayer.GetInventory());
            if(lastFloor==run.floor && lastFragments==fragments)return;
            lastFloor=run.floor;lastFragments=fragments;
            number.text=SorceryLocalization.Format(SorceryLocalizationKeys.Dreams.Floor,run.floor,fragments);
        }
        private void OnDestroy() {if(root)Destroy(root.gameObject);}
    }
}
