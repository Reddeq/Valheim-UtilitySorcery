using System.Linq;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamEncounterUI : MonoBehaviour
    {
        private static DreamEncounterUI current;
        internal static bool Opened => current && current.root;
        private RectTransform root;
        private DreamRoom room;
        private int revision, sequence = -1;
        private int inventoryStamp;
        private bool busy;
        private bool inputHeld;
        private float next;
        internal static bool Open(DreamRoom source)
        {
            var manager = DreamRunManager.Current; var run = manager?.DisplayRun;
            if (!source || !source.Ready || !manager || !manager.CanUseContent || run?.content?.encounter == null
                || source.Data.GetString(DreamFloorManager.RunTag, "") != run.id
                || source.Data.GetInt(DreamFloorManager.RevisionTag, 0) != run.revision
                || SorceryUI.GameplayBlocked || !GUIManager.CustomGUIFront
                || !DreamContentTransactions.Near(run, run.content.encounter.position, Player.m_localPlayer.transform.position)) return false;
            current = manager.GetComponent<DreamEncounterUI>() ?? manager.gameObject.AddComponent<DreamEncounterUI>();
            current.room = source; current.revision = run.revision; current.sequence = -1;
            current.root = TranceWidgets.Rect("Dream encounter", GUIManager.CustomGUIFront.transform, Vector2.zero, new Vector2(700, 540));
            current.root.gameObject.AddComponent<Image>().color = new Color(.055f, .05f, .04f, .98f);
            GUIManager.BlockInput(true); current.inputHeld = true;
            try { current.Render(); return true; }
            catch (System.Exception error) { current.Close(); Debug.LogError("[DreamEncounter] Cannot open window: " + error); return false; }
        }
        private void Update()
        {
            if (!root) { if (inputHeld) Close(); return; }
            var manager = DreamRunManager.Current; var run = manager?.DisplayRun;
            if (!room || run?.content?.encounter == null || run.revision != revision || !Player.m_localPlayer
                || Player.m_localPlayer.IsDead() || manager.Teleport.InFlight
                || !DreamContentTransactions.Near(run, run.content.encounter.position, Player.m_localPlayer.transform.position)
                || ZInput.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (Time.realtimeSinceStartup >= next)
            {
                next = Time.realtimeSinceStartup + .2f;
                try { Render(); }
                catch (System.Exception error) { Close(); Debug.LogError("[DreamEncounter] Window update failed: " + error); }
            }
        }
        private void Render()
        {
            var manager = DreamRunManager.Current; var run = manager.DisplayRun;
            var inventory = Player.m_localPlayer.GetInventory(); var npc = run.content.encounter;
            int stamp = 17;
            foreach (var item in inventory.GetAllItems())
                stamp = unchecked(stamp * 31 + item.m_stack * 7 + item.m_quality * 13 + item.m_gridPos.x * 17 + item.m_gridPos.y * 19);
            bool waiting = !manager.CanUseContent;
            if (sequence == run.content.sequence && stamp == inventoryStamp && busy == waiting) return;
            inventoryStamp = stamp; busy = waiting;
            // Keep buttons alive between state changes, including mouse press/release.
            TranceWidgets.Clear(root); sequence = run.content.sequence;
            var title = TranceWidgets.Text(root, Native("$npc_haldor"), 25, TranceWidgets.Ink);
            title.rectTransform.anchoredPosition = new Vector2(0, -24); title.alignment = TextAnchor.MiddleCenter;
            var coins = TranceWidgets.Text(root, Native(DreamContentTransactions.Coins(inventory) + " $item_coins"), 19, TranceWidgets.Ink);
            coins.rectTransform.anchoredPosition = new Vector2(0, -66); coins.alignment = TextAnchor.MiddleCenter;
            for (int i = 0; i < npc.offers.Count; i++)
            {
                var offer = npc.offers[i]; var prefab = ObjectDB.instance.GetItemPrefab(offer.prefab);
                if (!prefab) continue;
                var item = prefab.GetComponent<ItemDrop>().m_itemData;
                var row = TranceWidgets.Rect("Offer", root, new Vector2(0, 138 - i * 68), new Vector2(640, 62));
                var icon = item.GetIcon(); if (icon) TranceWidgets.Image("Item", row, new Vector2(-282, 0), new Vector2(46, 46), icon, offer.sold ? Color.gray : Color.white);
                var label = TranceWidgets.Text(row, Native(item.m_shared.m_name), 18, offer.sold ? Color.gray : TranceWidgets.Ink);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, .5f);
                label.rectTransform.sizeDelta = new Vector2(300, 54); label.rectTransform.anchoredPosition = new Vector2(-86, 0);
                label.alignment = TextAnchor.MiddleLeft;
                label.text += " x" + offer.amount;
                bool available = !offer.sold && manager.CanUseContent && DreamContentTransactions.Coins(inventory) >= offer.price && inventory.CanAddItem(item, offer.amount);
                var button = TranceWidgets.Button(row, Native(offer.price + " $item_coins"), () => manager.UseContent("buy", offer.id), available, null);
                var rect = button.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(178, 44); rect.anchoredPosition = new Vector2(220, 0);
            }
            var close = TranceWidgets.Button(root, Native("$menu_cancel"), Close, true, null).GetComponent<RectTransform>();
            close.sizeDelta = new Vector2(180, 42); close.anchoredPosition = new Vector2(0, -228);
        }
        private void Close()
        {
            if (root) { root.gameObject.SetActive(false); Destroy(root.gameObject); }
            root = null; room = null;
            if (inputHeld) { inputHeld = false; GUIManager.BlockInput(false); }
        }
        private static string Native(string text) => global::Localization.instance.Localize(text);
        private void OnDisable() => Close();
        private void OnDestroy() { Close(); if (current == this) current = null; }
    }
}
