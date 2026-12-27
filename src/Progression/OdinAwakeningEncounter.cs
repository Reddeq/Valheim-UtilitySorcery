using System;
using System.Globalization;
using System.Collections.Generic;
using BepInEx.Logging;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ReddeqsUtilitySorcery.Progression
{
    // One instance on the graphical client; not a network prefab, no actor RPC, no
    // shared quest state. Only the local character's permanent Mark is published.
    internal sealed class OdinAwakeningEncounter : MonoBehaviour
    {
        private const float RetrySeconds = 12f, TouchDistance = 3f, AbandonDistance = 65f;
        private const float EncounterTimeout = 120f;
        private static readonly int Ground = LayerMask.GetMask("terrain");
        private static readonly int Obstacles = LayerMask.GetMask("terrain", "static_solid", "piece", "Default");
        internal static OdinAwakeningEncounter Current { get; private set; }
        internal static bool IsEncounterActive => Current && Current.isActiveAndEnabled
            && Current.owner && Current.owner == Player.m_localPlayer
            && (Current.ritual?.Running == true || Current.actor && Current.journey != null && Current.journey.IsActive);
        private SorceryAwakeningService awakening;
        private ModConfig config;
        private OdinCircleNetwork circles;
        private readonly List<Vector3> excluded = new List<Vector3>();
        private Vector3 circle;
        private bool hasCircle;
        private float exclusionUntil;
        private ManualLogSource log;
        private Player owner;
        private OdinRitual ritual;
        private readonly List<Collider> ritualPillars = new List<Collider>();
        private bool pendingTutorial, tutorialReplay;
        private float tutorialAt;
        private long world;
        private OdinAwakeningJourney journey;
        private GameObject actor, perchedRaven, overlay;
        private Vector3 ceremonialCenter;
        private AudioSource ravenCall;
        private Transform teleportEffects;
        private float callTimer;
        private Image flash;
        private GameObject ravenPrefab, odinPrefab;
        private Vector3 landing;
        private readonly OdinRavenGuideRoute guideRoute=new OdinRavenGuideRoute();
        private float activeSeconds, lastSaved, retry, age, flashTime;
        private bool warned, testPath;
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
            OdinNativeTutorial.ClearPending();
            flashTime = 0;
            if (flash) flash.color = Color.clear;
            testPath = true; retry = 0; lastDiagnostic = null;
            log.LogInfo("Private Odin test path requested; close the console to begin.");
            return true;
        }

        internal void ResetProgression(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            // Do not call ResetCharacter with the old elapsed time: it saves that time.
            if (owner == player) activeSeconds = lastSaved = 0f;
            ResetCharacter();
            player.m_customData.Remove(SorcerySaveKeys.AwakeningTime);
            OdinNativeTutorial.ClearPending();
            OdinNativeTutorial.ResetSeen(player);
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
                bool wasRunning = ritual?.Running == true;
                ritual?.Tick();
                if (wasRunning && ritual?.Running != true && flash) flash.color = Color.clear;
                if (ritual?.Running == true)
                {
                    EnsureOverlay(); flash.color = new Color(.82f,.94f,1f,ritual.Flash * (LocalPresentationSettings.Reduced ? .2f : 1f)); return;
                }
                if (pendingTutorial && Time.unscaledTime >= tutorialAt)
                {
                    pendingTutorial = false;
                    if (!OdinNativeTutorial.Show(player, TranceKeyBinding.Display(config.UseAbility.Value), tutorialReplay)) log.LogWarning("Native awakening tutorial unavailable.");
                }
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
            if (flash) flash.color = new Color(0.82f, 0.94f, 1f, 0.9f * Mathf.Clamp01(flashTime / 0.7f) * (LocalPresentationSettings.Reduced ? .2f : 1f));
            if (testPath && !TestAllowed())
            { testPath = false; CancelEncounter(); }
            if (!testPath && !awakening.NeedsOdinEncounter(player))
            {
                if (ritual?.Approaching == true) ritual.Cancel();
                ClearActor();
                return;
            }
            if (journey.Phase != OdinAwakeningPhase.Waiting)
            {
                age += dt;
                // The selected destination remains valid even when the guide
                // is left behind. Only the Odin encounter itself can time out.
                if (journey.Phase == OdinAwakeningPhase.Odin &&
                    (!actor || age > EncounterTimeout || Vector3.Distance(player.transform.position, landing) > AbandonDistance))
                { RejectCircle(); return; }
            }
            // Build anticipation on the final approach, even before the raven reaches
            // its perch. The distance is to the selected circle, not the current hop.
            if (hasCircle && journey.Phase == OdinAwakeningPhase.Raven)
            {
                float distance = OdinCircleSelection.Distance(player.transform.position, circle);
                if (ritual != null || distance < OdinCircleSelection.AtmosphereDistance)
                {
                    try
                    {
                        if (ritual == null) ritual = new OdinRitual(transform, log);
                        ritual.Approach(player, circle, distance);
                    }
                    catch (Exception error)
                    {
                        log.LogWarning("Optional approach presentation unavailable: " + error);
                        ritual?.Dispose(); ritual = null;
                    }
                }
            }
            if (!Ready(player)) { Trace("Waiting for gameplay input (close console/menu, stand up, leave build mode)."); return; }
            if (!CanStartAt(player)) { Trace("Waiting for loaded dry terrain beneath player."); return; }
            if (!testPath)
            {
                activeSeconds = Mathf.Min(86400f, activeSeconds + dt);
                if (activeSeconds - lastSaved >= 5f) SaveTime();
            }
            retry = Mathf.Max(0, retry - dt);
            if (journey.Phase == OdinAwakeningPhase.Waiting)
            {
                // An already awakened legacy character has already passed
                // initiation. Offer the guide at the next safe opportunity.
                if (!testPath && !awakening.IsAwakened(player)
                    && activeSeconds < config.AwakeningDelaySeconds.Value) return;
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
                if (!journey.TryBegin()) return;
                OdinTutorialSuspension.DismissExisting();
                age = 0;
                if (OdinCircleSelection.Arrived(player.transform.position, circle))
                { EnterCircle(player); return; }
                if (!PreparePrefabs()) return;
                var forward = GameCamera.instance ? GameCamera.instance.transform.forward : player.transform.forward;
                forward.y = 0;
                if (forward.sqrMagnitude < 0.01f) forward = player.transform.forward;
                // First introduce the guide within sight; subsequent hops lead
                // toward the selected circle.
                if (!TryLanding(player, forward, 6f, out var spot)
                    && !TryLanding(player,circle-player.transform.position,6f,out spot)
                    && !TryRecoveryLanding(player,out spot))
                { Trace("No valid first landing toward " + circle + "; keeping selected circle."); return; }
                TryTeleportGuide(player, spot, false);
                age = 0; retry = 0;

                return;
            }
            if (journey.Phase == OdinAwakeningPhase.Raven)
            {
                // Arrival takes priority over all guide interaction and recovery.
                if (OdinCircleSelection.Arrived(player.transform.position, circle))
                { EnterCircle(player); return; }
                callTimer -= dt;
                if (actor && callTimer <= 0f)
                {
                    OdinRavenCall.Play(ravenCall);
                    callTimer = UnityEngine.Random.Range(5f, 8f);
                    if (testPath) Trace("Raven waiting: " + OdinLocalVisual.DescribeBody(actor));
                }
                var playerPosition=player.transform.position;
                float guideDistance=actor?OdinCircleSelection.Distance(playerPosition,landing):float.PositiveInfinity;
                var guidePresentation=actor?actor.GetComponent<OdinRavenPresentation>():null;
                if (guidePresentation && !guidePresentation.LandingReady) return;
                bool closeToGuide=guideDistance<=OdinRavenGuideRoute.Approach;
                bool playerAhead=actor && OdinRavenGuideRoute.PlayerAhead(playerPosition,landing,circle);
                bool occluded=actor && guideDistance>OdinRavenGuideRoute.OccludedDistance &&
                    Physics.Linecast(playerPosition+Vector3.up*1.5f,landing+Vector3.up*.65f,Obstacles,QueryTriggerInteraction.Ignore);
                bool recover=!actor || (!playerAhead && guideRoute.ShouldRecover(playerPosition,landing,occluded,dt));
                if(!closeToGuide && !playerAhead && !recover) return;
                if(retry>0f) return;
                retry=2f;
                if(!PreparePrefabs()) return;

                // A normal move can only get closer to the same circle compared
                // with BOTH the bird's last landing and the player's position.
                // Recovery is the sole deliberate return, and has its own latch.
                bool returning=recover && !playerAhead;
                Vector3 next;
                bool found=returning?TryRecoveryLanding(player,out next):TryRouteLanding(player,out next);
                if(!found)
                { Trace("Guide cannot find a safe "+(returning?"recovery":"forward")+" landing; keeping the selected circle."); return; }
                bool hadActor=actor;
                if(TryMoveGuide(player,next))
                {
                    if(returning && hadActor) guideRoute.NoteRecovery(playerPosition);
                    else guideRoute.NoteHop();
                    if(closeToGuide) journey.TryApproachRaven();
                    Trace("Raven "+(returning?"recovery":"forward")+" hop: "+guideDistance.ToString("F1")+
                        " m from player; next lead="+OdinCircleSelection.Distance(playerPosition,next).ToString("F1")+
                        " m; remaining="+OdinCircleSelection.Distance(next,circle).ToString("F1")+" m");
                    age=0;
                }
            }
        }

        private void EnterCircle(Player player)
        {
            // Give an already visible flight time to finish before the final perch.
            // No raven is required for arrival if its optional presentation failed.
            var guide=actor?actor.GetComponent<OdinRavenPresentation>():null;
            if(guide && guide.Flying) return;
            // Validate actual location, not the location of the last raven hop.
            if (!ZNetScene.instance.IsAreaReady(circle)) return;
            if (!TryCircleCenter(player, out var center, out var perch)) { RejectCircle(); return; }
            ceremonialCenter = center;
            if (!odinPrefab) odinPrefab = OdinLocalVisual.OdinPrefab();
            if (!odinPrefab) { Trace("Odin prefab unavailable at circle."); RejectCircle(); return; }
            if (!ravenPrefab) ravenPrefab = OdinLocalVisual.RavenPrefab();
            if (ravenPrefab && (TryMoveGuide(player,perch,true) || TryTeleportGuide(player,perch,actor!=null,true)))
                perchedRaven = actor;
            else if (actor) { actor.SetActive(false); Destroy(actor); }
            actor = null;
            if (!journey.TryArriveAtCircle()) { RejectCircle(); return; }
            actor = OdinLocalVisual.Create(odinPrefab, "PrivateOdin", ceremonialCenter,
                Face(ceremonialCenter, player.transform.position));
            if (!actor) { RejectCircle(); return; }
            landing = ceremonialCenter; age = 0;
            var glowObject = new GameObject("Private Odin stable ritual light");
            glowObject.transform.SetParent(actor.transform,false);
            var glow = glowObject.AddComponent<Light>();
            glow.type = LightType.Point; glow.color = new Color(0.65f, 0.85f, 1f);
            glow.range = 9f; glow.intensity = 0.65f; glow.shadows = LightShadows.None;
            OdinSpectralPresence.Install(actor, glow, log);
            try { if (ritual == null) ritual = new OdinRitual(transform, log); ritual.Arrive(player, actor, ceremonialCenter, ritualPillars); }
            catch (Exception error) { log.LogWarning("Optional ritual presentation unavailable: " + error); ritual?.Dispose(); ritual = null; }
            Trace("Arrived at selected circle independently of guiding raven.");
        }

        private Transform EffectsRoot()
        {
            if (!teleportEffects)
            {
                teleportEffects = new GameObject("PrivateRavenTeleportEffects").transform;
                teleportEffects.SetParent(transform, false);
            }
            return teleportEffects;
        }

        // Check the visible bird's entire short arc through loaded terrain.
        // Over long distances (e.g. player portaled away) the original private
        // appearance path remains as a last resort, not the normal guide hop.
        private static bool ClearFlightSegment(Vector3 from,Vector3 to)
        {
            if (!ZNetScene.instance || !ZNetScene.instance.IsAreaReady(to)) return false;
            var start=from+Vector3.up*.65f;
            var end=to+Vector3.up*.65f;
            var delta=end-start;
            return !Physics.CheckSphere(end,.22f,Obstacles,QueryTriggerInteraction.Ignore)
                && (delta.sqrMagnitude<.0001f || !Physics.SphereCast(start,.22f,delta.normalized,
                    out _,delta.magnitude,Obstacles,QueryTriggerInteraction.Ignore));
        }

        private bool CanGuideReach(Vector3 destination)
        {
            var presentation=actor?actor.GetComponent<OdinRavenPresentation>():null;
            return !presentation || presentation.FlightUnavailable || Vector3.Distance(landing,destination)>OdinRavenFlight.MaxDistance
                || presentation.CanFlyTo(destination,ClearFlightSegment);
        }

        private bool TryMoveGuide(Player player,Vector3 destination,bool stonePerch=false)
        {
            var previous=actor;
            var presentation=previous?previous.GetComponent<OdinRavenPresentation>():null;
            if (presentation && presentation.LandingReady && !presentation.FlightUnavailable &&
                Vector3.Distance(landing,destination)<=OdinRavenFlight.MaxDistance)
            {
                if (presentation.TryFly(destination,Face(destination,player.transform.position),stonePerch,
                    ClearFlightSegment,()=>
                    {
                        if(!this || !previous || !previous.activeInHierarchy ||
                            (previous!=actor && previous!=perchedRaven)) return;
                        OdinRavenCall.Play(ravenCall);
                        callTimer=UnityEngine.Random.Range(5f,8f);
                        Trace("Raven flew to "+destination+"; "+OdinLocalVisual.DescribeBody(previous));
                    }))
                {
                    landing=destination;
                    OdinRavenCall.Play(ravenCall);
                    callTimer=UnityEngine.Random.Range(5f,8f);
                    return true;
                }
                // Failed geometry is retried using another landing; no teleport
                // for an ordinary hop when the animation itself is available.
                if (!presentation.FlightUnavailable) return false;
            }
            return TryTeleportGuide(player,destination,previous!=null,stonePerch);
        }

        private bool TryTeleportGuide(Player player, Vector3 destination, bool departing, bool stonePerch = false)
        {
            try { TeleportRaven(player, destination, departing, stonePerch); return true; }
            catch (Exception error)
            {
                // A failed optional visual cannot invalidate the selected circle.
                log.LogWarning("Private guiding raven unavailable: " + error.Message);
                ClearActor(); return false;
            }
        }

        private void TeleportRaven(Player player, Vector3 destination, bool departing, bool stonePerch)
        {
            var previous = actor;
            var next = OdinLocalVisual.Create(ravenPrefab, "PrivateGuidingRaven", destination,
                Face(destination, player.transform.position), stonePerch);
            if (!next) throw new InvalidOperationException("Private raven could not appear at destination.");
            if (departing && previous)
            {
                var priorPresentation=previous.GetComponent<OdinRavenPresentation>();
                if(!priorPresentation || priorPresentation.LandingReady)
                    OdinRavenTeleportFx.Play(ravenPrefab, landing, false, EffectsRoot());
                previous.SetActive(false);
                Destroy(previous);
            }
            actor = next;
            landing = destination;
            ravenCall=null;
            callTimer=UnityEngine.Random.Range(5f,8f);
            var presentation=next.GetComponent<OdinRavenPresentation>();
            void RevealArrival()
            {
                if(!this || !isActiveAndEnabled || !next || !next.activeInHierarchy
                    || (next!=actor && next!=perchedRaven)) return;
                OdinRavenTeleportFx.Play(ravenPrefab,destination,true,EffectsRoot());
                ravenCall=OdinRavenCall.Create(next);
                OdinRavenCall.Play(ravenCall);
                callTimer=UnityEngine.Random.Range(5f,8f);
                Trace("Raven teleported: "+OdinLocalVisual.DescribeBody(next));
            }
            if(presentation) presentation.WhenLanded(RevealArrival);
            else RevealArrival();
        }

        private bool TryRouteLanding(Player player,out Vector3 next)
        {
            next=default;
            var origin=player.transform.position;
            var bird=actor?landing:origin;
            // Evaluate candidate perches in order of actual forward progress;
            // distance and visibility alone used to produce lateral ping-pong.
            foreach(var candidate in OdinRavenGuideRoute.ForwardCandidates(origin,bird,circle))
            {
                if(!TryRouteGround(candidate,out var ground) ||
                    !OdinRavenGuideRoute.ForwardCandidate(origin,bird,ground,circle) ||
                    !WalkableRoute(origin,ground) || !CanGuideReach(ground)) continue;
                next=ground; return true;
            }
            return false;
        }

        private bool TryRecoveryLanding(Player player,out Vector3 next)
        {
            next=default;
            var origin=player.transform.position;
            var direction=circle-origin; direction.y=0f;
            if(direction.sqrMagnitude<.001f) direction=player.transform.forward;
            direction.y=0f; direction.Normalize();
            // The one return should make the guide easy to see and leave time
            // to approach it. It must not move again just because it is hidden.
            foreach(var step in new[] {12f,8f,6f})
                foreach(var angle in new[] {0f,25f,-25f,50f,-50f,80f,-80f})
                {
                    var candidate=origin+Quaternion.Euler(0,angle,0)*direction*step;
                    if(!TryRouteGround(candidate,out var ground) ||
                        !OdinCircleSelection.Advances(origin,ground,circle) ||
                        !WalkableRoute(origin,ground) ||
                        Physics.Linecast(origin+Vector3.up*1.5f,ground+Vector3.up*.65f,Obstacles,QueryTriggerInteraction.Ignore) ||
                        !CanGuideReach(ground)) continue;
                    next=ground; return true;
                }
            return false;
        }

        private static bool TryDryGround(Vector3 sample,float probe,out RaycastHit hit)
        {
            return Physics.Raycast(sample+Vector3.up*probe,Vector3.down,out hit,probe*2f,Ground,
                    QueryTriggerInteraction.Ignore)
                && hit.point.y>=Floating.GetLiquidLevel(hit.point,1)+.35f
                && ZNetScene.instance && ZNetScene.instance.IsAreaReady(hit.point);
        }

        private static bool TryRouteGround(Vector3 candidate,out Vector3 ground)
        {
            ground=default;
            // Long downhill/uphill hops previously failed the +/-2.5 m height
            // check even on a gentle slope. Probe farther, then check the grade
            // of the entire walking route instead of comparing endpoint heights.
            if(!TryDryGround(candidate,32f,out var hit) || hit.normal.y<.82f ||
                Physics.CheckCapsule(hit.point+Vector3.up*.45f,hit.point+Vector3.up*1.8f,
                    .35f,Obstacles,QueryTriggerInteraction.Ignore)) return false;
            ground=hit.point; return true;
        }

        private static bool WalkableRoute(Vector3 origin,Vector3 target)
        {
            if(!TryDryGround(origin,3f,out var start)) return false;
            var previous=start.point;
            int samples=Mathf.Max(1,Mathf.CeilToInt(OdinCircleSelection.Distance(previous,target)/4f));
            for(int i=1;i<=samples;i++)
            {
                var point=Vector3.Lerp(start.point,target,i/(float)samples);
                if(!TryDryGround(point,12f,out var hit) || hit.normal.y<.55f ||
                    !OdinRavenGuideRoute.WalkableGrade(previous,hit.point)) return false;
                previous=hit.point;
            }
            // The guide's own obstacle-safe arc is checked separately. Do not
            // reject an otherwise walkable slope just because a straight eye-ray
            // to its far endpoint intersects the terrain or a tree.
            return true;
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
                || Physics.CheckSphere(hit.point + Vector3.up, 5f, LayerMask.GetMask("piece"), QueryTriggerInteraction.Ignore))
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
                        { bestPerchDistance = distance; perch = top.point; }
                    }
                }
            }
            if (pillars.Count < 3) return false;
            ritualPillars.Clear(); ritualPillars.AddRange(pillars);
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

        private static bool TryLanding(Player player, Vector3 direction, float distance, out Vector3 position, Func<Vector3,bool> accept=null)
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
                if (accept!=null && !accept(hit.point)) continue;
                position = hit.point;
                return true;
            }
            return false;
        }

        private bool CanInteract(Player player)
        {
            if (ritual?.Running == true || owner != player || !Ready(player) || journey?.Phase != OdinAwakeningPhase.Odin
                || !actor || (!testPath && !awakening.NeedsOdinEncounter(player)) || (testPath && !TestAllowed()) || !GameCamera.instance) return false;
            var target = ceremonialCenter + Vector3.up * 1.1f;
            var camera = GameCamera.instance.transform;
            var delta = target - camera.position;
            return Vector3.Distance(player.transform.position, ceremonialCenter) <= TouchDistance
                && Vector3.Dot(camera.forward, delta.normalized) >= 0.85f
                && !Physics.Linecast(camera.position, target, Obstacles, QueryTriggerInteraction.Ignore);
        }

        internal static bool CapturesInteraction(Player player) => Current && Current.CanInteract(player);

        internal static bool TryInteract(Player player)
        {
            var current = Current;
            if (!current || !current.CanInteract(player)) return false;
            try { current.BeginRitual(player); }
            catch (Exception error)
            {
                current.log.LogWarning("Private Odin interaction presentation failed: " + error);
                current.CancelEncounter();
            }
            // Never route the same press to another ability if the private actor captured it.
            return true;
        }

        private void BeginRitual(Player player)
        {
            bool replay = testPath;
            if (ritual != null)
            {
                if (!ritual.Present) ritual.Arrive(player, actor, ceremonialCenter, ritualPillars);
                if (!ritual.Begin(() => CommitAwakening(player), ClearActor,
                    () => { pendingTutorial = true; tutorialReplay = replay; tutorialAt = Time.unscaledTime + OdinRitual.PreviewDuration; }))
                    log.LogInfo("[OdinRitual] Start rejected; no awakening granted.");
                return;
            }
            // Presentation may be unavailable, but the original safe grant remains.
            if (CommitAwakening(player))
            {
                ClearActor(); flashTime=.7f; EnsureOverlay();
                OdinNativeTutorial.Show(player, TranceKeyBinding.Display(config.UseAbility.Value), replay);
            }
        }
        private bool CommitAwakening(Player player)
        {
            // A normal legacy encounter and a fresh awakening both use the
            // same atomic transaction. A completed debug replay stays cosmetic.
            bool pending = awakening.NeedsOdinEncounter(player);
            if (!journey.TryTouchOdin(() => CompleteGrant(testPath, !pending,
                () => awakening.CompleteOdinAwakening(player)))) return false;
            bool replay = testPath;
            if (replay && !pending) awakening.GrantMissingClairvoyance(player);
            if (!testPath) SaveTime();
            testPath = false;
            return true;
        }

        internal static bool CompleteGrant(bool replay, bool completed, Func<bool> grant) =>
            completed ? replay : grant != null && grant();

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
        }
        private void ClearActor()
        {
            if (actor) { actor.SetActive(false); Destroy(actor); }
            if (perchedRaven) { perchedRaven.SetActive(false); Destroy(perchedRaven); }
            actor = perchedRaven = null; ravenCall = null; callTimer = 0f; guideRoute.Reset();
            if (teleportEffects) { teleportEffects.gameObject.SetActive(false); Destroy(teleportEffects.gameObject); teleportEffects = null; }
        }
        private void SaveTime()
        {
            if (!PlayerAuthority.IsLocalOwner(owner)) return;
            owner.m_customData[SorcerySaveKeys.AwakeningTime] = activeSeconds.ToString("R", CultureInfo.InvariantCulture);
            lastSaved = activeSeconds;
        }
        private void CancelEncounter()
        {
            ritual?.Cancel(); pendingTutorial = false;
            circles?.Cancel(); hasCircle = false;
            ClearActor(); journey?.Reset(); age = 0; retry = RetrySeconds;
        }
        private void ResetCharacter()
        {
            ritual?.Cancel(); pendingTutorial = false; ritualPillars.Clear();
            if (owner && !testPath && awakening.NeedsOdinEncounter(owner)) SaveTime();
            if (owner) OdinNativeTutorial.ClearPending();
            circles?.Cancel(); hasCircle = false; excluded.Clear(); exclusionUntil = 0;
            ClearActor();
            if (flash) flash.color = Color.clear;
            owner = null; world = 0; journey = null;
            activeSeconds = lastSaved = retry = age = flashTime = 0;
            testPath = false;
        }
        private void OnDisable() => ResetCharacter();
        private void OnDestroy()
        {
            ResetCharacter(); ritual?.Dispose(); ritual = null;
            if (overlay) Destroy(overlay);
            if (Current == this) Current = null;
        }
    }
}
