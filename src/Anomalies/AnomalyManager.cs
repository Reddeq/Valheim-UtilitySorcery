using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Equipment;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Anomalies
{
    internal sealed class AnomalyManager : MonoBehaviour
    {
        internal static AnomalyManager Current { get; private set; }
        private AnomalyNetwork network;
        private SorceryPersistence persistence;
        private AbilityRegistry abilities;
        private ManualLogSource log;
        private Player owner;
        private long world;
        private string ticket;
        private Vector3 position;
        private bool confirmed, announced, claiming;
        private float nextSample, nextClaim, claimUntil, spawnDeadline, suppressTravelUntil, flashAt;
        private int learned;
        private AnomalyDetectorMode detectorMode;
        private float pulsePhase;
        private AudioSource detectorSound;
        private TuningValue<float> detectorVolume;
        private bool dirty = true;
        private SorceryParticles particles;
        private HiddenAnomaly visual;
        private AnomalyRiftVisual spatialVisual;
        private AnomalyCollapse collapse;
        private float spatialScale=1f;
        private AnomalyKind kind;
        private readonly SpatialAnomalyLink link=new SpatialAnomalyLink();
        private readonly SpatialSyncQueue spatialSync=new SpatialSyncQueue();
        // Keep the claim identity separate from presentation so a late receipt
        // is not discarded when its rift expires, moves away or is hidden.
        private string pendingReward;
        private long pendingCharacter,pendingWorld;
        private float pendingUntil;
        private Vector3 pendingPoint;
        private bool pendingSpatial;
        private float pendingFracturePressure;
        private AnomalyAbsorption absorption;
        private SorceryAudioRegistry audio;
        private AudioSource sound,glass;
        private int fractureStage;
        private TuningValue<float> soundVolume;
        private static readonly int Ground = LayerMask.GetMask("terrain");
        private static readonly int Obstacles = LayerMask.GetMask("terrain", "static_solid", "piece", "Default");

        internal void Initialize(AnomalyNetwork transport, SorceryPersistence state, AbilityRegistry registry, ConfigFile config, ManualLogSource logger)
        {
            network = transport; persistence = state; abilities = registry; log = logger; Current = this;
            network.Spawned += OnSpawn; network.Cleared += OnClear; network.Rewarded += OnReward; network.SpatialAcknowledged += OnSpatialAck;
            persistence.Changed += Changed;
            soundVolume = ConfigBindings.ScaledVolume(config, .6f);
            detectorVolume = ConfigBindings.ScaledVolume(config, .45f);
            particles = new SorceryParticles(log);
            visual = new HiddenAnomaly(transform, log);
            spatialVisual=new AnomalyRiftVisual(transform,log,true);
            absorption = new AnomalyAbsorption(transform, log, visual.Rift);
            collapse = new AnomalyCollapse(transform,particles,log);
            audio = new SorceryAudioRegistry(log);
            audio.RegisterGenerated("anomaly_discovered", Tone(false), 24000);
            audio.RegisterGenerated("anomaly_detector", AnomalyDetector.Ping(), 24000);
            audio.Register("anomaly_glass","ReddeqsUtilitySorcery.Assets.anomaly_glass.wav");
            glass=gameObject.AddComponent<AudioSource>();glass.playOnAwake=false;glass.loop=false;
            glass.clip=audio.Resolve("anomaly_glass");AnomalyDryAudio.Configure(glass);
            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false; sound.spatialBlend = 0; sound.loop = false;
            sound.bypassReverbZones = true; sound.dopplerLevel = 0;
            detectorSound = gameObject.AddComponent<AudioSource>();
            detectorSound.playOnAwake = false; detectorSound.spatialBlend = 0; detectorSound.loop = false;
            detectorSound.bypassReverbZones = true; detectorSound.dopplerLevel = 0;
            detectorSound.clip = audio.Resolve("anomaly_detector");
        }

        // Original synthetic two-part resonant chime; no external audio asset.
        private static float[] Tone(bool reward)
        {
            const int rate = 24000;
            var samples = new float[rate * 2];
            for (int i = 0; i < samples.Length; i++)
            {
                double t = i / (double)rate, envelope = Math.Min(1, t / .055) * Math.Exp(-2.7 * t);
                double fundamental = reward ? 196 : 110;
                samples[i] = (float)(envelope * (.43 * Math.Sin(2 * Math.PI * fundamental * t)
                    + .23 * Math.Sin(2 * Math.PI * fundamental * 2.01 * t)
                    + .16 * Math.Sin(2 * Math.PI * fundamental * 4.07 * t) * Math.Exp(-2 * t)));
            }
            return samples;
        }
        private void Play(string id)
        {
            if (!sound) return;
            var clip = audio.Resolve(id);
            if (!clip || soundVolume.Value <= 0f) return;
            sound.outputAudioMixerGroup = AudioMan.instance ? AudioMan.instance.m_guiMixer : null;
            sound.PlayOneShot(clip, soundVolume.Value);
        }
        private void Changed(Player player) { if (player == owner) dirty = true; }
        private static bool Valid(Player player) => PlayerAuthority.IsWorldReady && PlayerAuthority.IsLocalOwner(player)
            && ZNet.instance && !player.IsDead();
        internal static void NoteDisplacement(Player player)
        {
            if (Current && player == Player.m_localPlayer)
                Current.suppressTravelUntil = Time.realtimeSinceStartup + 2.2f;
        }
        // Called only after the actual synchronous Shift has committed.
        // Ordinary movement is represented by player position + fixed offset;
        // subtracting the exact Shift displacement keeps the rift in place.
        internal static void NoteShift(Player player,Vector3 origin,Vector3 destination)
        {
            NoteDisplacement(player);
            var c=Current;
            if(!c || player!=c.owner || !c.confirmed || c.ticket==null || c.kind!=AnomalyKind.Spatial || !c.link.Bound)return;
            try
            {
                float now=Time.realtimeSinceStartup;
                if(c.link.TryShift(origin,destination,c.link.Shifts+1,SpatialAnomalyLink.GameplayNow))
                {
                    c.position=c.link.Position(destination);
                    c.spatialSync.Enqueue(c.link.Shifts,origin,destination,now);
                }
            }
            catch(Exception e){c.log.LogWarning("[AnomalySpatial] Shift observation failed: "+e.Message);}
        }
        private void TryBindSpatial(Player player,Vector3 origin,float now)
        {
            if(!link.TryBind(position,origin,SpatialAnomalyLink.GameplayNow))return;
            flashAt=now;
            if(AnomalyDetector.Audio(detectorMode))Play("anomaly_discovered");
            spatialSync.Begin(origin,now);
            log.LogInfo("[AnomalySpatial] Linked for 60 seconds.");
        }
        private void OnSpatialAck(string id,int ordinal)
        {
            if(ticket==id && kind==AnomalyKind.Spatial)
                spatialSync.Acknowledge(ordinal,Time.realtimeSinceStartup);
        }
        private void FlushSpatial(Player player,float now)
        {
            if(spatialSync.TryNext(now,out var report))
            {
                if(report.Ordinal==0)network.RequestBind(player,ticket,report.Origin);
                else network.RequestSpatialShift(player,ticket,report.Ordinal,report.Origin,report.Destination);
            }
        }
        private void ClearPendingReward()
        {pendingReward=null;pendingUntil=0f;pendingFracturePressure=0f;}
        internal bool DebugCommand(Player player, string action)
        {
            if (!Valid(player) || owner != player || network == null) return false;
            int known = AnomalyRegistry.Learned(persistence.Snapshot(player));
            bool eligible = persistence.IsAwakened(player) && !OdinAwakeningEncounter.IsEncounterActive
                && !player.IsTeleporting() && !player.InCutscene();
            return network.RequestDebug(player, action, known, eligible);
        }

        internal void ResetProgression(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || owner != player) return;
            Reset();ClearPendingReward();
            collapse?.Cancel();absorption?.Cancel();
            PublishSight(player, false);
            learned = 0; dirty = true; nextSample = 0f;
            // Uses the same server-authorized debug path, even after awakening is revoked.
            if (network != null && network.Ready) network.RequestDebug(player, "clear", 0, false);
        }

        private void PublishSight(Player player, bool sight)
        {
            if (!PlayerAuthority.IsLocalOwner(player)) return;
            var zdo = player.GetComponent<ZNetView>().GetZDO();
            if (zdo.GetBool(SorceryZdoKeys.Anomaly.ClairvoyanceActive, false) != sight)
                zdo.Set(SorceryZdoKeys.Anomaly.ClairvoyanceActive, sight);
        }
        private void Update()
        {
            if (network == null) return;
            var player = Player.m_localPlayer;
            if (!Valid(player))
            { if (owner) PublishSight(owner, false); Reset(); collapse?.Cancel(); absorption?.Cancel(); owner = null; dirty = true; return; }
            if (owner != player || world != ZNet.instance.GetWorldUID())
            { Reset(); collapse?.Cancel(); absorption?.Cancel(); owner = player; world = ZNet.instance.GetWorldUID(); dirty = true; nextSample = 0; }
            absorption?.Tick(player);
            if(player.IsTeleporting() || player.InCutscene() || OdinAwakeningEncounter.IsEncounterActive) collapse?.Cancel();
            else collapse?.Tick(player.transform.position);
            if (dirty)
            {
                var snapshot = persistence.Snapshot(player);
                learned = AnomalyRegistry.Learned(snapshot);
                detectorMode = AnomalyDetector.Mode(snapshot?.anomalyDetectorMode ?? 0);
                if (!AnomalyDetector.Audio(detectorMode) && detectorSound) detectorSound.Stop();
                dirty = false;
            }
            bool eligible = persistence.IsAwakened(player) && AnomalyRegistry.SupportsAny(learned)
                && !OdinAwakeningEncounter.IsEncounterActive;
            bool sight = eligible && (learned & AnomalyRegistry.Clairvoyance)!=0
                && !player.IsTeleporting() && ClairvoyanceSession.IsActive(player);
            PublishSight(player, sight);
            float now = Time.realtimeSinceStartup;
            if(pendingReward!=null && (pendingCharacter!=player.GetPlayerID() || pendingWorld!=world || now>=pendingUntil))
                ClearPendingReward();
            if (player.IsTeleporting()) suppressTravelUntil = now + 2.2f;
            if (network.Ready && now >= nextSample)
            {
                nextSample = now + 1f;
                network.Heartbeat(player, learned, now >= suppressTravelUntil && !player.IsTeleporting()
                    && !player.InCutscene() && Input.SorceryInput.AllowsGameplayInput
                    && absorption?.Running != true && pendingReward==null, sight, eligible, ticket ?? pendingReward ?? "", confirmed);
            }
            if (ticket == null) return;
            if(kind==AnomalyKind.Spatial && spatialSync.Expired(now))
            {
                log.LogWarning("[AnomalySpatial] Server did not confirm the bond/Shift; dispersing instead of leaving an unusable rift.");
                Reject();return;
            }
            if (!eligible || !AnomalyRegistry.Supports(kind,learned)
                || (kind==AnomalyKind.Spatial && (player.IsTeleporting() || player.InCutscene() || link.Expired(SpatialAnomalyLink.GameplayNow)))
                || (!link.Bound && OdinCircleSelection.Distance(player.transform.position, position) > 200f))
            {
                if(kind==AnomalyKind.Spatial && link.Expired(SpatialAnomalyLink.GameplayNow) && eligible && AnomalyRegistry.Supports(kind,learned)
                    && !player.IsTeleporting() && !player.InCutscene())
                {
                    if(pendingReward!=ticket) BeginCollapse(player);
                    log.LogInfo("[AnomalySpatial] Dispersed after 60 seconds.");
                }
                Reject(); return;
            }
            if (!confirmed)
            {
                if (ZNetScene.instance && ZNetScene.instance.IsAreaReady(position))
                {
                    if (!CheckSite(position)) { log.LogDebug("Anomaly site failed loaded terrain/clearance probe: " + position); Reject(true); return; }
                    confirmed = true;
                }
                else if (now >= spawnDeadline) { log.LogDebug("Anomaly site not loaded: " + position); Reject(true); return; }
            }
            if (confirmed && !announced)
            {
                announced = true; flashAt = now;
                if (AnomalyDetector.Audio(detectorMode)) Play("anomaly_discovered");
                pulsePhase = 0f;
                log.LogInfo("Private "+kind+" anomaly spawned at " + position);
            }
            if(kind==AnomalyKind.Spatial)
            {
                fractureStage=0;visual.Hide();
                if(confirmed)
                {
                    if(!link.Bound && !claiming)TryBindSpatial(player,player.transform.position,now);
                    if(link.Bound)position=link.Position(player.transform.position);
                    if(network.Ready)FlushSpatial(player,now);
                }
                if(confirmed && absorption?.Running!=true)
                {
                    float remaining=link.Remaining(SpatialAnomalyLink.GameplayNow);
                    float instability=link.Bound ? .22f+.78f*Mathf.Clamp01((10f-remaining)/10f) : .08f;
                    spatialScale=link.Bound?AnomalyCollapse.PulseScale(remaining)
                        : 1f+.04f*Mathf.Sin(Time.unscaledTime*2f*Mathf.PI*.25f);
                    spatialVisual.Tick(position,Vector3.Distance(player.transform.position,position),
                        instability,0f,spatialScale);
                }
                else spatialVisual.Hide();
            }
            else
            {
                spatialVisual.Hide();
                if(confirmed && !player.IsTeleporting() && !player.InCutscene() && absorption?.Running!=true)TickFractures(player);
                if(absorption?.Running!=true)visual.Tick(position, confirmed && sight,
                    Vector3.Distance(player.transform.position, position));
            }
            // Both types use one distance-driven phase and the same user
            // preferences. Spatial movement has already updated its position.
            TickDetector(player);
            if (claiming)
            {
                if (now >= claimUntil) claiming = false;
                else if (now >= nextClaim && CanReach(player) && (kind==AnomalyKind.Spatial || sight))
                { nextClaim = now + 1f; network.RequestClaim(player, ticket); }
            }
        }
        private void TickFractures(Player player)
        {
            int old=fractureStage;
            fractureStage=HiddenFractures.Stage(old,Vector3.Distance(player.transform.position+Vector3.up,position));
            if(fractureStage<=old || !glass || !glass.clip || soundVolume.Value<=0f)return;
            // Each newly opened cut plays a crisp crack. A large movement
            // creates a single stronger composite cue rather than six at once.
            glass.pitch=1.08f-.055f*fractureStage;
            AnomalyDryAudio.Play(glass,AnomalyDryAudio.CueVolume(soundVolume.Value,
                .46f+.075f*fractureStage+.06f*(fractureStage-old-1),AnomalyDryAudio.UserGain()),log);
        }
        private void LateUpdate()
        {
            absorption?.LateTick(owner);
        }
        internal static float ScreenPressure(Player player,float radius,out bool spatial,out bool hardCut,out bool ceremony)
        {
            spatial=ceremony=false;hardCut=false;
            var c=Current;
            if(!c || player!=c.owner || !Valid(player) || player.IsTeleporting()
                || player.InCutscene() || OdinAwakeningEncounter.IsEncounterActive)
            {hardCut=true;return 0f;}
            if(c.absorption?.Running==true)
            {
                spatial=c.absorption.Spatial;hardCut=c.absorption.PressureEnded;
                ceremony=!hardCut;
                return c.absorption.ScreenPressure;
            }
            if(!c.confirmed || c.ticket==null)return 0f;
            spatial=c.kind==AnomalyKind.Spatial;
            if(!spatial)return HiddenFractures.Pressure(c.fractureStage);
            if(spatial && c.link.Expired(SpatialAnomalyLink.GameplayNow))return 0f;
            var center=spatial && c.link.Bound?c.link.Position(player.transform.position):c.position;
            return AnomalyAudioMix.Proximity(Vector3.Distance(player.transform.position+Vector3.up,center),radius);
        }

        internal static float AudioProximity(Player player,float radius,out AnomalyAudioPhase phase,out float riserProgress,out bool glassOnly)
        {
            phase=AnomalyAudioPhase.Approach;riserProgress=0f;glassOnly=false;
            var c=Current;
            if(!c || player!=c.owner || !Valid(player) || player.IsTeleporting()
                || player.InCutscene() || OdinAwakeningEncounter.IsEncounterActive)return 0f;
            // Hold the actually applied ducking during the claim and ritual.
            // Only the hum changes during the riser; release at the same
            // departure impact as the visual pressure and spectral copies.
            if(c.absorption?.Running==true)
            {
                glassOnly=!c.absorption.Spatial;
                phase=c.absorption.PressureEnded?AnomalyAudioPhase.Departed:AnomalyAudioPhase.Absorbing;
                riserProgress=c.absorption.RiserProgress;
                return 0f;
            }
            glassOnly=c.ticket!=null && c.kind==AnomalyKind.Hidden;
            if(c.claiming){phase=AnomalyAudioPhase.Pending;return 0f;}
            if(!c.confirmed || c.ticket==null || (c.kind==AnomalyKind.Spatial
                && c.link.Expired(SpatialAnomalyLink.GameplayNow)))return 0f;
            var center=c.kind==AnomalyKind.Spatial && c.link.Bound
                ?c.link.Position(player.transform.position):c.position;
            return AnomalyAudioMix.Proximity(Vector3.Distance(player.transform.position+Vector3.up,center),radius);
        }

        private float DetectorDistance(Player player) =>
            Vector3.Distance(player.transform.position,
                kind==AnomalyKind.Spatial && link.Bound ? link.Position(player.transform.position) : position);

        private bool DetectorActive(Player player,float distance) =>
            AnomalyDetector.Active(detectorMode,distance,announced && ticket!=null,
                claiming || absorption?.Running==true || player.IsTeleporting() || player.InCutscene()
                || (kind==AnomalyKind.Spatial && link.Expired(SpatialAnomalyLink.GameplayNow)));

        private void TickDetector(Player player)
        {
            float distance = DetectorDistance(player);
            if (!DetectorActive(player,distance))
            {
                pulsePhase = 0f;
                if (detectorSound && detectorSound.isPlaying) detectorSound.Stop();
                return;
            }
            // Integrate phase rather than multiply absolute time by variable frequency.
            pulsePhase += Time.unscaledDeltaTime / AnomalyDetector.Interval(distance);
            if (pulsePhase < 1f) return;
            pulsePhase %= 1f;
            if (!AnomalyDetector.Audio(detectorMode) || !detectorSound || !detectorSound.clip || detectorVolume.Value <= 0f) return;
            detectorSound.outputAudioMixerGroup = AudioMan.instance ? AudioMan.instance.m_guiMixer : null;
            detectorSound.volume = detectorVolume.Value;
            detectorSound.Play();
        }
        private static bool CheckSite(Vector3 point)
        {
            if (!Physics.Raycast(point + Vector3.up * 4f, Vector3.down, out var hit, 9f, Ground, QueryTriggerInteraction.Ignore)
                || hit.normal.y < .72f || Mathf.Abs(hit.point.y + 1.15f - point.y) > 1f
                || hit.point.y < Floating.GetLiquidLevel(hit.point, 1) + .35f) return false;
            return !Physics.CheckSphere(point, .48f, Obstacles, QueryTriggerInteraction.Ignore);
        }
        private void OnSpawn(string id, Vector3 point, AnomalyKind anomalyKind)
        {
            if (!Valid(owner) || ticket != null) return;
            ticket = id; position = point; kind=anomalyKind;link.Reset();spawnDeadline = Time.realtimeSinceStartup + 12f;
            confirmed = announced = claiming = false;
        }
        private void BeginCollapse(Player player)
        {
            if(!confirmed || !link.Bound || !Valid(player) || player.IsTeleporting() || player.InCutscene()
                || OdinAwakeningEncounter.IsEncounterActive) return;
            collapse?.Begin(link.Position(player.transform.position),spatialScale,soundVolume.Value);
            collapse?.Tick(player.transform.position);
        }
        private void OnClear(string id)
        {
            if (ticket == id)
            {
                // A server heartbeat may clear an expired ticket before Update reaches its local deadline.
                if(kind==AnomalyKind.Spatial && link.Expired(SpatialAnomalyLink.GameplayNow)) BeginCollapse(owner);
                Reset();
            }
            if (pendingReward == id) ClearPendingReward();
        }
        private void Reject(bool invalidSite = false)
        {
            var id = ticket;
            Reset();
            // A claim might already be accepted on the server. Keep its
            // independent pending ID and let the server resolve/expire it.
            if (id != null && id!=pendingReward && Valid(owner) && network.Ready) network.RejectSite(owner, id, invalidSite);
        }
        private void Reset()
        {
            visual?.Hide();spatialVisual?.Hide();link.Reset();spatialSync.Reset();fractureStage=0;if(glass)glass.Stop();
            pulsePhase = 0f;
            if (detectorSound) detectorSound.Stop();
            ticket = null; confirmed = announced = claiming = false; spatialScale=1f;
        }

        internal static float Resonance(Player player, float now)
        {
            var c = Current;
            if (!c || player != c.owner || !Valid(player)) return 1f;
            // Receiving energy lights the Mark independently of the detector preference.
            if (c.absorption?.Running == true) return c.absorption.MarkGlow;
            float distance=c.DetectorDistance(player);
            if (!AnomalyDetector.Visual(c.detectorMode) || !c.DetectorActive(player,distance)) return 1f;
            float proximity = 1f - Mathf.Clamp01(distance / AnomalyDetector.Radius);
            // Smooth pulse, independent of the selected rune/ability.
            float pulse = .5f + .5f * Mathf.Cos(c.pulsePhase * Mathf.PI * 2f);
            float flash = Mathf.Clamp01(1f - (Time.realtimeSinceStartup - c.flashAt) / .7f);
            return 1f + pulse * Mathf.Lerp(.4f, .9f, proximity) + 2.5f * flash * flash;
        }
        internal static bool CapturesInteraction(Player player) => Current && Current.CanInteract(player);
        private bool CanReach(Player player)
        {
            if (!Valid(player) || player != owner || !confirmed || ticket == null
                || !GameCamera.instance || player.IsTeleporting()) return false;
            if(kind==AnomalyKind.Spatial)
            {
                if(spatialSync.Pending || !link.CanCapture(SpatialAnomalyLink.GameplayNow,SpatialAnomalyLink.ClientReach))return false;
                position=link.Position(player.transform.position);
            }
            var camera = GameCamera.instance.transform;
            return Vector3.Distance(player.transform.position + Vector3.up, position) <= 3f
                && Vector3.Dot(camera.forward, (position - camera.position).normalized) >= .9f
                && !Physics.Linecast(camera.position, position, Obstacles, QueryTriggerInteraction.Ignore);
        }
        private bool CanInteract(Player player) => !claiming && (pendingReward==null || pendingReward==ticket) && absorption?.Running != true && CanReach(player) && Input.SorceryInput.AllowsGameplayInput
            && (kind==AnomalyKind.Spatial || ClairvoyanceSession.IsActive(player));
        internal static bool TryInteract(Player player)
        {
            var c = Current;
            if (!c || !c.CanInteract(player)) return false;
            float now=Time.realtimeSinceStartup;
            c.claiming = true; c.claimUntil = now + 6f;
            c.pendingReward=c.ticket;c.pendingCharacter=player.GetPlayerID();c.pendingWorld=c.world;
            c.pendingUntil=now+AnomalyNetwork.ReceiptLifetime+10f;
            c.pendingPoint=c.position;c.pendingSpatial=c.kind==AnomalyKind.Spatial;
            c.pendingFracturePressure=HiddenFractures.Pressure(c.fractureStage);
            c.nextClaim = now + 1f;
            if(c.kind==AnomalyKind.Hidden)c.PublishSight(player, true);
            c.network.RequestClaim(player, c.ticket);
            return true;
        }
        private void OnReward(string id, int seed)
        {
            if(!Valid(owner))return;
            var snapshot=persistence.Snapshot(owner);
            if(snapshot==null)return;
            // An acknowledgement may itself have been lost. Replay the ACK,
            // never the grant or presentation, for an already saved receipt.
            if(snapshot.lastAnomalyReceipt==id)
            {if(ticket==id)Reset();if(pendingReward==id)ClearPendingReward();network.AcknowledgeReward(owner,id);return;}
            if(pendingReward!=id || pendingCharacter!=owner.GetPlayerID() || pendingWorld!=world)return;
            var reward = default(AnomalyReward);
            bool granted = persistence.Update(owner, data => AnomalyRewardService.Apply(data, id, seed, out reward));
            if (granted)
            {
                var point = ticket==id?position:pendingPoint;bool spatial=pendingSpatial;
                float repairPressure=ticket==id?HiddenFractures.Pressure(fractureStage):pendingFracturePressure;
                if(ticket==id)Reset();
                ClearPendingReward();
                network.AcknowledgeReward(owner,id);
                // Reward is already persisted. The local ceremony is purely
                // cosmetic and cannot duplicate or roll back the receipt.
                string text;
                if (reward.Kind == AnomalyRewardKind.Knowledge)
                    text = SorceryLocalization.Format(SorceryLocalizationKeys.Messages.AnomalyKnowledge, reward.Amount);
                else
                {
                    var token = RewardName(abilities, reward);
                    text = SorceryLocalization.Format(SorceryLocalizationKeys.Messages.AnomalyDiscovery, SorceryLocalization.Translate(token));
                }
                absorption.Begin(owner, point, soundVolume.Value,spatial,text,repairPressure);
                log.LogInfo("Private anomaly resolved: " + reward.Kind + " " + reward.Ability + " " + reward.Modifier + " " + reward.Amount);
            }
            else { log.LogWarning("Anomaly reward could not be committed; awaiting server retry."); }
        }
        internal static string RewardName(AbilityRegistry registry, AnomalyReward reward)
        {
            if (registry != null && registry.TryGet(reward.Ability, out var ability))
            {
                if (reward.Kind == AnomalyRewardKind.Ability) return ability.Definition.NameToken;
                foreach (var parameter in ability.Definition.Parameters)
                    if (parameter.Id == reward.Modifier) return parameter.NameToken;
            }
            return reward.Kind == AnomalyRewardKind.Modifier ? reward.Modifier : reward.Ability;
        }
        private void OnDisable()
        {
            if (owner) PublishSight(owner, false);
            Reset(); collapse?.Cancel(); absorption?.Cancel(); owner = null;
        }
        private void OnDestroy()
        {
            if (network) { network.Spawned -= OnSpawn; network.Cleared -= OnClear; network.Rewarded -= OnReward; network.SpatialAcknowledged -= OnSpatialAck; }
            if (persistence != null) persistence.Changed -= Changed;
            OnDisable(); collapse?.Dispose(); absorption?.Dispose(); visual?.Dispose(); spatialVisual?.Dispose(); particles?.Dispose(); audio?.Dispose();
            if (sound) Destroy(sound);if(glass) Destroy(glass);
            if (detectorSound) Destroy(detectorSound);
            if (Current == this) Current = null;
        }
    }
}
