using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Progression;

internal static class OdinEncounterChecks
{
    private sealed class DirectLocation { public string m_prefabName = "StoneCircle"; }
    private sealed class LegacyLocation { public LegacyPrefab m_prefab = new LegacyPrefab(); }
    private sealed class LegacyPrefab { public string m_name = "StoneCircle"; }
    private sealed class PropertyLocation { public string m_prefabName => "StoneCircle"; }
    private sealed class MissingLocation { }
    private sealed class PendingTutorial
    {
        private readonly string m_key;
        internal PendingTutorial(string key) { m_key = key; }
    }

    internal static void Run(Action<bool, string> check)
    {
        var a = new OdinAwakeningJourney();
        var b = new OdinAwakeningJourney();
        check(!a.IsActive, "waiting for a circle does not suspend tutorials or music");
        a.TryBegin(); b.TryBegin();
        check(a.IsActive && b.IsActive, "guide phase activates local atmosphere");
        a.TryApproachRaven(); a.TryApproachRaven(); a.TryArriveAtCircle();
        var shortcut = new OdinAwakeningJourney();
        check(!shortcut.TryArriveAtCircle() && shortcut.TryBegin()
            && shortcut.TryArriveAtCircle() && shortcut.Approaches == 0
            && shortcut.Phase == OdinAwakeningPhase.Odin && !shortcut.TryArriveAtCircle(),
            "arrival at selected circle requires no raven hops and cannot repeat");
        check(a.Phase == OdinAwakeningPhase.Odin && b.Phase == OdinAwakeningPhase.Raven && b.Approaches == 0,
            "Odin encounter: local player journeys have independent state");
        var first = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        var second = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        check(a.TryTouchOdin(() => SorceryProgression.AwakenFromOdin(first))
            && first.FirstAwakeningCompleted && !second.FirstAwakeningCompleted
            && !b.TryTouchOdin(() => SorceryProgression.AwakenFromOdin(second)),
            "Odin encounter: one journey cannot grant another player's Mark");
        check(!a.IsActive && b.IsActive, "completed awakening releases suppression independently of other journeys");
        b.Reset();
        check(!b.IsActive, "canceling the route releases suppression");
        var origin = UnityEngine.Vector3.zero;
        var close = new UnityEngine.Vector3(50, 30, 0);
        var far = new UnityEngine.Vector3(120, 30, 0);
        check(OdinCircleSelection.Select(origin, new[] { far, close }, Array.Empty<UnityEngine.Vector3>(),
            _ => true, out var selected) && selected == close, "circle selection prefers nearest eligible location");
        check(OdinCircleSelection.Select(origin, new[] { close, far }, new[] { close },
            _ => true, out selected) && selected == far, "blocked circle is excluded from subsequent selection");
        check(!OdinCircleSelection.DryRoute(origin, far, 20, p => p.x > 45 && p.x < 75 ? 10 : 30),
            "circle selection rejects a sampled water crossing");
        check(OdinCircleSelection.Advances(origin, close, far) && !OdinCircleSelection.Advances(close, origin, far)
            && !OdinCircleSelection.Arrived(origin, close), "route stops progress toward the actual destination");
        check(OdinCircleSelection.ApproachStrength(50f) == 0f
            && OdinCircleSelection.ApproachStrength(36f) == 0f
            && OdinCircleSelection.ApproachStrength(24f) == .5f
            && OdinCircleSelection.ApproachStrength(12f) == 1f
            && OdinCircleSelection.ApproachStrength(3f) == 1f,
            "circle atmosphere begins before arrival, ramps smoothly and clamps at full strength");
        check(OdinRitual.RuneResource(0) == ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.ClairvoyanceRune
            && OdinRitual.RuneResource(1) == ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.ShiftRune
            && OdinRitual.RuneResource(2) == ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.TelekinesisRune
            && OdinRitual.RuneResource(3) == ReddeqsUtilitySorcery.Core.SorceryAssets.Textures.SorcerersMarkRune,
            "first three stones display existing ability runes and remaining stones use Berkano");
        check(OdinRitual.RuneReveal(0f,0)==0f && OdinRitual.RuneReveal(.5f,0)>OdinRitual.RuneReveal(.5f,2)
            && OdinRitual.RuneReveal(4f,11)==1f, "stone rune reveal is gradual and staggered");
        check(OdinRitual.ShakeStrength(0f)==0f && OdinRitual.ShakeStrength(2f)>0f
            && OdinRitual.ShakeStrength(3.6f)>OdinRitual.ShakeStrength(2f)
            && OdinRitual.ShakeStrength(4f)==0f, "camera shake builds during transfer and ends after grant");
        check(OdinRitual.AtmosphereReturnWeight(-1f)==1f && OdinRitual.AtmosphereReturnWeight(0f)==1f
            && OdinRitual.AtmosphereReturnWeight(OdinRitual.AtmosphereReturnDuration*.5f)==.5f
            && OdinRitual.AtmosphereReturnWeight(OdinRitual.AtmosphereReturnDuration)==0f
            && OdinRitual.AtmosphereReturnWeight(20f)==0f, "ritual atmosphere returns smoothly over its own six-and-a-half-second envelope");
        float remainingAtFinish=OdinRitual.AtmosphereReturnWeight(.12f);
        check(remainingAtFinish>.7f && remainingAtFinish<1f, "atmosphere survives ceremony completion after sound-driven departure");
        check(OdinRitual.FogDistance(1000f,38f,0f)==1000f
            && OdinRitual.FogDistance(1000f,38f,1f)==38f
            && OdinRitual.FogDistance(1000f,38f,.5f)<100f
            && OdinRitual.FogDistance(20f,38f,.5f)==20f, "fog fades by optical density without weakening native dense fog");
        check(OdinRitual.PreviewVisualWeight(10f)==1f && OdinRitual.PreviewVisualWeight(1.5f)==.5f
            && OdinRitual.PreviewVisualWeight(0f)==0f, "free sight preview has its own soft visual exit");
        check(OdinSpectralPresence.PhaseIntensity(false,0f)<OdinSpectralPresence.PhaseIntensity(true,2.5f)
            && OdinSpectralPresence.PhaseIntensity(true,2.5f)<OdinSpectralPresence.PhaseIntensity(true,4.8f),
            "Odin spectral instability increases through transfer and departure");
        check(OdinSpectralPresence.DepartureShadowCount==7
            && OdinSpectralPresence.ShadowSpread(.95f)>1f
            && OdinSpectralPresence.ShadowOpacity(.99f)>.2f
            && OdinSpectralPresence.ShadowOpacity(1f)==0f,
            "departure has seven spreading shadows visible until the final hard cut");
        check(OdinSpectralPresence.SlipAmplitude(.38f)>.15f
            && OdinSpectralPresence.SlipAmplitude(1f)>.3f,
            "spectral movement has pronounced displacement");
        float impact=OdinRitual.DepartureImpactTime(2.3f,1f);
        check(impact==OdinRitual.DepartureImpactOffset && impact<.5f
            && OdinRitual.DepartureProgress(0f,impact)==0f
            && OdinRitual.DepartureProgress(impact*.5f,impact)==.5f
            && OdinRitual.DepartureProgress(impact,impact)==1f
            && OdinRitual.DepartureProgress(2.3f,impact)==1f,
            "departure cuts on the internal impact cue, not the end of the reverb tail");
        check(OdinRitual.DepartureImpactTime(4.46f,1f)==impact
            && OdinRitual.DepartureImpactTime(2.3f,2f)==impact*.5f
            && OdinRitual.DepartureImpactTime(.2f,1f)==.2f,
            "impact cue is independent of tail length, respects pitch and clamps to short clips");
        check(OdinSpectralPresence.EchoEnvelope(0f)==1f
            && OdinSpectralPresence.EchoEnvelope(.1f)<1f
            && OdinSpectralPresence.EchoEnvelope(.5f)==0f, "spectral echoes fade rather than disappear abruptly");
        var boosted=OdinRitual.BoostCue(new[]{0f,.2f,-.2f,1f,-1f},1.35f);
        check(boosted.Length==5 && boosted[0]==0f && boosted[1]>.2f && boosted[2]==-boosted[1]
            && boosted[3]>.72f && boosted[3]<.96f && boosted[4]==-boosted[3],
            "foreground ritual cues gain level without hard clipping or changing sample count");
        check(OdinSpectralPresence.ValidPoseBounds(new UnityEngine.Vector3(1f,2f,1f),
                UnityEngine.Vector3.zero,new UnityEngine.Vector3(1f,2f,1f))
            && !OdinSpectralPresence.ValidPoseBounds(new UnityEngine.Vector3(100f,200f,100f),
                UnityEngine.Vector3.zero,new UnityEngine.Vector3(1f,2f,1f))
            && !OdinSpectralPresence.ValidPoseBounds(new UnityEngine.Vector3(1f,2f,1f),
                new UnityEngine.Vector3(15f,0f,0f),new UnityEngine.Vector3(1f,2f,1f)),
            "spectral proxy rejects giant or displaced baked geometry");
        var skinBounds=new UnityEngine.Bounds(new UnityEngine.Vector3(0f,1f,0f),
            new UnityEngine.Vector3(1f,2f,1f));
        check(OdinSpectralPresence.PoseScore(skinBounds,skinBounds,skinBounds.center)==0f
            && float.IsPositiveInfinity(OdinSpectralPresence.PoseScore(
                new UnityEngine.Bounds(skinBounds.center,new UnityEngine.Vector3(100f,200f,100f)),skinBounds,skinBounds.center)),
            "skinned proxy matrix selection accepts actor-sized poses and rejects giant geometry");
        check(OdinSpectralPresence.CompletePose(true,2,2,1,1)
            && !OdinSpectralPresence.CompletePose(true,2,1,1,0)
            && !OdinSpectralPresence.CompletePose(true,1,1,0,0),
            "spectral glitches never animate a staff without the skinned body");
        check(OdinAwakeningShockwave.FrontRadius(0f)==0f
            && OdinAwakeningShockwave.FrontRadius(.3f)>OdinAwakeningShockwave.FrontRadius(.15f)
            && OdinAwakeningShockwave.FrontRadius(.3f)-OdinAwakeningShockwave.FrontRadius(0f)
                >OdinAwakeningShockwave.FrontRadius(.9f)-OdinAwakeningShockwave.FrontRadius(.6f)
            && OdinAwakeningShockwave.FrontRadius(2f)==OdinAwakeningShockwave.MaxRadius,
            "awakening pressure front expands rapidly and decelerates at its outer limit");
        check(OdinAwakeningShockwave.Crossed(3f,2f,4f)
            && !OdinAwakeningShockwave.Crossed(3f,4f,5f)
            && !OdinAwakeningShockwave.Crossed(6f,2f,4f)
            && OdinAwakeningShockwave.Crossed(0f,0f,.5f),
            "mist receives the outward impulse only as the pressure front crosses it");
        check(OdinAwakeningShockwave.RefillWeight(.5f)==0f
            && OdinAwakeningShockwave.RefillWeight(1.8f)>0f
            && OdinAwakeningShockwave.RefillWeight(3.5f)==1f,
            "the cleared fog wake refills gradually rather than immediately");
        check(OdinAwakeningShockwave.MistImpulse(0f)==17f
            && OdinAwakeningShockwave.MistImpulse(1f)==6f
            && OdinAwakeningShockwave.DustCapacity==1200,
            "pressure wave has a strong bounded dust front and decaying fog impulse");
        check(OdinRitual.ImpactKick(OdinRitual.GrantAt-.1f)==0f
            && OdinRitual.ImpactKick(OdinRitual.GrantAt+.055f)>.5f
            && OdinRitual.ImpactKick(OdinRitual.GrantAt+.4f)==0f,
            "camera impact kick is brief and only follows the grant");
        check(OdinRavenPresentation.GroundCorrection(10f,10.2f)<-.18f
            && OdinRavenPresentation.GroundCorrection(10f,9.9f)>.1f
            && OdinRavenPresentation.GroundCorrection(10f,10f+OdinRavenPresentation.ContactClearance)==0f
            && OdinRavenPresentation.GroundCorrection(10f,13f)==0f,
            "private raven grounds its claws to terrain or perch without accepting a displaced pose");
        check(OdinRavenPresentation.ValidContactBounds(4.64f,3.01f,.4f,.2f)
            && !OdinRavenPresentation.ValidContactBounds(40f,30f,0f,.2f)
            && !OdinRavenPresentation.ValidContactBounds(1f,1f,10f,.2f),
            "raven contact accepts logged rig dimensions but rejects unrelated geometry");
        check(OdinRavenPresentation.IsFootBone("Bip01 L Toe0")
            && OdinRavenPresentation.IsFootBone("foot.R")
            && !OdinRavenPresentation.IsFootBone("wing_left"),
            "raven contact recognizes foot and toe bones without confusing wings");
        check(System.Math.Abs(OdinRavenPresentation.LandingRootY(10f,-.71f)-9.29f)<.001f
            && System.Math.Abs(OdinRavenPresentation.LandingRootY(10f,-.347f)-9.653f)<.001f
            && OdinRavenPresentation.LandingRootY(10f,-4f)==8.5f
            && OdinRavenPresentation.FallbackLandingOffset(false)<OdinRavenPresentation.FallbackLandingOffset(true),
            "raven landing uses an absolute bounded corrected root and different calibrated fallback offsets");
        int grants = 0;
        bool Grant() { grants++; return true; }
        check(OdinAwakeningEncounter.CompleteGrant(true, true, Grant) && grants == 0,
            "completed test replay never calls the permanent grant");
        check(!OdinAwakeningEncounter.CompleteGrant(false, true, Grant) && grants == 0,
            "normal encounter cannot repeat completed Odin grant");
        check(OdinAwakeningEncounter.CompleteGrant(true, false, Grant) && grants == 1,
            "fresh character test uses the real grant");
        check(OdinCircleNetwork.AllowsQuery(true, false, true, true)
            && !OdinCircleNetwork.AllowsQuery(true, false, false, true)
            && !OdinCircleNetwork.AllowsQuery(false, true, true, false)
            && OdinCircleNetwork.AllowsQuery(false, false, false, false)
            && OdinCircleNetwork.AllowsQuery(true, true, false, false),
            "circle queries admit pending legacy encounters without debug permissions; completed replays still require authorization");
        var legacy = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(legacy);
        SorceryProgression.Learn(legacy, ReddeqsUtilitySorcery.Core.AbilityIds.Shift);
        SorceryProgression.Assign(legacy, 1, ReddeqsUtilitySorcery.Core.AbilityIds.Shift);
        legacy.capacityUpgrades = 3; legacy.regenUpgrades = 2; legacy.fragments = 19;
        legacy.MarkVisible = false;
        // Exact old serialized shape: the encounter receipt did not exist.
        string old = SorceryDataCodec.Serialize(legacy).Replace("\"OdinEncounterCompleted\":false,", "")
            .Replace(",\"OdinEncounterCompleted\":false", "");
        legacy = SorceryDataCodec.Deserialize(old, out _);
        check(SorceryProgression.NeedsOdinEncounter(legacy) && SorceryProgression.HasPermanentMark(legacy)
            && SorceryProgression.AwakenFromOdin(legacy)
            && legacy.OdinEncounterCompleted && legacy.slots.Count == 1
            && legacy.slots[0].abilityId == ReddeqsUtilitySorcery.Core.AbilityIds.Shift
            && SorceryProgression.FindAbility(legacy, ReddeqsUtilitySorcery.Core.AbilityIds.Clairvoyance) != null
            && legacy.capacityUpgrades == 3 && legacy.regenUpgrades == 2 && legacy.fragments == 19 && legacy.MarkVisible == false,
            "legacy Mark receives the Odin gift once without changing occupied slots, upgrades or preferences");
        legacy = SorceryDataCodec.Copy(legacy);
        check(!SorceryProgression.NeedsOdinEncounter(legacy) && !SorceryProgression.AwakenFromOdin(legacy)
            && legacy.OdinEncounterCompleted,
            "Odin encounter receipt survives serialization and prevents duplicate grants");
        var alreadyKnows = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.FirstAwakening(alreadyKnows);
        SorceryProgression.GrantClairvoyance(alreadyKnows);
        check(SorceryProgression.AwakenFromOdin(alreadyKnows) && alreadyKnows.OdinEncounterCompleted
            && alreadyKnows.learnedAbilities.Count == 1 && alreadyKnows.slots.Count == 1,
            "legacy character with Clairvoyance still completes the encounter without a duplicate ability");
        check(SorceryProgression.ResetAwakening(legacy) && SorceryProgression.NeedsOdinEncounter(legacy),
            "explicit progression reset clears encounter receipt too");
        using var module = ModuleDefinition.ReadModule(typeof(OdinAwakeningJourney).Assembly.Location);
        var networkCalls = module.GetTypes().Where(t => t.FullName.Contains("OdinCircleNetwork"))
            .SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!networkCalls.Any(m => m.Name == "get_Name" && m.DeclaringType.FullName.Contains("SoftReference")),
            "circle lookup does not depend on the missing SoftReference.Name getter");
        var networkFields = module.GetTypes().Where(t => t.FullName.Contains("OdinCircleNetwork"))
            .SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<FieldReference>();
        check(!networkFields.Any(f => f.Name == "m_locationsByHash"),
            "circle lookup does not depend on unavailable hash registry");
        check(OdinLocationIdentity.IsStoneCircle(OdinLocationIdentity.Name(new DirectLocation()))
            && OdinLocationIdentity.IsStoneCircle(OdinLocationIdentity.Name(new PropertyLocation()))
            && OdinLocationIdentity.IsStoneCircle(OdinLocationIdentity.Name(new LegacyLocation()))
            && OdinLocationIdentity.Name(new MissingLocation()) == null
            && !OdinLocationIdentity.IsStoneCircle("StoneCircle2"),
            "location identity handles runtime metadata layouts without loading prefabs");
        var types = module.GetTypes().Where(t => t.Name == "OdinLocalVisual" || t.Name == "OdinAwakeningEncounter" || t.Name == "OdinRavenCall" || t.Name == "OdinRavenPresentation" || t.Name == "OdinRavenTeleportFx").ToArray();
        var calls = types.SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m => m.Name == "InvokeRoutedRPC" || m.Name == "InvokeRPC"
            || m.DeclaringType.Name == "ZNetView" || m.DeclaringType.Name == "ZDO" || m.DeclaringType.Name == "ZRoutedRpc"),
            "Odin encounter: no network instantiation, ZDO manipulation or RPC in visual/controller code");
        check(!calls.Any(m => m.Name == "SampleAnimation"),
            "private NPCs never directly sample non-legacy animation clips");
        check(!calls.Any(m => m.DeclaringType.Name == "AnimationClipPlayable" || m.DeclaringType.Name == "PlayableGraph"
            || m.Name == "SetFlying" || m.Name == "Lerp" && m.DeclaringType.Name == "Vector3"),
            "guide teleport no longer uses flight interpolation or animation graphs");
        check(calls.Any(m => m.Name == "TeleportRaven") && calls.Any(m => m.Name == "Play" && m.DeclaringType.Name == "OdinRavenTeleportFx")
            && !calls.Any(m => m.DeclaringType.Name == "EffectList" && m.Name == "Create"),
            "guide hops use private native teleport effects rather than networked EffectList.Create");
        check(calls.Any(m => m.Name == "Instantiate") && calls.Any(m => m.Name == "DestroyImmediate"),
            "private NPCs are cloned and stripped before activation");
        check(OdinLocalVisual.IsPresentation(typeof(UnityEngine.Animator))
            && OdinLocalVisual.IsPresentation(typeof(UnityEngine.AudioSource))
            && OdinLocalVisual.IsPresentation(typeof(UnityEngine.ParticleSystem))
            && !OdinLocalVisual.IsPresentation(typeof(Raven))
            && !OdinLocalVisual.IsPresentation(typeof(Odin))
            && !OdinLocalVisual.IsPresentation(typeof(ZNetView))
            && !OdinLocalVisual.IsPresentation(typeof(ZSyncTransform))
            && !OdinLocalVisual.IsPresentation(typeof(UnityEngine.BoxCollider)),
            "private clones allow native presentation but no gameplay/network/collision components");
        check(calls.Any(m => m.Name == "RevealBody") && calls.Any(m => m.Name == "RevealPath")
            && calls.Any(m => m.Name == "set_forceRenderingOff"),
            "private clone restores nested native body visibility before activation");
        check(calls.Any(m => m.Name == "Play" && m.DeclaringType.Name == "AudioSource")
            && calls.Any(m => m.Name == "set_spatialBlend"),
            "guide call plays from private spatial AudioSource without spawning SFX prefab");
        var presentation = types.Single(t => t.Name == "OdinRavenPresentation");
        // Roslyn emits the FirstOrDefault predicate containing the native
        // trigger name in a compiler-generated nested type (<>c).
        var presentationMethods = module.GetTypes().Where(t => t == presentation
                || t.FullName.StartsWith(presentation.FullName + "/", StringComparison.Ordinal))
            .SelectMany(t => t.Methods).Where(m => m.HasBody).ToArray();
        var update = presentation.Methods.Single(m => m.Name == "Update");
        var lateUpdate = presentation.Methods.Single(m => m.Name == "LateUpdate");
        bool PresentationCalls(MethodDefinition method, string type, string name) =>
            method.Body.Instructions.Any(i => i.Operand is MethodReference call
                && call.DeclaringType.Name == type && call.Name == name);
        check(presentationMethods.SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is string value && value == "teleportin")
            && PresentationCalls(update, "Animator", "SetTrigger"),
            "private raven activates native appearance trigger including compiled predicates");
        check(PresentationCalls(lateUpdate, "GameObject", "SetActive")
            && PresentationCalls(lateUpdate, "Renderer", "set_enabled")
            && PresentationCalls(lateUpdate, "Renderer", "set_forceRenderingOff")
            && PresentationCalls(lateUpdate, "OdinRavenPresentation", "UpdateGroundContact"),
            "private raven repairs body visibility after animation and preserves landing reveal gate");
        check(calls.Any(m => m.Name == "CaptureAnchor") && calls.Any(m => m.Name == "KeepBodyAtActor")
            && calls.Any(m => m.Name == "RestoreRig"),
            "private raven captures placed rig and corrects post-animation displacement with stationary fallback");
        var interaction = module.GetTypes().Single(t => t.Name == "OdinNativeInteraction");
        var tutorial = module.GetTypes().Single(t => t.Name == "OdinNativeTutorial");
        var interactionCalls = interaction.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var tutorialCalls = tutorial.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(interactionCalls.Any(m => m.Name == "CapturesInteraction")
            && interaction.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                .Any(i => i.Operand is string value && value.Contains("$KEY_Use")),
            "Odin touch uses native HUD and same input targeting with localized Use key");
        check(tutorialCalls.Any(m => m.DeclaringType.Name == "Tutorial" && m.Name == "ShowText")
            && calls.Any(m => m.DeclaringType.Name == "OdinNativeTutorial" && m.Name == "Show"),
            "awakening submits native Hugin tutorial rather than custom subtitle");
        var tutorialFields = tutorial.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<FieldReference>();
        check(!tutorialFields.Any(f => f.Name == "m_shownTutorials" || f.Name == "m_tempTexts"),
            "native tutorial does not directly reference unavailable Valheim fields");
        var pending = new System.Collections.ArrayList
        {
            new PendingTutorial("unrelated"), new PendingTutorial(OdinNativeTutorial.Key),
            null, new PendingTutorial(OdinNativeTutorial.Key)
        };
        var unrelated = pending[0];
        OdinNativeTutorial.RemoveMatchingPending(pending);
        check(pending.Count == 2 && ReferenceEquals(pending[0], unrelated) && pending[1] == null,
            "tutorial replay cleanup removes only this mod's pending entries");
        var suspension = module.GetTypes().Single(t => t.Name == "OdinTutorialSuspension");
        var suspensionCalls = suspension.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(suspensionCalls.Any(m => m.Name == "get_IsEncounterActive")
            && calls.Any(m => m.Name == "DismissExisting")
            && !suspensionCalls.Any(m => m.Name == "Clear" || m.Name == "RemoveAll"),
            "ordinary tutorial spawns are suspended only during local encounter without clearing pending entries");
        check(!calls.Any(m => m.Name == "SetHint" || m.Name == "ClearHint"
            || m.DeclaringType.Name == "TranceWidgets" && m.Name == "Text"),
            "awakening guide has no custom text overlay; only the completion flash remains");
        var components = calls.OfType<GenericInstanceMethod>().Where(m => m.Name == "AddComponent")
            .SelectMany(m => m.GenericArguments).Select(t => t.Name).Distinct().ToArray();
        check(components.All(n => new[] { "Light", "AudioSource", "OdinRavenPresentation" }.Contains(n))
            && components.Contains("Light"),
            "Odin encounter: generated visual and overlay components are allowlisted");
    }
}
