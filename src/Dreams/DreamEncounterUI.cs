using System.Linq;
using BepInEx;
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
        private int page;
        private bool repairTab;
        private bool mouseHeld;
        private bool deferRender;
        private float next;
        internal static bool Open(DreamRoom source)
        {
            var manager = DreamRunManager.Current; var run = manager?.DisplayRun;
            if (!source || !source.Ready || !manager || !manager.CanUseContent || (run?.content?.encounter == null || run.content.encounter.kind == DreamEncounterKind.Campfire)
                || source.Data.GetString(DreamFloorManager.RunTag, "") != run.id
                || source.Data.GetInt(DreamFloorManager.RevisionTag, 0) != run.revision
                || SorceryUI.GameplayBlocked || !GUIManager.CustomGUIFront
                || !DreamContentTransactions.Near(run, run.content.encounter.position, Player.m_localPlayer.transform.position)) return false;
            current = manager.GetComponent<DreamEncounterUI>() ?? manager.gameObject.AddComponent<DreamEncounterUI>();
            current.room = source; current.revision = run.revision; current.sequence = -1; current.page = 0;
            current.repairTab = false;
            current.mouseHeld = false;
            current.deferRender = false;
            current.root = TranceWidgets.Rect("Dream encounter", GUIManager.CustomGUIFront.transform, Vector2.zero, new Vector2(700, 540));
            current.root.gameObject.AddComponent<Image>().color = new Color(.055f, .05f, .04f, .98f);
            GUIManager.BlockInput(true); current.inputHeld = true;
            try { current.Render(); return true; }
            catch (System.Exception error) { current.Close(); Debug.LogError("[DreamEncounter] Cannot open window: " + error); return false; }
        }
        private void Update()
        {
            if (!root) { if (inputHeld) Close(); return; }
            // Sample every frame so a click shorter than the render interval is
            // still protected on its release frame.
            bool held = UnityInput.Current.GetKey(KeyCode.Mouse0);
            deferRender = held || mouseHeld; mouseHeld = held;
            var manager = DreamRunManager.Current; var run = manager?.DisplayRun;
            if (!room || (run?.content?.encounter == null || run.content.encounter.kind == DreamEncounterKind.Campfire) || run.revision != revision || !Player.m_localPlayer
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
            // Wear can change every frame (for example a lit torch). Keep native
            // buttons alive through press/release, even when the repair price changes.
            if (deferRender) return;
            var manager = DreamRunManager.Current; var run = manager.DisplayRun;
            var inventory = Player.m_localPlayer.GetInventory(); var npc = run.content.encounter;
            int stamp = 17;
            foreach (var item in inventory.GetAllItems())
                stamp = unchecked(stamp * 31 + item.m_stack * 7 + item.m_quality * 13 + item.m_gridPos.x * 17 + item.m_gridPos.y * 19
                    + item.m_durability.GetHashCode()
                    + (item.m_dropPrefab ? item.m_dropPrefab.name.GetStableHashCode() : 0));
            bool waiting = !manager.CanUseContent;
            if (sequence == run.content.sequence && stamp == inventoryStamp && busy == waiting) return;
            inventoryStamp = stamp; busy = waiting;
            // Keep buttons alive between state changes, including mouse press/release.
            TranceWidgets.Clear(root); sequence = run.content.sequence;
            var title = TranceWidgets.Text(root, Native(DreamNpcVisual.NameToken(npc.kind)), 25, TranceWidgets.Ink);
            title.rectTransform.anchoredPosition = new Vector2(0, -24); title.alignment = TextAnchor.MiddleCenter;
            var coins = TranceWidgets.Text(root, Native(DreamContentTransactions.Coins(inventory) + " $item_coins"), 19, TranceWidgets.Ink);
            coins.rectTransform.anchoredPosition = new Vector2(0, -66); coins.alignment = TextAnchor.MiddleCenter;
            if (npc.kind == DreamEncounterKind.Craftsman)
            {
                var upgradeTab = TranceWidgets.Button(root, Native(Localization.SorceryLocalizationKeys.Dreams.UpgradeTab),
                    () => SelectTab(false), repairTab, null).GetComponent<RectTransform>();
                upgradeTab.sizeDelta = new Vector2(190, 36); upgradeTab.anchoredPosition = new Vector2(-100, 166);
                var repairs = TranceWidgets.Button(root, Native(Localization.SorceryLocalizationKeys.Dreams.RepairTab),
                    () => SelectTab(true), !repairTab, null).GetComponent<RectTransform>();
                repairs.sizeDelta = new Vector2(190, 36); repairs.anchoredPosition = new Vector2(100, 166);
                RenderUpgrades(manager, run, inventory);
            }
            else for (int i = 0; i < npc.offers.Count; i++)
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
                var duplicate = DreamContentTransactions.Duplicate(inventory, offer.prefab);
                if (!DreamUpgradeRules.Maintainable(duplicate, run.id)) duplicate = null;
                if (duplicate != null) label.text += "\n<size=14>" + Native(duplicate.m_quality < duplicate.m_shared.m_maxQuality
                    ? Localization.SorceryLocalizationKeys.Dreams.UpgradeFind : DreamRepairRules.NeedsRepair(duplicate)
                        ? Localization.SorceryLocalizationKeys.Dreams.RepairFind : "$inventory_maxquality") + "</size>";
                bool available = !offer.sold && manager.CanUseContent && DreamContentTransactions.Coins(inventory) >= offer.price
                    && (duplicate != null ? DreamContentTransactions.CanImproveDuplicate(duplicate, run.id) : inventory.CanAddItem(item, offer.amount));
                var button = TranceWidgets.Button(row, Native(offer.price + " $item_coins"), () => manager.UseContent("buy", offer.id), available, null);
                var rect = button.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(178, 44); rect.anchoredPosition = new Vector2(220, 0);
            }
            var close = TranceWidgets.Button(root, Native("$menu_cancel"), Close, true, null).GetComponent<RectTransform>();
            close.sizeDelta = new Vector2(180, 42); close.anchoredPosition = new Vector2(0, -228);
        }
        private void SelectTab(bool repair)
        { repairTab = repair; page = 0; sequence = -1; Render(); }
        private void RenderUpgrades(DreamRunManager manager, DreamRun run, Inventory inventory)
        {
            string operation = repairTab ? "repair" : "upgrade";
            var items = inventory.GetAllItems().Where(item => repairTab
                ? DreamRepairRules.Eligible(item, run.id, out _) && DreamRepairRules.NeedsRepair(item)
                : DreamUpgradeRules.Eligible(item, run.id, out _))
                .OrderBy(item => item.m_gridPos.y).ThenBy(item => item.m_gridPos.x).ToArray();
            int pages = System.Math.Max(1, (items.Length + 4) / 5); page = System.Math.Min(page, pages - 1);
            for (int i = page * 5; i < System.Math.Min(items.Length, page * 5 + 5); i++)
            {
                var item = items[i]; DreamRepairRules.Eligible(item, run.id, out int technology);
                bool maximum = !repairTab && item.m_quality >= item.m_shared.m_maxQuality;
                int baseCost = run.content.upgradeBaseCost == 0 ? 8 : run.content.upgradeBaseCost;
                int cost = repairTab ? DreamRepairRules.Price(DreamRepairRules.Value(technology, item.m_quality, baseCost), item.m_durability, item.GetMaxDurability())
                    : DreamUpgradeRules.Price(technology, item.m_quality, baseCost);
                var row = TranceWidgets.Rect("Equipment", root, new Vector2(0, 110 - (i % 5) * 68), new Vector2(640, 62));
                var icon = item.GetIcon(); if (icon) TranceWidgets.Image("Item", row, new Vector2(-282, 0), new Vector2(46, 46), icon, maximum ? Color.gray : Color.white);
                string text = Native(item.m_shared.m_name) + "\n" + (repairTab
                    ? System.Math.Max(0, item.m_durability).ToString("0.#") + " / " + item.GetMaxDurability().ToString("0.#")
                    : item.m_quality + " → " + System.Math.Min(item.m_quality + 1, item.m_shared.m_maxQuality));
                var label = TranceWidgets.Text(row, text, 18, maximum ? Color.gray : TranceWidgets.Ink);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(.5f, .5f);
                label.rectTransform.sizeDelta = new Vector2(300, 54); label.rectTransform.anchoredPosition = new Vector2(-86, 0);
                label.alignment = TextAnchor.MiddleLeft;
                int x = item.m_gridPos.x, y = item.m_gridPos.y, quality = item.m_quality;
                bool available = !maximum && manager.CanUseContent && DreamContentTransactions.Coins(inventory) >= cost;
                var button = TranceWidgets.Button(row, maximum ? Native("$inventory_maxquality") : Native(cost + " $item_coins"),
                    () => manager.UseContent(operation, item.m_dropPrefab.name, x, y, quality), available, null);
                var rect = button.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(178, 44); rect.anchoredPosition = new Vector2(220, 0);
            }
            if (pages <= 1) return;
            var previous = TranceWidgets.Button(root, "←", () => { page--; sequence = -1; Render(); }, page > 0, null).GetComponent<RectTransform>();
            previous.sizeDelta = new Vector2(70, 42); previous.anchoredPosition = new Vector2(-250, -228);
            var nextPage = TranceWidgets.Button(root, "→", () => { page++; sequence = -1; Render(); }, page + 1 < pages, null).GetComponent<RectTransform>();
            nextPage.sizeDelta = new Vector2(70, 42); nextPage.anchoredPosition = new Vector2(250, -228);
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
