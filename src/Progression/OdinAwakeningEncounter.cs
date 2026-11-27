using System;
using System.Globalization;
using System.Collections.Generic;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Progression
{
    // One instance on the graphical client; not a network prefab, no actor RPC, no
    // shared quest state. Only the local character's permanent Mark is published.
    internal sealed class OdinAwakeningEncounter : MonoBehaviour
    {
        private const float RetrySeconds = 12f, Approach = 3.5f, TouchDistance = 3f, AbandonDistance = 65f;
        private const float FlightSeconds = 2.4f, EncounterTimeout = 120f;
        private static readonly int Ground = LayerMask.GetMask("terrain");
        private static readonly int Obstacles = LayerMask.GetMask("terrain", "static_solid", "piece", "Default");
        internal static OdinAwakeningEncounter Current { get; private set; }
        private SorceryAwakeningService awakening;
        private ModConfig config;
        private OdinCircleNetwork circles;
        private readonly List<Vector3> excluded = new List<Vector3>();
        private Vector3 circle;
        private bool hasCircle;
        private float exclusionUntil;
        private ManualLogSource log;
        private Player owner;
        private long world;
        private OdinAwakeningJourney journey;
        private GameObject actor, perchedRaven, overlay;
        private Vector3 ceremonialCenter;
        private bool perching;
        private Text hint;
        private AudioSource ravenCall;
        private float callTimer;
        private Image flash;
        private GameObject ravenPrefab, odinPrefab;
        private Vector3 landing, flightStart;
        private float activeSeconds, lastSaved, retry, age, flight, flashTime, tutorialTime;
        private bool flying, tutorial, warned, testPath;
        private string lastDiagnostic;

        internal void Initialize(SorceryAwakeningService service, ModConfig settings, OdinCircleNetwork locator, ManualLogSource logger)
        { awakening = service; config = settings; circles = locator; log = logger; Current = this; }

        private static bool Valid(Player player) => PlayerAuthority.IsLocalOwner(player)
            && PlayerAuthority.IsWorldReady && ZNet.instance && ZNetScene.instance
            && !player.IsDead() && !player.IsTeleporting() && !player.InCutscene();

        private static bool Ready(Player player) => Valid(player) && !player.IsAttached()
            && !player.IsSitting() && !player.InPlaceMode()
            && Input.SorceryInput.AllowsGameplayInput && Application.isFocused;

        internal bool StartTestPath(Player player)
        {
            if (awakening == null || !Valid(player) || !TestAllowed()) return false;
            if (owner != player || world != ZNet.instance.GetWorldUID()) BindCharacter(player);
            CancelEncounter();
            journey = new OdinAwakeningJourney();
            excluded.Clear(); exclusionUntil = 0;
            tutorial = false; tutorialTime = flashTime = 0;
            if (flash) flash.color = Color.clear;
            testPath = true; retry = 0; lastDiagnostic = null;
            log.LogInfo("Private Odin test path requested; close the console to begin.");
            return true;
        }

        private bool TestAllowed() => config != null && config.DebugMode.Value && ZNet.instance
            && (ZNet.instance.IsServer() || SynchronizationManager.Instance.PlayerIsAdmin);

        private void BindCharacter(Player player)
        {
            ResetCharacter();
            owner = player; world = ZNet.instance.GetWorldUID(); journey = new OdinAwakeningJourney();
            if (player.m_customData.TryGetValue(SorcerySaveKeys.AwakeningTime, out var saved)
                && float.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                && !float.IsNaN(seconds) && !float.IsInfinity(seconds) && seconds >= 0)
                activeSeconds = lastSaved = Mathf.Min(seconds, 86400f);
        }

        private void Update()
        {
            if (awakening == null) return;
            var player = Player.m_localPlayer;
            if (!Valid(player))
            {
                if (testPath) Trace("Local player or world became unavailable; test canceled.");
                ResetCharacter();
                return;
            }
            var uid = ZNet.instance.GetWorldUID();
            if (owner != player || world != uid) BindCharacter(player);

            try
            {
                Tick(player);
            }
            catch (Exception error)
            {
                if (!warned) { warned = true; log.LogWarning("Private Odin encounter failed: " + error); }
                CancelEncounter();
                retry = RetrySeconds;
            }
        }

        private void Tick(Player player)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.25f);
            flashTime = Mathf.Max(0, flashTime - Time.unscaledDeltaTime);
            if (flash) flash.color = new Color(0.82f, 0.94f, 1f, 0.9f * Mathf.Clamp01(flashTime / 0.7f));
            if (tutorial)
            {
                tutorialTime -= dt;
                OdinLocalVisual.SetFlying(actor, false);
                if (tutorialTime <= 0 || (actor && Vector3.Distance(player.transform.position, actor.transform.position) > 18f))
                { tutorial = false; ClearActor(); ClearHint(); }
                else SetHint(SorceryLocalization.Format(SorceryLocalizationKeys.Messages.OdinTutorial, config.UseAbility.Value.ToString()));
                return;
            }
            if (testPath && !TestAllowed())
            { testPath = false; CancelEncounter(); }
            if (!testPath && awakening.IsAwakened(player))
            {
                ClearActor(); ClearHint();
                return;
            }
            if (journey.Phase != OdinAwakeningPhase.Waiting)
            {
                age += dt;
                if (!actor || age > EncounterTimeout || Vector3.Distance(player.transform.position, landing) > AbandonDistance)
                { RejectCircle(); return; }
            }
            if (!Ready(player)) { Trace("Waiting for gameplay input (close console/menu, stand up, leave build mode)."); ClearHint(); return; }
            if (!CanStartAt(player)) { Trace("Waiting for loaded dry terrain beneath player."); ClearHint(); return; }
            if (!testPath)
            {
                activeSeconds = Mathf.Min(86400f, activeSeconds + dt);
                if (activeSeconds - lastSaved >= 5f) SaveTime();
            }
            retry = Mathf.Max(0, retry - dt);
            if (journey.Phase == OdinAwakeningPhase.Waiting)
            {
                if (!testPath && activeSeconds < config.AwakeningDelaySeconds.Value) return;
                if (!hasCircle && circles.TryTake(player, out var found, out var destination))
                {
                    if (!found) { if (testPath) log.LogInfo("Private Odin test: no eligible StoneCircle found; retrying."); retry = 30f; return; }
                    circle = destination; hasCircle = true; retry = 0;
                    Trace("Circle found: " + circle + "; distance=" + OdinCircleSelection.Distance(player.transform.position, circle).ToString("F0") + " m");
                }
                if (retry > 0) return;
                retry = RetrySeconds;
                if (!hasCircle)
                {
                    if (Time.realtimeSinceStartup >= exclusionUntil) excluded.Clear();
                    Trace(circles.Request(player, excluded, testPath) ? "Circle query submitted." : "Circle query not ready; will retry.");
                    return;
                }
                if (!PreparePrefabs()) return;
                var forward = GameCamera.instance ? GameCamera.instance.transform.forward : player.transform.forward;
                forward.y = 0;
                if (forward.sqrMagnitude < 0.01f) forward = player.transform.forward;
                // First introduce the guide within sight; subsequent hops lead
                // toward the selected circle.
                if (!TryLanding(player, forward, 6f, out var spot)
                    && !TryRouteLanding(player, out spot))
                { Trace("No valid first landing toward " + circle); RejectCircle(); return; }
                actor = OdinLocalVisual.Create(ravenPrefab, "PrivateGuidingRaven", spot,
                    Face(spot, player.transform.position));
                if (!actor) { Trace("Hugin visual copy has no visible mesh; retrying."); return; }
                landing = spot;
                if (!journey.TryBegin()) { ClearActor(); return; }
                age = 0;
                // Start in front of the player at eye height, not directly overhead.
                flightStart = player.transform.position + forward.normalized * 3f + Vector3.up * 1.8f;
                actor.transform.position = flightStart;
                flight = 0; flying = true;
                OdinLocalVisual.SetFlying(actor, true);
                ravenCall = OdinRavenCall.Create(actor);
                OdinRavenCall.Play(ravenCall);
                callTimer = 4f;
                Trace("Raven created; first landing=" + spot + "; renderers=" + actor.GetComponentsInChildren<Renderer>(true).Length);
                SetHint(SorceryLocalization.Translate(SorceryLocalizationKeys.Messages.OdinFollow));
                return;
            }
            if (journey.Phase == OdinAwakeningPhase.Raven)
            {
                callTimer -= dt;
                if (callTimer <= 0f)
                {
                    OdinRavenCall.Play(ravenCall);
                    callTimer = UnityEngine.Random.Range(5f, 8f);
                    if (testPath) Trace("Raven waiting/flight: " + OdinLocalVisual.DescribeBody(actor));
                }
                if (flying)
                {
                    flight += dt;
                    var t = Mathf.Clamp01(flight / FlightSeconds);
                    var p = Vector3.Lerp(flightStart, landing, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 2.5f);
                    actor.transform.SetPositionAndRotation(p, Face(flightStart, landing));
                    OdinLocalVisual.SetFlying(actor, true);
                    if (t >= 1f)
                    {
                        flying = false;
                        OdinLocalVisual.SetFlying(actor, false);
                        actor.transform.SetPositionAndRotation(landing, Face(landing, player.transform.position));
                        OdinLocalVisual.AnchorRavenBody(actor);
                        OdinRavenCall.Play(ravenCall);
                        callTimer = 5f;
                        Trace("Raven landed: " + OdinLocalVisual.DescribeBody(actor));
                        if (perching)
                        {
                            perching = false;
                            if (!TryCircleCenter(player, out var center, out _)) { RejectCircle(); return; }
                            ceremonialCenter = center;
                            if (!journey.TryApproachRaven(true)) { RejectCircle(); return; }
                            if (!odinPrefab) odinPrefab = OdinLocalVisual.OdinPrefab();
                            if (!odinPrefab) { Trace("Odin prefab unavailable at circle."); RejectCircle(); return; }
                            perchedRaven = actor;
                            actor = OdinLocalVisual.Create(odinPrefab, "PrivateOdin", ceremonialCenter,
                                Face(ceremonialCenter, player.transform.position));
                            if (!actor) { RejectCircle(); return; }
                            landing = ceremonialCenter;
                            var glow = actor.AddComponent<Light>();
                            glow.type = LightType.Point; glow.color = new Color(0.65f, 0.85f, 1f);
                            glow.range = 7f; glow.intensity = 0.55f; glow.shadows = LightShadows.None;
                        }
                    }
                    return;
                }
                OdinLocalVisual.SetFlying(actor, false);
                if (Vector3.Distance(player.transform.position, landing) > Approach)
                {
                    // Keep the first hint visible while the guide is waiting.
                    SetHint(SorceryLocalization.Translate(SorceryLocalizationKeys.Messages.OdinFollow));
                    return;
                }
                age = 0;
                if (OdinCircleSelection.Arrived(player.transform.position, circle))
                {
                    if (!TryCircleCenter(player, out var center, out var perch)) { RejectCircle(); return; }
                    ceremonialCenter = center;
                    flightStart = actor.transform.position; landing = perch; flight = 0; flying = true; perching = true;
                    ClearHint();
                    return;
                }
                if (!TryRouteLanding(player, out var next)) { RejectCircle(); return; }
                if (!journey.TryApproachRaven()) return;
                flightStart = actor.transform.position; landing = next; flight = 0; flying = true;
                ClearHint();
                return;
            }
            if (journey.Phase == OdinAwakeningPhase.Odin)
            {
                OdinLocalVisual.SetFlying(perchedRaven, false);
                if (CanInteract(player))
                    SetHint(SorceryLocalization.Translate(SorceryLocalizationKeys.Messages.OdinTouch));
                else ClearHint();
            }
        }

        private bool TryRouteLanding(Player player, out Vector3 next)
        {
            next = default;
            var origin = player.transform.position;
            var distance = OdinCircleSelection.Distance(origin, circle);
            if (distance <= OdinCircleSelection.ArrivalDistance)
                return TryLanding(player, circle - origin, 3f, out next);
            // Long journeys use any number of short, forward-progressing stops.
            var direction = circle - origin;
            foreach (var step in new[] { Mathf.Min(16f, distance - 5f), Mathf.Min(9f, distance - 4f), 5f })
                if (TryLanding(player, direction, step, out var candidate)
                    && OdinCircleSelection.Advances(origin, candidate, circle))
                { next = candidate; return true; }
            return false;
        }

        private bool TryCircleCenter(Player player, out Vector3 center, out Vector3 perch)
        {
            center = default; perch = default;
            if (!hasCircle || !OdinCircleSelection.Arrived(player.transform.position, circle)
                || !ZNetScene.instance.IsAreaReady(circle)) return false;
            // Keep Odin at the actual location center, not a random point near it.
            var probe = new Vector3(circle.x, player.transform.position.y + 8f, circle.z);
            if (!Physics.Raycast(probe, Vector3.down, out var hit, 18f, Ground, QueryTriggerInteraction.Ignore)
                || hit.normal.y < 0.82f || hit.point.y < Floating.GetLiquidLevel(hit.point, 1) + 0.35f
                || Physics.CheckCapsule(hit.point + Vector3.up * 0.5f, hit.point + Vector3.up * 1.8f,
                    0.4f, Obstacles, QueryTriggerInteraction.Ignore)
                || Physics.CheckSphere(hit.point + Vector3.up, 5f, LayerMask.GetMask("piece"), QueryTriggerInteraction.Ignore)
                || Physics.Linecast(player.transform.position + Vector3.up, hit.point + Vector3.up, Obstacles, QueryTriggerInteraction.Ignore))
                return false;
            // Require surviving natural upright stones around the location. A cleared
            // or entirely built-over circle is not a suitable ceremonial site.
            var pillars = new HashSet<Collider>();
            float bestPerchDistance = float.PositiveInfinity;
            for (int i = 0; i < 32; i++)
            {
                var offset = Quaternion.Euler(0, i * 11.25f, 0) * Vector3.forward;
                foreach (var radius in new[] { 4f, 6f, 8f, 10f, 12f, 14f })
                {
                    var p = hit.point + offset * radius;
                    if (Physics.Raycast(p + Vector3.up * 9f, Vector3.down, out var top, 7f,
                        LayerMask.GetMask("static_solid"), QueryTriggerInteraction.Ignore)
                        && top.point.y > hit.point.y + 2f && top.normal.y > 0.2f
                        && !top.collider.GetComponentInParent<Piece>())
                    {
                        pillars.Add(top.collider);
                        float distance = Vector3.Distance(top.point, player.transform.position);
                        if (distance < bestPerchDistance)
                        { bestPerchDistance = distance; perch = top.point + Vector3.up * 0.05f; }
                    }
                }
            }
            if (pillars.Count < 3) return false;
            center = hit.point; return true;
        }

        private void RejectCircle()
        {
            Trace("Rejected circle/route; choosing another destination.");
            if (hasCircle)
            {
                if (excluded.Count >= OdinCircleSelection.MaximumExcluded) excluded.RemoveAt(0);
                excluded.Add(circle); exclusionUntil = Time.realtimeSinceStartup + 300f;
            }
            CancelEncounter();
        }

        private void Trace(string message)
        {
            if (!testPath || message == lastDiagnostic) return;
            lastDiagnostic = message;
            log.LogInfo("[AwakeningPath] " + message);
        }

        private static bool CanStartAt(Player player)
        {
            // No encounters in water, on roofs or aboard moving vehicles.
            var p = player.transform.position;
            return ZNetScene.instance.IsAreaReady(p) && p.y >= Floating.GetLiquidLevel(p, 1) + 0.25f
                && Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, 1.5f, Ground, QueryTriggerInteraction.Ignore);
        }

        private bool PreparePrefabs()
        {
            if (!ravenPrefab) ravenPrefab = OdinLocalVisual.RavenPrefab();
            if (!odinPrefab) odinPrefab = OdinLocalVisual.OdinPrefab();
            if (!ravenPrefab)
            {
                Trace("Hugin prefab not found among loaded Ravens/tutorial objects.");
                if (!warned) { warned = true; log.LogWarning("Private Odin encounter: native Hugin visual unavailable; will retry."); }
                return false;
            }
            Trace("Hugin source=" + ravenPrefab.name + "; Odin source=" + (odinPrefab ? odinPrefab.name : "not loaded yet"));
            return true;
        }

        private static Quaternion Face(Vector3 from, Vector3 to)
        {
            var direction = to - from; direction.y = 0;
            return direction.sqrMagnitude > 0.001f ? Quaternion.LookRotation(direction) : Quaternion.identity;
        }

        private static bool TryLanding(Player player, Vector3 direction, float distance, out Vector3 position)
        {
            position = default;
            var origin = player.transform.position;
            direction.y = 0;
            if (direction.sqrMagnitude < 0.001f) direction = Vector3.forward;
            direction.Normalize();
            foreach (var angle in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f })
            {
                var candidate = origin + Quaternion.Euler(0, angle, 0) * direction * distance;
                if (!Physics.Raycast(candidate + Vector3.up * 4f, Vector3.down, out var hit, 8f, Ground, QueryTriggerInteraction.Ignore)
                    || hit.normal.y < 0.82f || Mathf.Abs(hit.point.y - origin.y) > 2.5f
                    || hit.point.y < Floating.GetLiquidLevel(hit.point, 1) + 0.35f
                    || !ZNetScene.instance.IsAreaReady(hit.point)) continue;
                if (Physics.CheckCapsule(hit.point + Vector3.up * 0.45f, hit.point + Vector3.up * 1.8f,
                    0.35f, Obstacles, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Linecast(origin + Vector3.up, hit.point + Vector3.up, Obstacles, QueryTriggerInteraction.Ignore)) continue;
                position = hit.point;
                return true;
            }
            return false;
        }

        private bool CanInteract(Player player)
        {
            if (owner != player || !Ready(player) || journey?.Phase != OdinAwakeningPhase.Odin
                || !actor || (!testPath && awakening.IsAwakened(player)) || (testPath && !TestAllowed()) || !GameCamera.instance) return false;
            var target = actor.transform.position + Vector3.up * 1.1f;
            var camera = GameCamera.instance.transform;
            var delta = target - camera.position;
            return Vector3.Distance(player.transform.position, actor.transform.position) <= TouchDistance
                && Vector3.Dot(camera.forward, delta.normalized) >= 0.85f
                && !Physics.Linecast(camera.position, target, Obstacles, QueryTriggerInteraction.Ignore);
        }

        internal static bool CapturesInteraction(Player player) => Current && Current.CanInteract(player);

        internal static bool TryInteract(Player player)
        {
            var current = Current;
            if (!current || !current.CanInteract(player)) return false;
            try { current.Complete(player); }
            catch (Exception error)
            {
                current.log.LogWarning("Private Odin interaction presentation failed: " + error);
                current.CancelEncounter();
            }
            // Never route the same press to another ability if the private actor captured it.
            return true;
        }

        private bool Complete(Player player)
        {
            // A replay for an awakened character is presentation only.
            if (!journey.TryTouchOdin(() => CompleteGrant(testPath, awakening.IsAwakened(player),
                () => awakening.CompleteOdinAwakening(player)))) return false;
            if (!testPath) SaveTime();
            testPath = false;
            ClearActor();
            flashTime = 0.7f;
            EnsureOverlay();
            flash.color = new Color(0.82f, 0.94f, 1f, 0.9f);
            // The messenger and subtitle are also entirely local; no native
            // tutorial spawning or chat broadcast is required.
            if (TryLanding(player, player.transform.forward, 4f, out var spot))
                actor = OdinLocalVisual.Create(ravenPrefab, "PrivateHugin", spot, Face(spot, player.transform.position));
            // If no safe landing exists, the local tutorial subtitle still works.
            // Do not place the messenger inside geometry as a fallback.
            tutorial = true; tutorialTime = 24f;
            OdinLocalVisual.Talk(actor);
            SetHint(SorceryLocalization.Format(SorceryLocalizationKeys.Messages.OdinTutorial, config.UseAbility.Value.ToString()));
            return true;
        }

        internal static bool CompleteGrant(bool replay, bool awakened, Func<bool> grant) =>
            awakened ? replay : grant != null && grant();

        private void EnsureOverlay()
        {
            if (overlay) return;
            overlay = new GameObject("PrivateOdinOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            overlay.transform.SetParent(transform, false);
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 160;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            flash = TranceWidgets.Image("Flash", overlay.transform, Vector2.zero, Vector2.zero, null, Color.clear);
            TranceWidgets.Stretch(flash.rectTransform);
            hint = TranceWidgets.Text(overlay.transform, "", 25, new Color(0.92f, 0.96f, 1f));
            var rect = hint.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f); rect.anchoredPosition = new Vector2(0, -180);
            rect.sizeDelta = new Vector2(1000, 180);
            hint.alignment = TextAnchor.MiddleCenter; hint.raycastTarget = false;
            var outline = hint.gameObject.AddComponent<Outline>(); outline.effectColor = Color.black;
        }
        private void SetHint(string text) { EnsureOverlay(); hint.text = text; }
        private void ClearHint() { if (hint) hint.text = ""; }
        private void ClearActor()
        {
            if (actor) { actor.SetActive(false); Destroy(actor); }
            if (perchedRaven) { perchedRaven.SetActive(false); Destroy(perchedRaven); }
            actor = perchedRaven = null; ravenCall = null; callTimer = 0f; flying = perching = false;
        }
        private void SaveTime()
        {
            if (!PlayerAuthority.IsLocalOwner(owner)) return;
            owner.m_customData[SorcerySaveKeys.AwakeningTime] = activeSeconds.ToString("R", CultureInfo.InvariantCulture);
            lastSaved = activeSeconds;
        }
        private void CancelEncounter()
        {
            circles?.Cancel(); hasCircle = false;
            ClearActor(); ClearHint(); journey?.Reset(); age = 0; retry = RetrySeconds;
        }
        private void ResetCharacter()
        {
            if (owner && !testPath && !awakening.IsAwakened(owner)) SaveTime();
            circles?.Cancel(); hasCircle = false; excluded.Clear(); exclusionUntil = 0;
            ClearActor(); ClearHint();
            if (flash) flash.color = Color.clear;
            owner = null; world = 0; journey = null;
            activeSeconds = lastSaved = retry = age = flight = flashTime = tutorialTime = 0;
            tutorial = testPath = false;
        }
        private void OnDisable() => ResetCharacter();
        private void OnDestroy()
        {
            ResetCharacter();
            if (overlay) Destroy(overlay);
            if (Current == this) Current = null;
        }
    }
}
