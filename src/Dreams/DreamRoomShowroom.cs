using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // No DreamRun, inventory swap, ZNetView, source gameplay component or region allocation.
    internal sealed class DreamRoomShowroom : MonoBehaviour
    {
        internal static DreamRoomShowroom Current { get; private set; }
        internal readonly DreamTeleportService Teleport = new DreamTeleportService();
        private Func<bool> debug;
        private ManualLogSource log;
        private DreamMarkerWorkspace workspace;
        private GameObject gallery, tools, markerPrefab;
        private PieceTable hammer;
        private Material[] colors;
        private Font font;
        private readonly List<(DreamRoomDefinition definition, Transform root, Vector3 landing)> sections
            = new List<(DreamRoomDefinition, Transform, Vector3)>();
        private readonly Dictionary<string, DreamSpawnMarker> markers = new Dictionary<string, DreamSpawnMarker>(StringComparer.Ordinal);
        private Player player;
        private Vector3 origin;
        private Quaternion heading;
        private bool returning, building, menuVisible;
        private bool session;
        private bool toolFailed;
        private int index;
        private int returnAttempts;
        private float poll, nextPlacement;
        private Coroutine construction;
        private Abilities.AbilityController abilities;
        private bool abilitiesEnabled;
        private DreamPassageDebug passagePlanes;
        private DreamVeilPreview veilPreview;
        // Keep save-position recovery alive even if Unity destroys scene geometry
        // before the persistent plugin receives its world-teardown update.
        internal bool Active => session;
        internal bool Busy => Active || Teleport.Protected;
        internal bool Allowed => debug?.Invoke() == true && Core.PlayerAuthority.IsLocalOwner(Player.m_localPlayer)
            && ZNet.instance && !ZNet.instance.IsDedicated()
            && (ZNet.instance.IsServer() || Jotunn.Managers.SynchronizationManager.Instance.PlayerIsAdmin);
        internal bool Editing => Allowed && Active && gallery && sections.Count>0 && !building && !returning && !Teleport.Protected && player == Player.m_localPlayer;
        internal Vector3? SavePosition => Busy && player ? origin : (Vector3?)null;
        internal void Initialize(Func<bool> debug, ManualLogSource log) { this.debug = debug; this.log = log; Current = this; }
        private static readonly Action<Player> refreshPieces = AccessTools.MethodDelegate<Action<Player>>(AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList"));
        private static readonly Action<Player> refreshGhost = AccessTools.MethodDelegate<Action<Player>>(AccessTools.Method(typeof(Player), "SetupPlacementGhost"));
        private static readonly Action<Player, bool> refreshPlacement = AccessTools.MethodDelegate<Action<Player, bool>>(AccessTools.Method(typeof(Player), "UpdatePlacementGhost"));
        private static readonly AccessTools.FieldRef<Player, GameObject> ghost = AccessTools.FieldRefAccess<Player, GameObject>("m_placementGhost");

        internal bool Command(string[] args)
        {
            if (args.Length < 2 || (args[1] != "showroom" && args[1] != "mark")) return false;
            try
            {
                // Returning is always available, even when debug was just disabled.
                if (args.Length == 3 && args[1] == "showroom" && args[2] == "exit") { Exit(); return true; }
                if (!Allowed) { Report("Dream showroom: UtilitySorcery DebugMode and administrator rights required."); return true; }
                if(args.Length==3 && args[1]=="mark" && args[2]=="import")
                {
                    // Explicit import can recover a damaged working file. Keep the
                    // old workspace and its durable backup until validation succeeds.
                    var candidate=workspace ?? new DreamMarkerWorkspace(Path.Combine(Paths.ConfigPath,"UtilitySorcery","Dreams"),false);
                    candidate.Import();workspace=candidate;
                    RefreshMarkers();Info();Report(workspace.ExportPath);return true;
                }
                if (workspace == null) workspace = new DreamMarkerWorkspace(Path.Combine(Paths.ConfigPath, "UtilitySorcery", "Dreams"));
                if (args[1] == "mark")
                {
                    if (args.Length != 3) { Report("sorcery dream mark export|import"); return true; }
                    if (args[2] == "export") { workspace.Export(); Report(workspace.ExportPath); }
                    else Report("sorcery dream mark export|import");
                    return true;
                }
                if (args.Length == 3 && (args[2] == "forestcrypt" || args[2] == "sunkencrypt"))
                { Open(args[2] == "forestcrypt" ? Room.Theme.ForestCrypt : Room.Theme.SunkenCrypt); return true; }
                if (!Editing) { Report("Dream showroom is not ready."); return true; }
                if(args.Length==4 && args[2]=="veil")
                {
                    string mode=args[3];
                    if(mode=="reload"){DreamVeilSettings.Reload(log);return true;}
                    if(mode=="dissolve"){if(veilPreview)veilPreview.Dissolve();return true;}
                    if(mode!="old" && mode!="new" && mode!="compare" && mode!="mask" && mode!="off")
                    {log.LogWarning("[DreamVeil] Showroom modes: old|new|compare|mask|dissolve|off|reload");return true;}
                    ClearVeilPreview();
                    if(mode!="off")
                    {
                        var root=new GameObject("Dream veil showroom preview");root.transform.SetParent(sections[index].root,false);
                        veilPreview=root.AddComponent<DreamVeilPreview>();
                        try {veilPreview.Prepare(sections[index].definition,mode,log);}
                        catch {ClearVeilPreview();throw;}
                    }
                    return true;
                }
                if (args.Length == 3 && args[2] == "passages")
                {
                    if(passagePlanes){Destroy(passagePlanes.gameObject);passagePlanes=null;}
                    else
                    {
                        var section=sections[index];var ports=new List<DreamPassage>();
                        for(int p=0;p<section.definition.ports.Length;p++)
                        {
                            var port=section.definition.ports[p];
                            ports.Add(new DreamPassage {Id=section.definition.id+"p"+p,Turn=port.outward,Width=port.width,Height=port.height,
                                Center=DreamFloorPlanner.Add(port.point,DreamFloorPlanner.P(0,port.height/2,0))});
                        }
                        passagePlanes=DreamPassageDebug.Create(section.root,ports);
                        log.LogInfo("[DreamNavigation] Showroom port geometry template="+section.definition.id+" ports="+ports.Count);
                    }
                }
                else if (args.Length == 3 && args[2] == "next") Navigate((index + 1) % sections.Count);
                else if (args.Length == 3 && args[2] == "prev") Navigate((index + sections.Count - 1) % sections.Count);
                else if (args.Length == 3 && args[2] == "list")
                    for (int i = 0; i < sections.Count; i++) Report((i + 1) + "/" + sections.Count + " | " + sections[i].definition.id
                        + " | Маркеров: " + workspace.Data.Markers(sections[i].definition.id).Count());
                else if (args.Length == 4 && args[2] == "goto")
                { int target = sections.FindIndex(s => s.definition.id == args[3]); if (target < 0) Report("Unknown showroom room: " + args[3]); else Navigate(target); }
                else Report("sorcery dream showroom forestcrypt|sunkencrypt|exit|next|prev|goto <roomId>|list");
            }
            catch (Exception error)
            { log.LogError("[DreamShowroom] Command failed; last saved markup retained: " + error); Report(error.Message); }
            return true;
        }
        private void Open(Room.Theme theme)
        {
            if (Busy) throw new InvalidOperationException("Exit the current showroom before opening another theme.");
            var manager = DreamRunManager.Current;
            player = Player.m_localPlayer;
            if (!player || player.IsDead() || player.IsTeleporting() || player.IsAttached() || player.InCutscene()
                || !DreamTeleportService.Ordinary(player.transform.position) || manager && !manager.CanOpenShowroom)
                throw new InvalidOperationException("Finish the active dream or transition before opening a showroom.");
            if (DreamRoomCatalog.Current?.Ready != true) throw new InvalidOperationException("Dream room geometry catalog is still loading or unavailable.");
            EnsureTool();
            if(toolFailed || !markerPrefab)throw new InvalidOperationException("Dream marker tool is unavailable; see the previous showroom error.");
            origin = player.transform.position; heading = player.transform.rotation;
            if(!DreamTeleportService.SafeSurface(origin,out var supported) || Vector3.Distance(origin,supported)>.3f)
                throw new InvalidOperationException("Stand on a stable surface before opening a showroom.");
            abilities = player.GetComponent<Abilities.AbilityController>();
            if (abilities) { abilitiesEnabled = abilities.enabled; abilities.enabled = false; }
            session = true;
            gallery = new GameObject("UtilitySorcery local room showroom");
            // Vertical isolation from every persistent dream slot (height 5000) and native interiors.
            gallery.transform.position = new Vector3(Mathf.Clamp(origin.x, -6000, 6000), 8000, Mathf.Clamp(origin.z, -6000, 6000));
            building = true; returning = false; returnAttempts = 0;
            construction = StartCoroutine(Build(theme));
        }
        private IEnumerator Build(Room.Theme theme)
        {
            bool complete = false;
            try
            {
                var definitions = DreamCatalogData.Current.ShowroomRooms(theme);
                float spacing = Math.Max(48, definitions.Max(d => Math.Max(d.size.x, d.size.z)) + 16);
                for (int i = 0; i < definitions.Length; i++)
                {
                    var definition = definitions[i];
                    var section = new GameObject(definition.id); section.transform.SetParent(gallery.transform, false);
                    section.transform.localPosition = new Vector3(i % 6 * spacing, 0, i / 6 * spacing);
                    var room = DreamRoomCatalog.Current.Instantiate(definition.id, section.transform, 3);
                    room.transform.localPosition = Vector3.zero; room.transform.localRotation = Quaternion.identity;
                    // A small local landing outside the first portal avoids guessing an indoor spawn surface.
                    var port = definition.ports[0];
                    var local = (Vector3)port.point + (Vector3)DreamFloorPlanner.Direction(port.outward) * 1.6f;
                    var pad = GameObject.CreatePrimitive(PrimitiveType.Cube); pad.name = "Showroom landing";
                    pad.layer = LayerMask.NameToLayer("piece"); pad.transform.SetParent(section.transform, false);
                    pad.transform.localPosition = local - Vector3.up * .15f;
                    pad.transform.localScale = new Vector3(3.2f, .3f, 3.2f);
                    pad.GetComponent<Renderer>().sharedMaterial = Jotunn.Managers.PrefabManager.Instance.GetPrefab("wood_floor").GetComponentInChildren<Renderer>(true).sharedMaterial;
                    sections.Add((definition, room.transform, section.transform.TransformPoint(local + Vector3.up * .15f)));
                    yield return null;
                }
                RefreshMarkers(); Physics.SyncTransforms();
                building = false; Navigate(0); complete = true;
            }
            finally
            {
                building = false; construction = null;
                if (!complete && gallery && !returning) Exit();
            }
        }
        private void Navigate(int target)
        {
            if (building || returning || Teleport.Protected || !player) return;
            DreamMarkerTypesUI.CloseCurrent();
            var landing = sections[target].landing;
            Physics.SyncTransforms();
            // The gallery is already local, but the destination sector can be
            // unloaded (notably when wrapping from the last column to the next row).
            // Starting native teleport loads it; readiness is gated during the move.
            if (!ZNetScene.instance || !DreamTeleportService.SupportedSurface(landing, out var safe))
                throw new InvalidOperationException("Showroom landing is obstructed: " + sections[target].definition.id);
            index = target;
            ClearVeilPreview();
            if(passagePlanes){Destroy(passagePlanes.gameObject);passagePlanes=null;}
            Teleport.Begin(player, safe, Quaternion.LookRotation(sections[target].root.position - safe + Vector3.up * (safe.y - sections[target].root.position.y)), default, false, DreamSettings.TransitionTimeout);
            Info();
        }
        private void Update()
        {
            if (debug == null) return;
            if (Busy)
            {
                if (!player || player != Player.m_localPlayer || !ZNet.instance || !ZNetScene.instance)
                { Cleanup(true); return; }
                if ((!Allowed || !gallery) && !returning) Exit();
                Teleport.Tick();
                if (Teleport.Protected && Teleport.InFlight && !player.IsTeleporting()
                    && Vector3.Distance(player.transform.position,Teleport.Target)<=1 && Teleport.Ready(true))
                {
                    Teleport.Release();
                    if (returning) Cleanup(false);
                }
                else if (Teleport.Protected && Time.realtimeSinceStartup > Teleport.Deadline)
                {
                    log.LogWarning("[DreamShowroom] Teleport timed out; returning to the recorded position with protection retained.");
                    Exit();
                }
                if (Editing && player.transform.position.y < gallery.transform.position.y - 14) Navigate(index);
                if (abilities) abilities.enabled = false;
            }
            if (Time.realtimeSinceStartup < poll) return;
            poll = Time.realtimeSinceStartup + .25f;
            if (ObjectDB.instance && Allowed && !toolFailed)
                try { EnsureTool(); }
                catch(Exception error) {toolFailed=true;log.LogError("[DreamShowroom] Marker tool unavailable: "+error);}
            bool show = Allowed && !toolFailed;
            if (markerPrefab && hammer && (menuVisible != show || hammer.m_pieces.Contains(markerPrefab) != show))
            {
                menuVisible = show;
                if (show) hammer.m_pieces.Add(markerPrefab); else hammer.m_pieces.Remove(markerPrefab);
                var local = Player.m_localPlayer;
                if (local)
                {
                    if (!show) hammer.SetSelected(Vector2Int.zero);
                    refreshPieces(local);
                    if(!show && local.GetBuildTool()==hammer)refreshGhost(local);
                }
            }
        }
        internal void Exit()
        {
            if (!Busy || !player) return;
            ClearVeilPreview();
            DreamMarkerTypesUI.CloseCurrent();
            returning = true;
            if (construction != null) { StopCoroutine(construction); construction = null; building = false; }
            Teleport.Cancel();
            var target = returnAttempts == 0 ? origin : returnAttempts < 9
                ? origin + new Vector3(Mathf.Cos(returnAttempts)*3,1,Mathf.Sin(returnAttempts)*3) : DreamTeleportService.Fallback();
            if(DreamTeleportService.SafeSurface(target,out var safe))target=safe;
            returnAttempts++;
            Teleport.Begin(player, target, heading, default, false, DreamSettings.TransitionTimeout);
        }
        private void Cleanup(bool restore)
        {
            ClearVeilPreview();
            DreamMarkerTypesUI.CloseCurrent();
            if (construction != null) { StopCoroutine(construction); construction = null; }
            if (restore && player && Busy)
            {
                Teleport.Cancel();
                // Teardown may run after ZNetScene disappeared. Save hooks still project origin.
                player.transform.SetPositionAndRotation(origin, heading);
                var body = player.GetComponent<Rigidbody>(); if (body) { body.position = origin; body.rotation = heading; body.linearVelocity = Vector3.zero; }
            }
            Teleport.Release();
            if (abilities) abilities.enabled = abilitiesEnabled;
            abilities = null;
            if (gallery) { gallery.SetActive(false); Destroy(gallery); }
            gallery = null; sections.Clear(); markers.Clear(); player = null; returning = building = session = false;
            passagePlanes=null;
        }
        private void ClearVeilPreview()
        {
            if(veilPreview){veilPreview.gameObject.SetActive(false);Destroy(veilPreview.gameObject);veilPreview=null;}
        }
        private void EnsureTool()
        {
            if(toolFailed)return;
            var item = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab("Hammer") : null;
            var table = item ? item.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_buildPieces : null;
            if (!table) return;
            if (hammer != table)
            { if (hammer && markerPrefab) hammer.m_pieces.Remove(markerPrefab); hammer = table; menuVisible = false; }
            if (markerPrefab) return;
            tools = new GameObject("UtilitySorcery local marker tool"); tools.SetActive(false); DontDestroyOnLoad(tools);
            // The player build strips Unlit/Color. Reuse the same native unlit
            // canvas material as the existing rune and particle visuals.
            var native = Canvas.GetDefaultCanvasMaterial();
            if (!native || !native.shader || !native.shader.isSupported
                || !native.HasProperty("_MainTex") || !native.HasProperty("_Color"))
                throw new InvalidOperationException("Dream marker unlit shader is unavailable.");
            colors = new[] { Color.yellow, Color.red, Color.cyan, Color.magenta, Color.green }
                .Select(c => new Material(native) { color = c, mainTexture = Texture2D.whiteTexture, renderQueue = 3000 }).ToArray();
            foreach(var material in colors)
            {
                material.SetInt("unity_GUIZTestMode", (int)CompareFunction.LessEqual);
                material.DisableKeyword("UNITY_UI_CLIP_RECT");
                material.DisableKeyword("UNITY_UI_ALPHACLIP");
            }
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            markerPrefab = new GameObject("UtilitySorcery_DreamSpawnMarker"); markerPrefab.transform.SetParent(tools.transform, false);
            markerPrefab.layer = LayerMask.NameToLayer("piece");
            var piece = markerPrefab.AddComponent<Piece>();
            piece.m_name = "Dream Spawn Marker"; piece.m_description = ""; piece.m_category = Piece.PieceCategory.Misc;
            piece.m_resources = Array.Empty<Piece.Requirement>(); piece.m_craftingStation = null;
            piece.m_enabled = true; piece.m_allowedInDungeons = true; piece.m_canRotate = true;
            piece.m_clipEverything = true; piece.m_noInWater = false; piece.m_spaceRequirement = 0;
            var floor = Jotunn.Managers.PrefabManager.Instance.GetPrefab("wood_floor");
            if (floor) piece.m_icon = floor.GetComponent<Piece>().m_icon;
            var marker = markerPrefab.AddComponent<DreamSpawnMarker>();
            marker.CreateVisual(colors, font, false);
            log.LogInfo("[DreamShowroom] Marker tool ready; shader=" + native.shader.name);
        }
        internal bool IsMarker(Piece piece) => piece && piece.GetComponent<DreamSpawnMarker>();
        internal void Add(Vector3 point, Quaternion rotation)
        {
            if (!Editing || Time.realtimeSinceStartup < nextPlacement) return;
            var section = sections[index]; var local = section.root.InverseTransformPoint(point);
            if (!DreamSpawnPointCatalog.AuthoringBounds(section.definition).Contains(local)) return;
            float yaw = (Quaternion.Inverse(section.root.rotation) * rotation).eulerAngles.y;
            var data = new DreamSpawnMarkerData { id = "marker_" + Guid.NewGuid().ToString("N"),
                types = new[]{"Loot"}, position = new[] { local.x, local.y, local.z }, yaw = yaw };
            workspace.Edit(catalog =>
            {
                var room = catalog.rooms.FirstOrDefault(r => r.id == section.definition.id);
                if (room == null) { room = new DreamRoomMarkers { id = section.definition.id }; catalog.rooms.Add(room); }
                room.markers.Add(data);
            });
            nextPlacement = Time.realtimeSinceStartup + .25f;
            RefreshMarkers(); Info();
        }
        internal void Cycle(DreamSpawnMarker marker)
        {
            if (!Editing || !marker || !markers.ContainsValue(marker)) return;
            workspace.Cycle(marker.RoomId,marker.MarkerId);
            RefreshMarkers();
        }
        internal void SetTypes(DreamSpawnMarker marker,string[] types)
        {
            if(!Editing || !marker || !markers.ContainsValue(marker))throw new InvalidOperationException("Dream marker is no longer editable.");
            workspace.SetTypes(marker.RoomId,marker.MarkerId,types);RefreshMarkers();
        }
        private void Remove(DreamSpawnMarker marker)
        {
            if (!Editing || !marker || !markers.ContainsValue(marker)) return;
            workspace.Edit(catalog => catalog.rooms.Single(r => r.id == marker.RoomId).markers.RemoveAll(m => m.id == marker.MarkerId));
            RefreshMarkers(); Info();
        }
        private void RefreshMarkers()
        {
            if (!gallery) return;
            var retained = new HashSet<string>(StringComparer.Ordinal);
            foreach (var section in sections)
            foreach (var data in workspace.Data.Markers(section.definition.id))
            {
                string key = section.definition.id + "/" + data.id; retained.Add(key);
                if (!markers.TryGetValue(key, out var marker) || !marker)
                {
                    var root = new GameObject(key); root.layer = LayerMask.NameToLayer("piece_nonsolid");
                    root.transform.SetParent(section.root, false);
                    marker = root.AddComponent<DreamSpawnMarker>(); marker.CreateVisual(colors, font, true); markers[key] = marker;
                }
                marker.SetData(section.definition.id, data);
            }
            foreach (var key in markers.Keys.Where(k => !retained.Contains(k)).ToArray())
            { if (markers[key]) { markers[key].gameObject.SetActive(false); Destroy(markers[key].gameObject); } markers.Remove(key); }
        }
        private void Info()
        {
            if (!gallery || sections.Count == 0 || !player) return;
            var room = sections[index].definition;
            player.Message(MessageHud.MessageType.Center, room.theme + " | " + room.id + " | " + (index + 1) + "/" + sections.Count
                + " | Маркеров: " + workspace.Data.Markers(room.id).Count());
        }
        private void Report(string message) { log.LogInfo("[DreamShowroom] " + message); if (Console.instance) Console.instance.Print(message); }
        private void OnDestroy()
        {
            Cleanup(true);
            if (hammer && markerPrefab) hammer.m_pieces.Remove(markerPrefab);
            if (tools) Destroy(tools);
            if (colors != null) foreach (var color in colors) if (color) Destroy(color);
            if (Current == this) Current = null;
        }

        // Return false after local placement/removal: UpdatePlacement must not consume
        // resources/durability, raise skills or record vanilla construction statistics.
        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
        private static class Place
        {
            private static bool Prefix(Player __instance, Piece piece, ref bool __result)
            {
                var editor = Current;
                if (!editor)
                { if(piece && piece.GetComponent<DreamSpawnMarker>()) { __result=false; return false; } return true; }
                bool special = editor.IsMarker(piece);
                if (!special && (!editor.Busy || __instance != editor.player)) return true;
                __result = false;
                if (special && editor.Editing && !DreamMarkerTypesUI.BlocksInput && __instance == editor.player)
                {
                    refreshPlacement(__instance,true);
                    var preview = ghost(__instance);
                    if (preview && preview.activeInHierarchy && editor.Surface(preview.transform.position))
                        try { editor.Add(preview.transform.position, preview.transform.rotation); }
                        catch (Exception error) { editor.log.LogError("[DreamShowroom] Marker was not placed: " + error); }
                }
                return false;
            }
        }
        // Also close direct API/other-mod calls to PlacePiece for the special prefab.
        [HarmonyPatch(typeof(Player), nameof(Player.PlacePiece))]
        private static class DirectPlace
        {
            private static bool Prefix(Player __instance, Piece piece, Vector3 pos, Quaternion rot)
            {
                var editor = Current;
                if (!editor) return !piece || !piece.GetComponent<DreamSpawnMarker>();
                if (!editor.IsMarker(piece)) return !editor.Busy || __instance != editor.player;
                if (editor.Editing && !DreamMarkerTypesUI.BlocksInput && __instance == editor.player && editor.Surface(pos))
                    try { editor.Add(pos, rot); } catch (Exception error) { editor.log.LogError("[DreamShowroom] Marker was not placed: " + error); }
                return false;
            }
        }
        private bool Surface(Vector3 point)
        {
            return Editing && Physics.Raycast(point + Vector3.up * .3f, Vector3.down, out var hit, .65f,
                LayerMask.GetMask("piece", "Default", "static_solid", "Default_small"), QueryTriggerInteraction.Ignore)
                && hit.normal.y >= .5f && hit.collider.transform.IsChildOf(sections[index].root);
        }
        [HarmonyPatch(typeof(Player), "RemovePiece")]
        private static class Demolish
        {
            private static bool Prefix(Player __instance, ref bool __result)
            {
                var editor = Current;
                if (!editor || !editor.Busy || __instance != editor.player) return true;
                __result = false;
                var camera = GameCamera.instance;
                if (editor.Editing && !DreamMarkerTypesUI.BlocksInput && camera && Physics.Raycast(camera.transform.position, camera.transform.forward, out var hit, 50,
                    LayerMask.GetMask("piece", "piece_nonsolid", "Default", "static_solid"), QueryTriggerInteraction.Collide)
                    && Vector3.Distance(__instance.GetEyePoint(), hit.point) <= 8)
                    try { editor.Remove(hit.collider.GetComponentInParent<DreamSpawnMarker>()); }
                    catch (Exception error) { editor.log.LogError("[DreamShowroom] Marker was not removed: " + error); }
                return false;
            }
        }
        [HarmonyPatch(typeof(Player), "FindHoverObject")]
        private static class Hover
        {
            private static void Postfix(Player __instance, ref GameObject hover)
            {
                var editor=Current;var camera=GameCamera.instance;
                if(!editor || !editor.Editing || __instance!=editor.player || !camera)return;
                if(Physics.Raycast(camera.transform.position,camera.transform.forward,out var hit,50,
                    LayerMask.GetMask("piece","piece_nonsolid","Default","static_solid","Default_small","terrain"),QueryTriggerInteraction.Collide)
                    && Vector3.Distance(__instance.GetEyePoint(),hit.point)<=3.5f)
                {
                    var marker=hit.collider.GetComponentInParent<DreamSpawnMarker>();
                    if(marker && marker.MarkerId!=null)hover=marker.gameObject;
                }
            }
        }
        [HarmonyPatch(typeof(Player), "GetBuildStamina")]
        private static class Cost
        { private static void Postfix(Player __instance, ref float __result) { if (Current && Current.Busy && __instance == Current.player) __result = 0; } }
        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class Available
        {
            private static void Prefix(PieceTable __instance, Player player, ref HashSet<string> knownRecipies)
            {
                var editor = Current;
                if (!editor || __instance != editor.hammer || !editor.markerPrefab) return;
                bool show = editor.Allowed && !editor.toolFailed && player == Player.m_localPlayer;
                if (!show) __instance.m_pieces.Remove(editor.markerPrefab);
                else
                {
                    if (!__instance.m_pieces.Contains(editor.markerPrefab)) __instance.m_pieces.Add(editor.markerPrefab);
                    // Native menu requires a known recipe name; never persist it on Player.
                    knownRecipies = new HashSet<string>(knownRecipies) { "Dream Spawn Marker" };
                }
            }
        }
        [HarmonyPatch(typeof(Player), "AddKnownPiece")]
        private static class Discovery
        {
            // The free editor piece must never become a permanent recipe/unlock.
            private static bool Prefix(Piece piece) => !piece || !piece.GetComponent<DreamSpawnMarker>();
        }
    }
}
