using System;
using HarmonyLib;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal sealed class ConcentrationHud : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<Hud, float> BorderBuffer =
            AccessTools.FieldRefAccess<Hud, float>("m_staminaBarBorderBuffer");
        private RectTransform root, template, content, reserve;
        private GuiBar[] bars;
        private Player owner;
        private CanvasGroup visibility;
        private Action<string> setNumber;
        private long lastNumber = -1;
        private bool clairvoyanceTint;
        private float idleTime, lastReserved = -1, lastAvailable = -1;

        // Follow the native stamina layout after Hud.Update, including building/sailing.
        private void LateUpdate()
        {
            var player = Player.m_localPlayer;
            var pool = PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player) && !player.IsDead()
                ? ConcentrationService.Current?.Get(player) : null;
            var hud = Hud.instance;
            if (pool == null || !hud || !hud.m_rootObject || !hud.m_staminaBar2Root || !hud.m_eitrBarRoot)
            { if (root) root.gameObject.SetActive(false); owner = null; return; }
            if (!root || owner != player || template != hud.m_eitrBarRoot || root.parent != hud.m_staminaBar2Root.parent)
            {
                if (!Create(hud)) { if (root) root.gameObject.SetActive(false); return; }
                owner = player;
            }
            root.gameObject.SetActive(hud.IsVisible() && !Hud.IsUserHidden() && !SorceryUI.GameplayBlocked);
            if (!root.gameObject.activeInHierarchy) return;
            // Native UpdateStamina and UpdateEitr both use maximum / 25 * 32.
            var width = pool.Maximum / 25f * 32f;
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width + BorderBuffer(hud));
            var stamina = hud.m_staminaBar2Root;
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, stamina.rect.height);
            root.anchorMin = stamina.anchorMin; root.anchorMax = stamina.anchorMax;
            root.pivot = stamina.pivot;
            root.localScale = stamina.localScale; root.localRotation = stamina.localRotation;
            root.anchoredPosition = stamina.anchoredPosition;
            // The resource containers share a position. The visible Eitr row is
            // offset inside its container (+23 in the native prefab), so mirror
            // the content offset, not the containers' identical centres.
            var staminaContent = (RectTransform)hud.m_staminaBar2Fast.transform.parent;
            var eitrContent = (RectTransform)hud.m_eitrBarFast.transform.parent;
            var distance = Mathf.Abs(eitrContent.anchoredPosition.y - staminaContent.anchoredPosition.y);
            content.anchoredPosition = staminaContent.anchoredPosition + Vector2.down * distance;
            foreach (var bar in bars)
            {
                bar.SetWidth(width);
                bar.SetValue(pool.Maximum > 0 ? pool.Current / pool.Maximum : 0);
            }
            var clairvoyance = Abilities.Clairvoyance.ClairvoyanceSession.IsActive(player);
            if (clairvoyanceTint != clairvoyance)
            {
                clairvoyanceTint = clairvoyance;
                SetBarTint(clairvoyance);
            }
            var nativeFill = bars[0].m_bar;
            reserve.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                pool.Maximum > 0 ? width * pool.Reserved / pool.Maximum : 0);
            reserve.localPosition = nativeFill.localPosition + Vector3.right * (width * (1 - nativeFill.pivot.x));
            var number = DisplayedNumber(pool.Current);
            if (number != lastNumber) { lastNumber = number; setNumber(number.ToString()); }
            // Native Eitr stays visible while below its usable maximum and hides
            // one second after filling. A permanent reserve must not keep it visible.
            if (pool.Current < pool.AvailableMaximum || pool.Reserved != lastReserved || pool.AvailableMaximum != lastAvailable)
                idleTime = 0;
            else idleTime += Time.deltaTime;
            lastReserved = pool.Reserved; lastAvailable = pool.AvailableMaximum;
            visibility.alpha = Mathf.MoveTowards(visibility.alpha, idleTime < 1 ? 1 : 0, Time.unscaledDeltaTime * 5);
        }
        internal static long DisplayedNumber(float current) => current >= int.MaxValue
            ? (long)Math.Floor(current) : Mathf.FloorToInt(current);
        private void SetBarTint(bool clairvoyance)
        {
            foreach (var bar in bars)
                bar.SetColor(clairvoyance
                    ? bar.m_smoothDrain ? new Color(200f/255f, 139f/255f, 53f/255f) : new Color(1f, 210f/255f, 120f/255f)
                    : bar.m_smoothDrain ? new Color(0.12f, 0.43f, 0.49f) : new Color(0.2f, 0.78f, 0.86f));
        }

        private bool Create(Hud hud)
        {
            if (root) Destroy(root.gameObject);
            template = hud.m_eitrBarRoot;
            // Keep native sprites, thickness, border and smoothing, independently
            // of Eitr's own visibility. Only the cloned UI is modified.
            root = Instantiate(template, hud.m_staminaBar2Root.parent, false);
            root.name = "UtilitySorceryConcentration";
            root.gameObject.SetActive(true);
            foreach (var behaviour in root.GetComponentsInChildren<Behaviour>(true))
                if (behaviour.GetType().FullName == "UnityEngine.Animator") behaviour.enabled = false;
            foreach (var group in root.GetComponentsInChildren<CanvasGroup>(true))
            { group.alpha = 1; group.interactable = false; group.blocksRaycasts = false; }
            bars = root.GetComponentsInChildren<GuiBar>(true);
            content = (RectTransform)bars[0].transform.parent;
            // The native hidden animation sets Stamina.m_IsActive=false. Disabling
            // its cloned Animator does not undo that state; restore it explicitly.
            content.gameObject.SetActive(true);
            Graphic text = null;
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
            {
                graphic.raycastTarget = false;
                if (graphic is Text || graphic.GetType().FullName == "TMPro.TextMeshProUGUI") text = graphic;
            }
            if (!text) { root.gameObject.SetActive(false); return false; }
            clairvoyanceTint = false;
            SetBarTint(false);
            var nativeFill = bars[0].m_bar;
            reserve = Instantiate(nativeFill, nativeFill.parent, false);
            reserve.name = "ReservedConcentration";
            reserve.pivot = new Vector2(1, nativeFill.pivot.y);
            foreach (var bar in reserve.GetComponentsInChildren<GuiBar>(true)) bar.enabled = false;
            foreach (var graphic in reserve.GetComponentsInChildren<Graphic>(true))
            { graphic.color = new Color(0.27f, 0.39f, 0.42f); graphic.raycastTarget = false; }
            reserve.SetAsLastSibling();
            // Keep the original EitrText child, including its font, auto-size limits,
            // 40x16 text box and 1.5px baseline offset. Stretching it to the 32px
            // outer container enlarged the number and detached it from the fill.
            text.gameObject.SetActive(true); text.enabled = true; text.raycastTarget = false;
            // TMP is already supplied by the native HUD. Cache its verified string
            // setter once, without adding an assembly reference or reflecting per frame.
            setNumber = (Action<string>)Delegate.CreateDelegate(typeof(Action<string>), text,
                text.GetType().GetProperty("text").GetSetMethod());
            visibility = root.GetComponent<CanvasGroup>() ?? root.gameObject.AddComponent<CanvasGroup>();
            visibility.interactable = visibility.blocksRaycasts = false;
            visibility.alpha = 1;
            idleTime = 0; lastReserved = lastAvailable = -1; lastNumber = -1;
            return true;
        }
        private void OnDestroy()
        {
            if (root) Destroy(root.gameObject);
        }
    }
}
