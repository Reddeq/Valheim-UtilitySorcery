using System;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Effects;

internal static class ClairvoyancePerceptionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(ClairvoyanceDepthDiagnostic.RequestDepth(UnityEngine.DepthTextureMode.None) == UnityEngine.DepthTextureMode.Depth
            && ClairvoyanceDepthDiagnostic.RequestDepth(UnityEngine.DepthTextureMode.MotionVectors)
                == (UnityEngine.DepthTextureMode.MotionVectors | UnityEngine.DepthTextureMode.Depth)
            && ClairvoyanceDepthDiagnostic.RequestDepth(UnityEngine.DepthTextureMode.Depth)
                == UnityEngine.DepthTextureMode.Depth,
            "depth diagnostic requests scene depth without removing other camera flags");
        var depthFriendly = ClairvoyanceDepthDiagnostic.FactionTint(false);
        var depthHostile = ClairvoyanceDepthDiagnostic.FactionTint(true);
        check(ClairvoyanceDepthDiagnostic.StyleRevision == 8
            && depthFriendly.g > depthFriendly.r && depthHostile.r > depthHostile.g
            && depthFriendly.a == 1f && depthHostile.a == 1f,
            "revision 8 bundle and unchanged faction palette");
        check(ClairvoyanceDepthDiagnostic.HiddenJitterPixels >= 4f && ClairvoyanceDepthDiagnostic.HiddenJitterPixels <= 6f
            && ClairvoyanceDepthDiagnostic.HiddenPulseAmount > .1f && ClairvoyanceDepthDiagnostic.HiddenPulseAmount <= .2f
            && ClairvoyanceDepthDiagnostic.HiddenTremorHz > .5f && ClairvoyanceDepthDiagnostic.HiddenTremorHz < 2f
            && ClairvoyanceDepthDiagnostic.HiddenBlurMix > .3f && ClairvoyanceDepthDiagnostic.HiddenBlurMix < .65f
            && ClairvoyanceDepthDiagnostic.HiddenOutlineBlurPixels >= 1f && ClairvoyanceDepthDiagnostic.HiddenOutlineBlurPixels <= 2.5f,
            "stage 2E uses visible bounded distortion and soft outline blur");
        var normalMotion = ClairvoyanceDepthDiagnostic.MotionStyle(false);
        var reducedMotion = ClairvoyanceDepthDiagnostic.MotionStyle(true);
        check(normalMotion.Jitter == ClairvoyanceDepthDiagnostic.HiddenJitterPixels
            && normalMotion.Pulse == ClairvoyanceDepthDiagnostic.HiddenPulseAmount
            && normalMotion.Tremor == ClairvoyanceDepthDiagnostic.HiddenTremorHz
            && reducedMotion.Jitter == 1.5f && reducedMotion.Pulse == .04f && reducedMotion.Tremor == .5f,
            "accessibility reduces hidden motion without changing the default style");
        check(ClairvoyancePerception.ShouldRenderDepth(1, 1920, 1080)
            && !ClairvoyancePerception.ShouldRenderDepth(0, 1920, 1080)
            && !ClairvoyancePerception.ShouldRenderDepth(1, 0, 1080)
            && !ClairvoyancePerception.ShouldRenderDepth(1, 1920, 0)
            && ClairvoyancePerception.CreatureFrustumPadding == 1f,
            "skip empty or zero-sized spectral passes with conservative frustum padding");
        check(ClairvoyanceDepthDiagnostic.HiddenStylePass == 1 && ClairvoyanceDepthDiagnostic.CompositePass == 2,
            "stage 2E resolves hidden artwork before the warped final composite");
        var outline = ClairvoyanceDepthDiagnostic.OutlineTint;
        check(outline == ClairvoyanceAbility.RuneTint
            && Math.Abs(outline.r - 1f) < .0001f
            && Math.Abs(outline.g - 210f/255f) < .0001f
            && Math.Abs(outline.b - 120f/255f) < .0001f,
            "spectral outline shares the unchanged canonical Clairvoyance rune tint");
        check(ClairvoyanceDepthDiagnostic.VisibleOutline > 0f
            && ClairvoyanceDepthDiagnostic.HiddenOutline > ClairvoyanceDepthDiagnostic.VisibleOutline
            && ClairvoyanceDepthDiagnostic.HiddenOutline <= 1f
            && ClairvoyanceDepthDiagnostic.OutlineBacking > 0f && ClairvoyanceDepthDiagnostic.OutlineBacking < 1f,
            "gold outline has a stronger near-hidden treatment and restrained contrast backing");
        check(ClairvoyanceDepthDiagnostic.HiddenDepthHalfDistance == 3.5f
            && ClairvoyanceDepthDiagnostic.HiddenDepthFloor > 0f && ClairvoyanceDepthDiagnostic.HiddenDepthFloor < .4f
            && ClairvoyanceDepthDiagnostic.HiddenFeatherPixels > 0f && ClairvoyanceDepthDiagnostic.HiddenFeatherPixels <= 2f,
            "hidden treatment retains distant signal with a small bounded screen-space feather");
        check(AbilityBalance.AfterimageDuration == 10f && AbilityBalance.AfterimageFadeDuration == 2f
            && ClairvoyancePerception.AfterimageBlend(1f,10f)==1f
            && ClairvoyancePerception.AfterimageBlend(1f,2f)==1f
            && ClairvoyancePerception.AfterimageBlend(1f,1f)==.5f
            && ClairvoyancePerception.AfterimageBlend(.5f,5f)==.5f
            && ClairvoyancePerception.AfterimageBlend(1f,0f)==0f
            && ClairvoyancePerception.AfterimageBlend(1f,-1f)==0f,
            "Afterimage retains the last highlight strength for eight seconds and fades during the final two");
        check(ClairvoyanceEyesFx.Advance(0f,1f,.09f)>.45f
            && ClairvoyanceEyesFx.Advance(0f,1f,.2f)==1f
            && ClairvoyanceEyesFx.Advance(1f,0f,.3f)==0f
            && ClairvoyanceEyesFx.Advance(.4f,.4f,.1f)==.4f,
            "Clairvoyance eyes fade in and out independently of camera color grading");
        check(ClairvoyanceEyesFx.Target(true,true,0f)==1f
            && ClairvoyanceEyesFx.Target(true,false,.5f)==.5f
            && ClairvoyanceEyesFx.Target(true,false,0f)==0f
            && ClairvoyanceEyesFx.Target(false,true,1f)==0f,
            "eye glow follows active sight and ritual preview, not mere selection");
        check(ClairvoyanceEyesFx.TriangleDepth(
            new UnityEngine.Vector3(-1f,-1f,.1f),new UnityEngine.Vector3(1f,-1f,.2f),
            new UnityEngine.Vector3(0f,1f,.3f),0f,0f,out var depth)
            && Math.Abs(depth-.225f)<.001f
            && !ClairvoyanceEyesFx.TriangleDepth(
                new UnityEngine.Vector3(-1f,-1f,.1f),new UnityEngine.Vector3(1f,-1f,.2f),
                new UnityEngine.Vector3(0f,1f,.3f),2f,0f,out _),
            "eye surface probe intersects the actual face triangle and rejects misses");
        check(ClairvoyanceEyesFx.FaceClearance==.003f
            && ClairvoyanceEyesFx.EyeBoneClearance==.012f
            && ClairvoyanceEyesFx.FallbackDepth(.115f)==.145f
            && ClairvoyanceEyesFx.FallbackDepth(.18f)==.18f,
            "eye glow hugs face geometry and respects larger explicit fallback offsets");
        check(ClairvoyanceEyesFx.EyeSide("Eye_L")==-1
            && ClairvoyanceEyesFx.EyeSide("RightEye")==1
            && ClairvoyanceEyesFx.EyeSide("eyebrow.L")==0
            && ClairvoyanceEyesFx.EyeSide("Head")==0,
            "eye anchors recognize paired eye bones, not eyebrows or head attachments");
        check(ClairvoyanceCategories.Classify("Beehive(Clone)") == PerceptionCategory.Special
            && ClairvoyanceCategories.Classify("piece_beehive") == PerceptionCategory.None
            && ClairvoyanceCategories.Classify("Pickable_Mushroom") == PerceptionCategory.Food
            && ClairvoyanceCategories.Classify("Pickable_Thistle") == PerceptionCategory.Alchemy
            && ClairvoyanceCategories.Classify("MineRock_Tin") == PerceptionCategory.Minerals
            && ClairvoyanceCategories.Classify("MineRock_Stone") == PerceptionCategory.None,
            "resource registry separates natural hives, crops, ores and ordinary rocks");
        check(ClairvoyancePerception.ResolveCategory("renamed_by_mod","RaspberryBush")==PerceptionCategory.Food
            && ClairvoyancePerception.ResolveCategory("RaspberryBush(Clone)",null)==PerceptionCategory.Food
            && ClairvoyancePerception.ResolveCategory("Beehive","piece_beehive")==PerceptionCategory.None,
            "resource detection prefers canonical prefab identity and excludes constructed hives");
        check(ClairvoyancePerception.IsCataloguedResource(PerceptionCategory.Food,false,true)
            && ClairvoyancePerception.IsCataloguedResource(PerceptionCategory.Alchemy,false,true)
            && ClairvoyancePerception.IsCataloguedResource(PerceptionCategory.Crops,false,true)
            && ClairvoyancePerception.IsCataloguedResource(PerceptionCategory.Minerals,false,false)
            && !ClairvoyancePerception.IsCataloguedResource(PerceptionCategory.None,false,true)
            && !ClairvoyancePerception.IsCataloguedResource(PerceptionCategory.Food,true,false)
            && !ClairvoyancePerception.IsCataloguedResource(ClairvoyanceCategories.Classify("piece_beehive"),false,true),
            "plantable catalogued resources retain highlights even with Piece, while arbitrary buildings and item drops remain excluded");
        check(ClairvoyancePerception.HaloLayer(1,9)==0
            && ClairvoyancePerception.HaloLayer(1<<9,9)==9
            && ClairvoyancePerception.HaloLayer(1<<8,9)==-1,
            "private resource halo uses an available camera layer without changing the source object");
        check(ClairvoyanceCategories.Mask(null) == 247 && ClairvoyanceCategories.Mask(0) == 0
            && ClairvoyanceCategories.Mask(255) == 255, "perception filter defaults, all and none");
        check(!ClairvoyancePerception.ScanResources(false, ClairvoyanceCategories.All)
            && !ClairvoyancePerception.ScanResources(true, 0)
            && !ClairvoyancePerception.ScanResources(true, (int)(PerceptionCategory.Friendly | PerceptionCategory.Hostile))
            && ClairvoyancePerception.ScanResources(true, (int)PerceptionCategory.Minerals)
            && ClairvoyancePerception.ScanResources(true, ClairvoyanceCategories.Default),
            "resource discovery is skipped entirely when all resource categories are disabled");
        check(!ClairvoyancePerception.ScanCreatures(false, ClairvoyanceCategories.All)
            && !ClairvoyancePerception.ScanCreatures(true, 0)
            && !ClairvoyancePerception.ScanCreatures(true, (int)PerceptionCategory.Food)
            && ClairvoyancePerception.ScanCreatures(true, (int)PerceptionCategory.Friendly)
            && ClairvoyancePerception.ScanCreatures(true, (int)PerceptionCategory.Hostile),
            "creature discovery is skipped when both creature categories are disabled");
        check(ClairvoyancePerception.ResourceRefreshInterval == 2f
            && ClairvoyancePerception.ScanInterval == .25f,
            "slower scene catalogue refresh preserves fast nearby target selection");
        check(ClairvoyanceCategories.Opacity(.55f, true) < .25f && ClairvoyanceCategories.Opacity(.55f, false) < .3f,
            "existing installations also receive reduced highlight brightness");
        check(ClairvoyancePerception.CreatureHighlightOpacity(.55f, true) > .08f
            && ClairvoyancePerception.CreatureHighlightOpacity(.55f, true) < .10f
            && ClairvoyancePerception.CreatureHighlightOpacity(.55f, false) > .04f
            && ClairvoyancePerception.CreatureHighlightOpacity(.55f, false) < .05f
            && ClairvoyancePerception.CreatureHighlightOpacity(0f, true) == 0f,
            "visible and hidden creature overlays have deliberately low, distinct alpha");
        var friend = ClairvoyancePerception.CreatureHighlightTint(PerceptionCategory.Friendly, true);
        var enemy = ClairvoyancePerception.CreatureHighlightTint(PerceptionCategory.Hostile, true);
        check(friend.g > friend.r && enemy.r > enemy.g
            && enemy.r - enemy.g < ClairvoyanceCategories.Tint(PerceptionCategory.Hostile).r - ClairvoyanceCategories.Tint(PerceptionCategory.Hostile).g,
            "muted creature palette preserves faction distinction");
        check(!ClairvoyancePerception.IsOccluded(false,false,false)
            && ClairvoyancePerception.IsOccluded(true,false,false)
            && ClairvoyancePerception.IsOccluded(false,true,false)
            && ClairvoyancePerception.IsOccluded(false,false,true),
            "partial cover uses the muted hidden silhouette");
        check(!ClairvoyancePerception.IsThreat(true, false, true), "tamed creatures are friendly even if the native relationship is hostile");
        check(!ClairvoyancePerception.IsThreat(false, true, true), "passive animals such as deer remain green");
        check(!ClairvoyancePerception.IsThreat(false, false, false), "neutral native relationship remains green");
        check(ClairvoyancePerception.IsThreat(false, false, true), "untamed hostile attacking creatures are red");
        check(ClairvoyancePerception.ScanInterval == .25f && ClairvoyancePerception.FadeSeconds == .4f
            && ClairvoyancePerception.MaximumCreatures == 48 && ClairvoyancePerception.MaximumResources == 96,
            "Clairvoyance perception scan, fade and nearest target budgets");
    }
}
