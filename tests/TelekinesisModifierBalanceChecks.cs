using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

internal static class TelekinesisModifierBalanceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(Math.Abs(CreatureForceRules.Distance(false, 10) - 6) < .001f && Math.Abs(CreatureForceRules.Distance(true, 10) - 12) < .001f,
            "Creature force maximum distances at reference mass");
        check(Math.Abs(CreatureForceRules.Distance(false, 40) - 4.24264f) < .001f && CreatureForceRules.Distance(true, 0) == 0
            && CreatureForceRules.Distance(false, float.NaN) == 0 && CreatureForceRules.Distance(true, float.PositiveInfinity) == 0,
            "Creature force mass resistance and invalid mass rejection");
        check(CreatureForceRules.PullTravel(1, 12) == 0 && CreatureForceRules.PullTravel(5, 12) == 3
            && CreatureForceRules.PullTravel(22, 12) == 12, "Pull stops at minimum separation and respects mass cap");
        check(CreatureForceRules.Cooldown == 3 && CreatureForceRules.TargetImmunity == 8, "Shared creature force timing");
        check(LivingRagdollRules.Prefab("Greyling") == "Greyling_ragdoll"
            && LivingRagdollRules.Prefab("Greydwarf") == "Greydwarf_ragdoll"
            && LivingRagdollRules.Prefab("Greydwarf_Elite") == "Greydwarf_elite_ragdoll"
            && LivingRagdollRules.Prefab("Greydwarf_Shaman") == "Greydwarf_Shaman_ragdoll"
            && LivingRagdollRules.Prefab("Greydwarf_Root") == null
            && LivingRagdollRules.Prefab("Troll") == null && LivingRagdollRules.Prefab(null) == null,
            "Living ragdoll: four explicit regression-tested prefab overrides; other creatures use discovery");
        check(LivingRagdollRules.CanRun(true, true, true) && !LivingRagdollRules.CanRun(false, true, true)
            && !LivingRagdollRules.CanRun(true, false, true) && !LivingRagdollRules.CanRun(true, true, false),
            "Living ragdoll: only server-authorized native owners simulate physics");
        check(LivingRagdollRules.AcceptFrame(0, 1, .1f)
            && LivingRagdollRules.AcceptFrame(1, 3, 1.5f)
            && !LivingRagdollRules.AcceptFrame(3, 3, 1)
            && !LivingRagdollRules.AcceptFrame(3, 2, 1)
            && !LivingRagdollRules.AcceptFrame(0, 65, 1)
            && !LivingRagdollRules.AcceptFrame(0, 1, 5),
            "Living ragdoll: bounded monotonic frame sequence and session lifetime");
        check(LivingRagdollRules.LaunchSpeed(0) == 0 && LivingRagdollRules.LaunchSpeed(float.NaN) == 0
            && LivingRagdollRules.LaunchSpeed(6) > LivingRagdollRules.LaunchSpeed(3)
            && LivingRagdollRules.LaunchSpeed(100) <= 16,
            "Living ragdoll: speed scales with mass-adjusted travel and is bounded");
        check(LivingRagdollRules.DriftCorrection(.3f, false) == 0
            && Math.Abs(LivingRagdollRules.DriftCorrection(1.5f, false) - .85f) < .001f
            && Math.Abs(LivingRagdollRules.DriftCorrection(1.5f, true) - 1.15f) < .001f
            && LivingRagdollRules.DriftCorrection(float.NaN, false) == 0,
            "Living ragdoll: excessive visual drift is corrected rather than terminating knockdown");
        check(Math.Abs(LivingRagdollRules.PullStep(20, 12, .02f) - .32f) < .001f
            && Math.Abs(LivingRagdollRules.PullStep(2.1f, 12, .02f) - .1f) < .001f
            && LivingRagdollRules.PullStep(2, 12, .02f) == 0
            && LivingRagdollRules.PullStep(20, 0, .02f) == 0
            && LivingRagdollRules.PullStep(20, 12, float.NaN) == 0,
            "Living ragdoll: sustained pull advances independently of proxy velocity, respects separation and travel cap");
        check(LivingRagdollRules.WalkableGround(0, .16f, 1, 1)
            && LivingRagdollRules.WalkableGround(.1f, .16f, .85f, .85f)
            && LivingRagdollRules.WalkableGround(-.1f, .16f, .85f, .85f)
            && !LivingRagdollRules.WalkableGround(.7f, .16f, 1, 1)
            && !LivingRagdollRules.WalkableGround(0, .16f, 1, .2f)
            && !LivingRagdollRules.WalkableGround(float.NaN, .16f, 1, 1),
            "Living ragdoll: walkable terrain allowed, steep or invalid samples rejected");
        check(LivingRagdollRules.RecoveryWeight(-1) == 0
            && LivingRagdollRules.RecoveryWeight(0) == 0
            && Math.Abs(LivingRagdollRules.RecoveryWeight(.3f) - .5f) < .001f
            && LivingRagdollRules.RecoveryWeight(.6f) == 1
            && LivingRagdollRules.RecoveryWeight(2) == 1
            && LivingRagdollRules.RecoveryWeight(float.NaN) == 0,
            "Living ragdoll: bounded smoothstep recovery weight");
        check(LivingRagdollRules.SizeScale(1) == 1 && LivingRagdollRules.SizeScale(5) == 2
            && LivingRagdollRules.SizeScale(100) == 3 && LivingRagdollRules.SizeScale(float.NaN) == 1
            && LivingRagdollRules.RecoverySeconds(1) == .6f
            && Math.Abs(LivingRagdollRules.RecoverySeconds(2) - .8f) < .001f
            && LivingRagdollRules.RecoverySeconds(3) == 1f
            && Math.Abs(LivingRagdollRules.RecoveryWeight(.4f, .8f) - .5f) < .001f
            && LivingRagdollRules.DriftCorrection(1, false, 2) == 0,
            "Living ragdoll: bounded creature size, profile recovery and drift tolerance");
        check(ProceduralRagdollBuilder.Eligible("Skeleton") && ProceduralRagdollBuilder.Eligible("Skeleton_NoArcher")
            && ProceduralRagdollBuilder.Eligible("Skeleton_Poison") && !ProceduralRagdollBuilder.Eligible("Skeleton_Friendly")
            && ProceduralRagdollBuilder.Eligible("Charred_Archer")
            && ProceduralRagdollBuilder.Eligible("StoneGolem") && ProceduralRagdollBuilder.Eligible("Greydwarf")
            && !ProceduralRagdollBuilder.Eligible("Charred_Twitcher_Summoned")
            && !ProceduralRagdollBuilder.Eligible("piece_TrainingDummy") && !ProceduralRagdollBuilder.Eligible(null),
            "Procedural discovery tries all potential humanoids; native precedence and actual force gates are separate");
        check(ProceduralRagdollBuilder.ExtraAppendage("Bip01 L Wing")
            && ProceduralRagdollBuilder.ExtraAppendage("hind_leg.R")
            && !ProceduralRagdollBuilder.ExtraAppendage("LeftForeArm")
            && ProceduralRagdollBuilder.UprightShape(.4f, .3f, .5f, .5f, .45f, .3f)
            && !ProceduralRagdollBuilder.UprightShape(0, .3f, .5f, .5f, .45f, .3f)
            && !ProceduralRagdollBuilder.UprightShape(.4f, .3f, .5f, -.1f, .45f, .3f)
            && !ProceduralRagdollBuilder.UprightShape(float.NaN, .3f, .5f, .5f, .45f, .3f),
            "Procedural discovery rejects extra appendages and invalid upright geometry");
        check(ProceduralRagdollBuilder.BoneKey("mixamorig:LeftForeArm") == "leftforearm"
            && ProceduralRagdollBuilder.BoneKey("Bip01 L Thigh") == "lthigh"
            && ProceduralRagdollBuilder.BoneKey("upper_arm.L") == "upperarml"
            && ProceduralRagdollBuilder.BoneKey("Underarm.l") == "underarml"
            && ProceduralRagdollBuilder.BoneKey("Rightmidleg") == "rightmidleg"
            && ProceduralRagdollBuilder.BoneKey("r.lowerarm_A") == "rlowerarma"
            && ProceduralRagdollBuilder.BoneKey("l_arm0") == "larm0",
            "Procedural humanoid names normalize namespaces, common rig prefixes and separators");
        check(ProceduralRagdollBuilder.SegmentLimit("Barka", 8) == 6
            && ProceduralRagdollBuilder.SegmentLimit("Morgen", 4) == 4
            && ProceduralRagdollBuilder.SegmentLimit("Skeleton", 8) == 3
            && ProceduralRagdollBuilder.SegmentLimit("Barka", float.NaN) == 3,
            "Named large humanoid rigs have a bounded size-dependent segment allowance");
        check(ArthropodRagdollPlanner.Eligible("Seeker") && ArthropodRagdollPlanner.Eligible("SeekerBrood")
            && ArthropodRagdollPlanner.Eligible("SeekerBrute") && !ArthropodRagdollPlanner.Eligible("Tick")
            && !ArthropodRagdollPlanner.Eligible("Skeleton"),
            "Arthropod experiment is restricted to the three Seeker prefabs");
        check(ArthropodRagdollPlanner.LegLabel("L.Leg1_01")
            && ArthropodRagdollPlanner.LegLabel("RightFrontLeg")
            && ArthropodRagdollPlanner.LegLabel("leg_02.R")
            && !ArthropodRagdollPlanner.LegLabel("L.Pincer")
            && !ArthropodRagdollPlanner.LegLabel("Leg_IK_Target")
            && !ArthropodRagdollPlanner.LegLabel("Legs")
            && ArthropodRagdollPlanner.LegLabel("l.frontarm1")
            && ArthropodRagdollPlanner.LegLabel("r.backfoot")
            && !ArthropodRagdollPlanner.LegLabel("l.backlegCTRL")
            && !ArthropodRagdollPlanner.LegLabel("r.frontarmCTRL"),
            "Arthropod leg labels exclude pincers and control bones");
        check(ArthropodRagdollPlanner.LegSide("L.Leg1_01") == -1
            && ArthropodRagdollPlanner.LegSide("leg_02.R") == 1
            && ArthropodRagdollPlanner.LegSide("RightFrontLeg") == 1
            && ArthropodRagdollPlanner.LegSide("Leg1") == 0
            && ArthropodRagdollPlanner.LegSide("l.frontarm1") == -1
            && ArthropodRagdollPlanner.LegSide("r.backfoot") == 1,
            "Arthropod leg side parsing supports prefix, suffix and unlabelled chains");
        check(string.Join(",", ArthropodRagdollPlanner.ChainKeys(false, true, true)) == "lfrontarm1,lfrontarm2,lfrontarm3"
            && string.Join(",", ArthropodRagdollPlanner.ChainKeys(false, false, false)) == "rbackleg1,rbackleg2"
            && string.Join(",", ArthropodRagdollPlanner.ChainKeys(true, false, true)) == "rfrontarm1,rfrontarm2,rfrontarm3,rfrontfoot"
            && string.Join(",", ArthropodRagdollPlanner.ChainKeys(true, true, false)) == "lbackleg1,lbackleg2,lbackleg3,lbackfoot",
            "Seeker-family role order matches the P5 observed prefab anatomy");
        check(SmallCreatureRagdollPlanner.Eligible("Tick") && SmallCreatureRagdollPlanner.Eligible("Deathsquito")
            && SmallCreatureRagdollPlanner.Eligible("Bat") && SmallCreatureRagdollPlanner.Eligible("Bat_Swamp")
            && !SmallCreatureRagdollPlanner.Eligible("Seeker") && !SmallCreatureRagdollPlanner.Eligible("Skeleton"),
            "Small creature profiles are limited to the four intended prefabs");
        check(SmallCreatureRagdollPlanner.TickLeg("L.Leg1") && SmallCreatureRagdollPlanner.TickLeg("r.backfoot")
            && SmallCreatureRagdollPlanner.TickLeg("L.Tibia1") && !SmallCreatureRagdollPlanner.TickLeg("L.Mandible")
            && !SmallCreatureRagdollPlanner.TickLeg("l.legCTRL") && !SmallCreatureRagdollPlanner.TickLeg("LegRoot"),
            "Tick limb discovery excludes mouth parts and control groups");
        check(Math.Abs(LivingRagdollRules.WingedVerticalStep(-5f, .02f) + .36f) < .001f
            && Math.Abs(LivingRagdollRules.WingedVerticalStep(.2f, .02f) - .2f) < .001f
            && LivingRagdollRules.WingedVerticalStep(float.NaN, .02f) == 0f
            && Math.Abs(LivingRagdollRules.WingedVerticalCorrection(-2f) - 1.4f) < .001f
            && LivingRagdollRules.WingedVerticalCorrection(.3f) == 0f,
            "Winged vertical tracking is bounded and keeps cosmetic rig near the native collider");
        check(SerpentineRagdollPlanner.Eligible("Serpent") && SerpentineRagdollPlanner.Eligible("BonemawSerpent")
            && SerpentineRagdollPlanner.Eligible("Leech") && SerpentineRagdollPlanner.Eligible("Leech_cave")
            && !SerpentineRagdollPlanner.Eligible("Seeker") && !SerpentineRagdollPlanner.Eligible("Blob"),
            "Serpentine planner restricted to observed aquatic prefabs");
        check(SerpentineRagdollPlanner.AxisRole("Tail13", false) && SerpentineRagdollPlanner.AxisRole("Main", false)
            && SerpentineRagdollPlanner.AxisRole("Spine5", true) && SerpentineRagdollPlanner.AxisRole("Head", true)
            && !SerpentineRagdollPlanner.AxisRole("L.Fin", false) && !SerpentineRagdollPlanner.AxisRole("TailCTRL", false)
            && !SerpentineRagdollPlanner.AxisRole("Jaw", true),
            "Only actual axial bones are selected for serpentine physics");
        check(Math.Abs(LivingRagdollRules.SwimmingLift(0,0,-9.81f)-9.81f)<.001f
            && LivingRagdollRules.SwimmingLift(5,0,-9.81f)==26f
            && LivingRagdollRules.SwimmingLift(-5,0,-9.81f)==-8f
            && LivingRagdollRules.SwimmingLift(float.NaN,0,-9.81f)==0f,
            "Water support cancels gravity and is finite and bounded");
        check(LivingRagdollRules.ProfileOffset(30.55f, false)==18f
            && Math.Abs(LivingRagdollRules.ProfileOffset(30.55f,true)-36.55f)<.001f
            && LivingRagdollRules.ProfileOffset(36f,true)==42f
            && LivingRagdollRules.ProfileOffset(40f,true)==18f
            && LivingRagdollRules.ProfileOffset(2f,false)==6f,
            "Only validated long serpentine profiles receive expanded pose bounds");
        check(LivingRagdollRules.AxialLaunchFactor(0f,30f)==1f
            && Math.Abs(LivingRagdollRules.AxialLaunchFactor(30f,30f)-.35f)<.001f
            && LivingRagdollRules.AxialLaunchFactor(float.NaN,30f)==1f
            && Math.Abs(LivingRagdollRules.SwimmingLift(0f,0f,-9.81f,.35f)-9.81f)<.001f
            && LivingRagdollRules.SwimmingLift(1f,0f,-9.81f,.35f)<LivingRagdollRules.SwimmingLift(1f,0f,-9.81f),
            "Axial impulse fades along the body and water support can be softened without losing neutral buoyancy");
        check(SoftBodyRagdollPlanner.Eligible("Blob") && SoftBodyRagdollPlanner.Eligible("BlobAspect")
            && SoftBodyRagdollPlanner.Eligible("BlobElite") && SoftBodyRagdollPlanner.Eligible("BlobFrost")
            && SoftBodyRagdollPlanner.Eligible("BlobLava") && SoftBodyRagdollPlanner.Eligible("BlobMork")
            && SoftBodyRagdollPlanner.Eligible("BlobMorkMini") && SoftBodyRagdollPlanner.Eligible("BlobTar")
            && !SoftBodyRagdollPlanner.Eligible("BlobSummoned") && !SoftBodyRagdollPlanner.Eligible("Serpent"),
            "Soft body profiles restricted to eight observed Blob prefabs");
        var squashed=SoftBodyRagdollPlanner.Shape(.2f);
        check(squashed.y < 1f && squashed.x > 1f && Math.Abs(squashed.x*squashed.y*squashed.z-1f)<.001f
            && SoftBodyRagdollPlanner.ValidShape(squashed,UnityEngine.Vector3.one)
            && !SoftBodyRagdollPlanner.ValidShape(UnityEngine.Vector3.one*2f,UnityEngine.Vector3.one),
            "Visual squash is bounded and approximately volume preserving");
        check(Math.Abs(SoftBodyRagdollPlanner.SupportRadius(new UnityEngine.Vector3(.8f,.3f,.6f))-.8f)<.001f
            && SoftBodyRagdollPlanner.SupportRadius(UnityEngine.Vector3.zero)==0f
            && SoftBodyRagdollPlanner.SupportRadius(new UnityEngine.Vector3(float.NaN,1f,1f))==0f,
            "Blob sphere supports its widest axis during tumbling");
        check(ProceduralRagdollBuilder.SpecialHumanoidEligible("Ghost")
            && ProceduralRagdollBuilder.SpecialHumanoidEligible("Ghost_sleeping")
            && ProceduralRagdollBuilder.SpecialHumanoidEligible("Ghost_Void")
            && ProceduralRagdollBuilder.SpecialHumanoidEligible("Wraith")
            && ProceduralRagdollBuilder.SpecialHumanoidEligible("TrollFrost")
            && ProceduralRagdollBuilder.SpecialHumanoidEligible("Writhan")
            && !ProceduralRagdollBuilder.SpecialHumanoidEligible("Ghost_old")
            && !ProceduralRagdollBuilder.SpecialHumanoidEligible("Troll"),
            "P8 special humanoid planner limited to six observed prefabs");
        check(ProceduralRagdollBuilder.SpectralHumanoid("Ghost")
            && ProceduralRagdollBuilder.SpectralHumanoid("Wraith")
            && !ProceduralRagdollBuilder.SpectralHumanoid("TrollFrost")
            && !ProceduralRagdollBuilder.SpectralHumanoid("Writhan"),
            "Only spectral P8 humanoids reuse flight descent");
        check(ProceduralRagdollBuilder.GhostHumanoid("Ghost")
            && ProceduralRagdollBuilder.GhostHumanoid("Ghost_sleeping")
            && ProceduralRagdollBuilder.GhostHumanoid("Ghost_Void")
            && !ProceduralRagdollBuilder.GhostHumanoid("Wraith")
            && LivingRagdollRules.GhostVerticalCorrection(-1f)==0f
            && Math.Abs(LivingRagdollRules.GhostVerticalCorrection(-2f)-.8f)<.001f,
            "Ghost-specific ground motion and bounded collapse do not affect Wraith");
        check(LivingRagdollRules.KnockdownSeconds(false)==LivingRagdollRules.Duration
            && LivingRagdollRules.KnockdownSeconds(true)>LivingRagdollRules.Duration
            && LivingRagdollRules.KnockdownSeconds(true)+LivingRagdollRules.MaxRecoveryDuration+.5f<LivingRagdollRules.SessionTimeout,
            "Giant knockdown duration stays within existing network session budget");
        check(P9RagdollPlanner.Eligible("Gjall") && P9RagdollPlanner.Eligible("FrostWisp")
            && !P9RagdollPlanner.Eligible("Hen") && !P9RagdollPlanner.Eligible("Chicken")
            && !ProceduralRagdollBuilder.Eligible("Hen")
            && P9RagdollPlanner.TentacleRole("MouthTentacle1.l")
            && !P9RagdollPlanner.TentacleRole("TentacleCTRL"),
            "P9 exact creature profiles and tentacle control exclusion");
        check(LivingRagdollRules.FitsBudget(15,192,64,16,256)
            && !LivingRagdollRules.FitsBudget(16,192,1,16,256)
            && !LivingRagdollRules.FitsBudget(15,193,64,16,256)
            && !LivingRagdollRules.FitsBudget(0,0,65,16,256)
            && !LivingRagdollRules.FitsBudget(0,0,0,16,256)
            && !LivingRagdollRules.FitsBudget(-1,0,1,16,256),
            "Living ragdoll admission is bounded by both rig and limb counts");
        var push = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate("telekinesis", "push", 0, 100);
        var pull = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate("telekinesis", "pull", 100, 100);
        check(Math.Abs(push.Cost - 6.4f) < .001f && Math.Abs(pull.Cost - 8) < .001f, "Creature force reference costs and native skill discount");
        check(Math.Abs(CreatureForceRules.Cost(8, 1) - 4) < .001f
            && Math.Abs(CreatureForceRules.Cost(8, 5) - 6.06287f) < .001f
            && Math.Abs(CreatureForceRules.Cost(10, 10) - 10) < .001f
            && Math.Abs(CreatureForceRules.Cost(8, 50) - 15.22923f) < .001f
            && Math.Abs(CreatureForceRules.Cost(10, 200) - 33.14454f) < .001f,
            "Creature force mass-scaled costs for light, reference and heavy targets");
        check(CreatureForceRules.Cost(8, 1000) == 32 && CreatureForceRules.Cost(10, 1000) == 40
            && Math.Abs(CreatureForceRules.Cost(push.Cost, 1000) - 25.6f) < .001f
            && CreatureForceRules.Cost(pull.Cost, 1000) == 32,
            "Creature force cap is 32/40 before the existing skill discount");
        check(CreatureForceRules.CostMultiplier(0) == 0 && CreatureForceRules.CostMultiplier(float.NaN) == 0
            && CreatureForceRules.CostMultiplier(float.PositiveInfinity) == 0
            && CreatureForceRules.SameMass(50, 50) && !CreatureForceRules.SameMass(5, 50)
            && !CreatureForceRules.SameMass(float.NaN, 50) && !CreatureForceRules.SameMass(0, 0),
            "Creature force rejects invalid and inconsistent mass snapshots");
        check(CreatureForceRules.TrainingDummy("TrainingDummy") && CreatureForceRules.TrainingDummy("piece_TrainingDummy")
            && !CreatureForceRules.TrainingDummy("Frysling") && !CreatureForceRules.TrainingDummy("TheHive"),
            "Creature force excludes the two dummy prefabs without excluding their faction");
        var file = new ConfigFile(Path.Combine(Path.GetTempPath(), "SorceryBalance-" + Guid.NewGuid().ToString("N") + ".cfg"), false)
            { SaveOnConfigSet = false };
        var quick = new QuickThrowConfig(file);
        var impulse = new ImpulseConfig(file);
        var recall = new RecallConfig(file);
        check(quick.SkillGain.Value == 1 && impulse.SkillGain.Value == 1 && recall.SkillGain.Value == 1,
            "each Telekinesis modifier grants one native XP by default");
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "ReddeqsUtilitySorcery.csproj"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository missing");
        var force = File.ReadAllText(Path.Combine(root, "src/Abilities/Telekinesis/CreatureForceService.cs"));
        check(force.Contains("var cost = Cost(player, pull, mass);")
            && force.Contains("CanSpend(player, Cost(player, false, mass))")
            && force.Contains("CanSpend(player, Cost(player, true, mass))")
            && force.Contains("p.Write(mass);")
            && force.Contains("CreatureForceRules.SameMass(paidMass, body.mass)")
            && force.Contains("CreatureForceRules.Distance(pull, paidMass)")
            && force.Contains("Refund(pending.Player, pending.Cost)"),
            "Creature force actual payment, preview, mass verification and refund share the mass-scaled path");
        var flight = File.ReadAllText(Path.Combine(root, "src/Abilities/Telekinesis/RecallFlight.cs"));
        check(flight.IndexOf("if (recovered)", StringComparison.Ordinal) < flight.IndexOf("skills.AddExperience", StringComparison.Ordinal)
            && flight.Contains("if (!shot.RecoveryAwarded)")
            && flight.IndexOf("shot.RecoveryAwarded = true;", StringComparison.Ordinal) < flight.IndexOf("skills.AddExperience", StringComparison.Ordinal),
            "Recall successful inventory transfer and per-shot receipt guard XP despite world-item destruction callbacks");
        var enhancement = File.ReadAllText(Path.Combine(root, "src/Abilities/Telekinesis/ImpulseService.cs"));
        check(enhancement.IndexOf("if (committed)", StringComparison.Ordinal) < enhancement.IndexOf("skills.AddExperience", StringComparison.Ordinal)
            && enhancement.Contains("if (state.Applied || zdo.GetBool(SorceryZdoKeys.Impulse.Applied)) return;"),
            "Impulse XP follows committed enhancement protected by existing projectile receipt");
    }
}
