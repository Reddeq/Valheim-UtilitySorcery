using Jotunn.Managers;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.UI
{
    internal sealed class ConcentrationHud : MonoBehaviour
    {
        private RectTransform root, fill, reserve;
        private Text label;
        private Player owner;
        private float shown;
        private int lastAmount = -1, lastMaximum = -1, lastReserve = -1;
        private void Awake() => LocalizationManager.OnLocalizationAdded += LanguageChanged;
        private void LanguageChanged() => lastAmount = -1;
        private void Update()
        {
            var player = Player.m_localPlayer;
            var pool = PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player) && !player.IsDead()
                ? ConcentrationService.Current?.Get(player) : null;
            var hud = Hud.instance;
            if (pool == null || !hud || !hud.m_rootObject)
            { if (root) root.gameObject.SetActive(false); owner = null; return; }
            if (!root || root.parent != hud.m_rootObject.transform)
            {
                if (root) Destroy(root.gameObject);
                Create(hud.m_rootObject.transform);
            }
            root.gameObject.SetActive(hud.IsVisible() && !Hud.IsUserHidden() && !SorceryUI.GameplayBlocked);
            if (owner != player) { owner = player; shown = pool.Current; lastAmount = -1; }
            shown = Mathf.MoveTowards(shown, pool.Current, Mathf.Max(10, pool.Maximum * 2) * Time.unscaledDeltaTime);
            var maximum = Mathf.Max(1, pool.Maximum);
            fill.anchorMax = new Vector2(Mathf.Clamp01(shown / maximum), 1);
            reserve.anchorMin = new Vector2(Mathf.Clamp01(pool.AvailableMaximum / maximum), 0);
            int amount = Mathf.FloorToInt(pool.Current * 10), available = Mathf.FloorToInt(pool.AvailableMaximum * 10), reserved = Mathf.FloorToInt(pool.Reserved * 10);
            if (amount != lastAmount || available != lastMaximum || reserved != lastReserve)
            {
                lastAmount = amount; lastMaximum = available; lastReserve = reserved;
                label.text = SorceryLocalization.Format(SorceryLocalizationKeys.UI.ConcentrationHud, pool.Current, pool.AvailableMaximum, pool.Reserved);
            }
        }
        private void Create(Transform parent)
        {
            root = TranceWidgets.Rect("UtilitySorceryConcentration", parent, new Vector2(0, 145), new Vector2(340, 20));
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0);
            TranceWidgets.Image("Border", root, Vector2.zero, root.sizeDelta + new Vector2(4, 4), null, new Color(0.43f, 0.36f, 0.23f));
            TranceWidgets.Image("Background", root, Vector2.zero, root.sizeDelta, null, new Color(0.04f, 0.1f, 0.12f, 0.95f));
            fill = TranceWidgets.Image("Current", root, Vector2.zero, Vector2.zero, null, new Color(0.2f, 0.78f, 0.86f)).rectTransform;
            TranceWidgets.Stretch(fill);
            reserve = TranceWidgets.Image("Reserved", root, Vector2.zero, Vector2.zero, null, new Color(0.27f, 0.39f, 0.42f)).rectTransform;
            TranceWidgets.Stretch(reserve);
            label = TranceWidgets.Text(root, "", 17, new Color(0.8f, 0.96f, 1));
            label.raycastTarget = false;
            label.alignment = TextAnchor.MiddleCenter;
            label.rectTransform.anchoredPosition = new Vector2(0, 18);
            label.rectTransform.sizeDelta = new Vector2(440, 28);
            lastAmount = -1;
        }
        private void OnDestroy()
        {
            LocalizationManager.OnLocalizationAdded -= LanguageChanged;
            if (root) Destroy(root.gameObject);
        }
    }
}
