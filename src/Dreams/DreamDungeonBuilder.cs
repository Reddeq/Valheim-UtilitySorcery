using System;
using BepInEx.Logging;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamDungeonBuilder : IDisposable
    {
        private readonly ManualLogSource log;
        private readonly DreamRoomCatalog catalog;
        private readonly DreamArenaCatalog arenaCatalog;
        internal DreamDungeonBuilder(ManualLogSource log)
        { this.log = log; catalog = new DreamRoomCatalog(log); arenaCatalog = new DreamArenaCatalog(); PrefabManager.OnVanillaPrefabsAvailable += Register; }
        private void Register()
        {
            try
            {
                var root = PrefabManager.Instance.CreateEmptyPrefab(SorceryPrefabIds.World.DreamRoom, true);
                UnityEngine.Object.DestroyImmediate(root.GetComponent<Collider>());
                UnityEngine.Object.DestroyImmediate(root.GetComponent<Renderer>());
                UnityEngine.Object.DestroyImmediate(root.GetComponent<MeshFilter>());
                var view = root.GetComponent<ZNetView>(); view.m_persistent = true; view.m_type = ZDO.ObjectType.Solid;
                root.AddComponent<DreamRoom>();
                root.AddComponent<DreamContentView>();
                PrefabManager.Instance.AddPrefab(new CustomPrefab(root, false));
                log.LogInfo("[DreamFloor] Registered procedural floor root.");
            }
            catch (Exception error) { log.LogError("[DreamFloor] Root registration failed: " + error); }
            finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
        }
        public void Dispose() { PrefabManager.OnVanillaPrefabsAvailable -= Register; catalog.Dispose(); arenaCatalog.Dispose(); }
    }
    public sealed class DreamRoom : MonoBehaviour
    {
        internal ZDO Data { get; private set; }
        internal DreamFloorLayout Layout { get; private set; }
        internal bool Ready { get; private set; }
#if DREAM_DIAGNOSTICS
        internal readonly System.Collections.Generic.List<GameObject> CapGeometry = new System.Collections.Generic.List<GameObject>();
#endif
        private bool failed;
        private bool preparing;
        private Coroutine arenaRoutine;
        private System.Collections.IEnumerator arenaPreparation;
        private long preparationStarted;
        internal string FailureReason { get; private set; }
        private string runId;
        private static readonly System.Collections.Generic.Dictionary<string, DreamRoom> Loaded = new System.Collections.Generic.Dictionary<string, DreamRoom>();
        internal static bool EnemyGeometryReady(ZDO enemy) => Loaded.TryGetValue(enemy.GetString(DreamFloorManager.RunTag,""),out var room)
            && room && room.isActiveAndEnabled && room.Ready && room.Data != null
            && room.Data.GetInt(DreamFloorManager.FloorTag,0)==enemy.GetInt(DreamFloorManager.FloorTag,0)
            && room.Data.GetInt(DreamFloorManager.RevisionTag,0)==enemy.GetInt(DreamFloorManager.RevisionTag,0);
        private void OnDestroy()
        {
            CancelArenaPreparation();
            if (runId != null && Loaded.TryGetValue(runId, out var current) && current == this)
                Loaded.Remove(runId);
        }
        private void OnDisable() => CancelArenaPreparation();
        private bool HasNewerLoaded() => runId != null && Loaded.TryGetValue(runId, out var current) && current && current != this
            && current.Data != null && Data != null && current.Data.GetInt(DreamFloorManager.RevisionTag, 0) > Data.GetInt(DreamFloorManager.RevisionTag, 0);
        private void CancelArenaPreparation()
        {
            if (!preparing) return;
            var pending = arenaPreparation;
            if (arenaRoutine != null) StopCoroutine(arenaRoutine);
            // Unity stopping a coroutine is not our resource-release contract.
            // Explicit Dispose executes our finally even when a callback was interrupted.
            (pending as IDisposable)?.Dispose();
        }
        private void Update()
        {
            if (Ready || failed || preparing || measurement) return;
            var view = GetComponent<ZNetView>();
            if (!view || !view.IsValid()) return;
            Data = view.GetZDO();
            if (!Data.GetBool(DreamFloorManager.CompleteTag, false)) return;
            if (preparationStarted == 0) preparationStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                var catalog = DreamRoomCatalog.Current; catalog?.Poll();
                if (catalog?.FailureReason != null) throw new InvalidOperationException(catalog.FailureReason);
                if (catalog?.Ready != true) return;
                runId = Data.GetString(DreamFloorManager.RunTag, "");
                if (Loaded.TryGetValue(runId, out var newer) && newer && newer.Data.GetInt(DreamFloorManager.RevisionTag, 0) > Data.GetInt(DreamFloorManager.RevisionTag, 0))
                { failed = true; gameObject.SetActive(false); return; }
                Layout = DreamCodec.Decode<DreamFloorLayout>(Data.GetString(SorceryZdoKeys.Dream.Layout, ""));
                DreamFloorPlanner.Validate(Layout);
                if (Layout.floor != Data.GetInt(DreamFloorManager.FloorTag, 0)) throw new InvalidOperationException("Mismatched floor layout.");
                var profile = new DreamPreparationProfile(Layout, readyStarted: preparationStarted);
                if (Layout.kind == DreamFloorKind.Arena)
                {
                    preparing = true; arenaPreparation = PrepareArena(catalog, profile);
                    var routine = StartCoroutine(arenaPreparation);
                    if (preparing) arenaRoutine = routine;
                    return;
                }
                PrepareDungeon(catalog, profile);
            }
            catch (Exception error)
            { failed = true; FailureReason = error.Message; UnityEngine.Debug.LogError("[UtilitySorcery DreamFloor] Floor geometry unavailable: " + error); }
        }
        private void PrepareDungeon(DreamRoomCatalog catalog, DreamPreparationProfile profile)
        {
            // Stage the entire floor before publishing Ready or hiding the accepted one.
            // A construction failure leaves the previous floor available for rollback.
            var content = new GameObject("Dream dungeon geometry"); content.transform.SetParent(transform, false);
            bool accepted = false;
            try
            {
                BuildGeometry(catalog, profile, content.transform);
                using (profile.Measure(DreamStage.Sync)) Physics.SyncTransforms();
                using (profile.Measure(DreamStage.Colliders)) DreamGeometry.RequireColliders(content, true);
                using (profile.Measure(DreamStage.Atmosphere)) content.AddComponent<DreamAtmosphereController>().Prepare(this);
                if (HasNewerLoaded()) throw new InvalidOperationException("A newer floor completed during dungeon preparation.");
                Loaded.TryGetValue(runId, out var previous);
                if (previous && previous != this) previous.gameObject.SetActive(false);
                Ready = true; Loaded[runId] = this; accepted = true;
            }
            finally
            {
                if (!accepted) { content.SetActive(false); UnityEngine.Object.Destroy(content); }
                profile.Finish(accepted);
            }
        }
        private System.Collections.IEnumerator PrepareArena(DreamRoomCatalog catalog, DreamPreparationProfile profile)
        {
            GameObject content = null;
            DreamArenaGeometry arena = null;
            System.Collections.IEnumerator[] steps = null;
            Loaded.TryGetValue(runId, out var previous);
            bool accepted = false, previousHidden = false;
            try
            {
                content = new GameObject("Dream arena geometry"); content.transform.SetParent(transform, false);
                arena = content.AddComponent<DreamArenaGeometry>();
                var traversal = new DreamArenaTraversal();
                steps = new[] { arena.Build(this, DreamArenaCatalog.Current, catalog, profile), traversal.Validate(this, arena, profile) };
                for (int stage = 0; stage < steps.Length; stage++)
                {
                    if (stage == 1)
                    {
                        if (previous && previous != this) { previousHidden = true; previous.gameObject.SetActive(false); }
                        using (profile.Measure(DreamStage.Sync)) Physics.SyncTransforms();
                    }
                    while (true)
                    {
                        bool more;
                        try { more = steps[stage].MoveNext(); }
                        catch (Exception error) { RejectArena(error); yield break; }
                        if (!more) break;
                        profile.ObserveFrame(); yield return steps[stage].Current;
                    }
                }
                if (traversal.Failure != null) { RejectArena(new InvalidOperationException(traversal.Failure)); yield break; }
                if (HasNewerLoaded()) { RejectArena(new InvalidOperationException("A newer floor completed during arena preparation.")); yield break; }
                try
                {
                    using (profile.Measure(DreamStage.Atmosphere)) content.AddComponent<DreamAtmosphereController>().Prepare(this);
                }
                catch (Exception error) { RejectArena(error); yield break; }
                Ready = true; Loaded[runId] = this; accepted = true;
            }
            finally
            {
                if (steps != null) foreach (var step in steps) (step as IDisposable)?.Dispose();
                if (!accepted)
                {
                    if (content)
                    {
                        content.SetActive(false);
                        if (arena) arena.ReleaseResources();
                        UnityEngine.Object.Destroy(content);
                    }
                    if (previousHidden && previous && previous != this && !HasNewerLoaded()) previous.gameObject.SetActive(true);
                    if (!failed) RejectArena(new InvalidOperationException("Arena preparation was interrupted."));
                }
                preparing = false; arenaRoutine = null; arenaPreparation = null; profile.Finish(accepted);
            }
        }
        private void RejectArena(Exception error)
        { failed = true; FailureReason = error.Message; UnityEngine.Debug.LogError("[UtilitySorcery DreamArena] Floor rejected: " + error); }
        private bool measurement;
        private void BuildGeometry(DreamRoomCatalog catalog, DreamPreparationProfile profile, Transform into)
        {
            var material = PrefabManager.Instance.GetPrefab("wood_floor").GetComponentInChildren<Renderer>(true).sharedMaterial;
            using (profile.Measure(DreamStage.Rooms))
            {
                foreach (var room in Layout.rooms)
                {
                    var model = catalog.Instantiate(room.room, into, Layout.catalog);
                    model.transform.localPosition = room.position; model.transform.localRotation = Quaternion.Euler(0, room.turn * 90, 0);
                }

                // Persisted v1/v2 floors still have six-metre gaps. New floors join
                // native ports directly and need neither adapters nor portal frames.
                if (Layout.generator < 3)
                    for (int i = 1; i < Layout.rooms.Count; i++)
                    {
                        var room = Layout.rooms[i]; var parent = Layout.rooms[room.parent];
                        var a = DreamFloorPlanner.Port(parent, room.parentPort);
                        var direction = (parent.turn + DreamFloorPlanner.Definition(parent.room).ports[room.parentPort].outward) % 4;
                        var adapter = UnityEngine.Object.Instantiate(catalog.Adapter, into, false);
                        adapter.transform.localPosition = a; adapter.transform.localRotation = Quaternion.Euler(0, direction * 90, 0);
                        Frame(into, room, room.port, material); Frame(into, parent, room.parentPort, material);
                    }
            }
            using (profile.Measure(DreamStage.Caps))
            {
                foreach (var cap in Layout.caps)
                {
                    var placement = DreamEndCaps.Placement(Layout.rooms[cap.room], cap.port, Layout.catalog, cap.template);
                    var model = catalog.Instantiate(placement.room, into, Layout.catalog);
                    model.transform.localPosition = placement.position; model.transform.localRotation = Quaternion.Euler(0, placement.turn * 90, 0);
#if DREAM_DIAGNOSTICS
                    CapGeometry.Add(model);
#endif
                }
            }
            using (profile.Measure(DreamStage.Exits))
            {
                if (Layout.generator >= 10)
                {
                    DreamExitPresentation.Prop(Layout.nextProp, into, Layout.next, Layout.nextYaw, true);
                    DreamExitPresentation.Prop(Layout.wakeProp, into, Layout.wake, Layout.wakeYaw, false);
                }
                else
                {
                    var exitRoom = Layout.rooms[Layout.exit];
                    var side = (Vector3)DreamFloorPlanner.Rotate(DreamFloorPlanner.P(1, 0, 0), exitRoom.turn);
                    var entryDirection = (exitRoom.turn + DreamFloorPlanner.Definition(exitRoom.room).ports[exitRoom.port].outward) % 4;
                    var veg = UnityEngine.Object.Instantiate(catalog.Vegvisir, into, false);
                    veg.name = "Dream next floor"; veg.transform.localPosition = (Vector3)Layout.next + (Layout.generator>=9 ? Vector3.zero : side * DreamExitPresentation.RuneSide);
                    veg.transform.localRotation = Quaternion.Euler(0, Layout.generator>=9 ? Layout.nextYaw : ((entryDirection + 2) % 4) * 90, 0);
                    veg.AddComponent<DreamNextFloor>();
                    var wake = Block(into, "Dream wake", (Vector3)Layout.wake + (Layout.generator>=9 ? Vector3.zero : side * DreamExitPresentation.WakeSide) + new Vector3(0, .275f, 0), new Vector3(.25f, .55f, .25f), material);
                    if(Layout.generator>=9)wake.transform.localRotation=Quaternion.Euler(0,Layout.wakeYaw,0);
                    wake.AddComponent<DreamExit>();
                }
            }
            profile.ObserveGeometry(gameObject);
        }
        internal static DreamRoom Measurement(DreamFloorLayout layout, Vector3 position, DreamPreparationProfile profile)
        {
            var root = new GameObject("Dream profiling geometry"); root.transform.position = position;
            var room = root.AddComponent<DreamRoom>(); room.measurement = true; room.Layout = layout;
            try { room.BuildGeometry(DreamRoomCatalog.Current, profile, root.transform); return room; }
            catch { UnityEngine.Object.DestroyImmediate(root); throw; }
        }
        internal static GameObject CreateAdapter(Transform parent)
        {
            var material = PrefabManager.Instance.GetPrefab("wood_floor").GetComponentInChildren<Renderer>(true).sharedMaterial;
            var adapter = new GameObject(SorceryPrefabIds.World.DreamTransition); adapter.transform.SetParent(parent, false);
            Block(adapter.transform, "Floor", new Vector3(0, -.125f, 3), new Vector3(3, .25f, 6.1f), material);
            Block(adapter.transform, "Ceiling", new Vector3(0, 3.625f, 3), new Vector3(3, .25f, 6.1f), material);
            Block(adapter.transform, "Wall", new Vector3(-1.4f, 1.75f, 3), new Vector3(.25f, 3.5f, 6.1f), material);
            Block(adapter.transform, "Wall", new Vector3(1.4f, 1.75f, 3), new Vector3(.25f, 3.5f, 6.1f), material);
            return adapter;
        }
        private void Frame(Transform into, DreamPlacement room, int port, Material material)
        {
            var def = DreamFloorPlanner.Definition(room.room); var p = def.ports[port];
            var frame = new GameObject("Dream portal frame"); frame.transform.SetParent(into, false);
            frame.transform.localPosition = DreamFloorPlanner.Port(room, port);
            frame.transform.localRotation = Quaternion.Euler(0, (room.turn + p.outward) * 90, 0);
            var corners = new System.Collections.Generic.List<DreamPoint>();
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                    corners.Add(DreamFloorPlanner.Rotate(DreamFloorPlanner.Sub(DreamFloorPlanner.P(x * def.size.x / 2, 0, z * def.size.z / 2), p.point), -p.outward));
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var corner in corners) { minX = Mathf.Min(minX, corner.x); maxX = Mathf.Max(maxX, corner.x); }
            float minY = -def.size.y / 2 - p.point.y, maxY = def.size.y / 2 - p.point.y;
            void Panel(float left, float right, float bottom, float top)
            {
                if (right - left > .01f && top - bottom > .01f)
                    Block(frame.transform, "Seal", new Vector3((left + right) / 2, (bottom + top) / 2, 0), new Vector3(right - left, top - bottom, .25f), material);
            }
            Panel(minX, -1.25f, minY, maxY); Panel(1.25f, maxX, minY, maxY);
            Panel(-1.25f, 1.25f, 3.5f, maxY); Panel(-1.25f, 1.25f, minY, 0);
        }
        private static GameObject Block(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube); block.name = name; block.layer = LayerMask.NameToLayer("piece");
            block.transform.SetParent(parent, false); block.transform.localPosition = position; block.transform.localScale = scale;
            block.GetComponent<Renderer>().sharedMaterial = material; return block;
        }
        internal bool Interact(Player player, bool next)
        {
            var manager = DreamRunManager.Current;
            if (!Ready || !manager || !manager.Active || Data.GetString(DreamFloorManager.RunTag, "") != manager.RunId
                || Data.GetInt(DreamFloorManager.FloorTag, 0) != manager.Floor
                || Data.GetInt(DreamFloorManager.RevisionTag, 0) != manager.Revision) return false;
            var anchor = transform.TransformPoint(next ? Layout.next : Layout.wake);
            if (Vector3.Distance(player.transform.position, anchor) > 3.5f) return false;
            manager.UseExit(next, Data.m_uid); return true;
        }
    }
    public sealed class DreamNextFloor : MonoBehaviour, Hoverable, Interactable
    {
        public float GetHoverOffset() => 0;
        public string GetHoverName() => global::Localization.instance.Localize(SorceryLocalizationKeys.Dreams.NextFloor);
        public string GetHoverText() => DreamInteractionPrompt.Action(SorceryLocalizationKeys.Dreams.NextFloor);
        public bool Interact(Humanoid user, bool hold, bool alt) => !hold && user is Player p && p == Player.m_localPlayer && GetComponentInParent<DreamRoom>().Interact(p, true);
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
    public sealed class DreamExit : MonoBehaviour, Hoverable, Interactable
    {
        public float GetHoverOffset() => 0;
        public string GetHoverName() => global::Localization.instance.Localize(SorceryLocalizationKeys.Dreams.ExitAction);
        public string GetHoverText() => DreamInteractionPrompt.Action(SorceryLocalizationKeys.Dreams.ExitAction);
        public bool Interact(Humanoid user, bool hold, bool alt) => !hold && user is Player p && p == Player.m_localPlayer && GetComponentInParent<DreamRoom>().Interact(p, false);
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
