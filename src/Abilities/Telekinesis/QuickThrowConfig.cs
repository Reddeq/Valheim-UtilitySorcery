using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    internal sealed class QuickThrowConfig
    {
        internal readonly ConfigEntry<bool> Enabled, EnableVfx, DebugLogging;
        internal readonly ConfigEntry<float> HoldThreshold, SearchRadius, EitrCostAtSkill0, EitrCostAtSkill100, LaunchPowerAtSkill0, LaunchPowerAtSkill100, MaximumLaunchSpeed, SkillGain;
        internal readonly ConfigEntry<int> UnlockCost;
        internal readonly ConfigEntry<bool> CombatDiagnostics,CombatDebugVisuals,NearMissAssistEnabled,NearMissSmallTargetOnly;
        internal readonly ConfigEntry<float> SteeringMassInfluence,SteeringMaximumTotalAngle,CloseRangeSteeringDistance,
            CloseRangeSteeringMultiplier,TargetOcclusionGrace,NearMissTolerance,NearMissMaxTolerance,SmallTargetMaxRadius;
        internal readonly ConfigEntry<bool> TargetAssistEnabled,PredictionEnabled,SteeringEnabled,PreLaunchLiftEnabled,ImprovedLineOfSightEnabled;
        internal readonly ConfigEntry<float> TargetAssistAngle,TargetAssistRange,MaxPredictionTime,SteeringDuration,SteeringMaxTurnRate,
            SteeringMaxTargetDistance,PreLaunchLiftHeight,PreLaunchLiftDuration;
        internal QuickThrowConfig(ConfigFile file)
        {
            const string section=SorceryConfigSections.QuickThrow;
            Enabled=ConfigBindings.Server(file,section,"Enabled",true,"Enable Quick Throw.");
            HoldThreshold=Bind(file,"HoldThreshold",0.7f,0.1f,5,"Ability key hold duration in seconds.");
            SearchRadius=Bind(file,"SearchRadius",10,1,30,"Search radius from player to closest object surface.");
            EitrCostAtSkill0=Bind(file,"EitrCostAtSkill0",20,0,1000,"Launch Eitr at Telekinesis skill 0, before world multiplier.");
            EitrCostAtSkill100=Bind(file,"EitrCostAtSkill100",10,0,1000,"Launch Eitr at skill 100.");
            LaunchPowerAtSkill0=Bind(file,"LaunchPowerAtSkill0",40,1,200,"Reference-mass impulse velocity gain at skill 0.");
            LaunchPowerAtSkill100=Bind(file,"LaunchPowerAtSkill100",80,1,200,"Reference-mass impulse velocity gain at skill 100.");
            MaximumLaunchSpeed=Bind(file,"LaunchSpeedLimit",80,1,200,"Maximum commanded launch speed; permits the full skill-scaled impulse.");
            SkillGain=Bind(file,"SkillGain",1,0,100,"Native Telekinesis XP per successful Quick Throw, including misses.");
            UnlockCost=ConfigBindings.Server(file,section,"UnlockCost",5,new ConfigDescription("Weightless Dust required to learn Quick Throw.",new AcceptableValueRange<int>(1,100)));
            EnableVfx=file.Bind(section,"EnableVfx",true,"Show the local cyan launch accent.");
            DebugLogging=file.Bind(section,"DebugLogging",false,"Log Quick Throw request failures.");
            CombatDiagnostics=file.Bind(section,"CombatDiagnostics",false,"Log one operation's selection, authorization, launch and final combat result.");
            CombatDebugVisuals=file.Bind(section,"CombatDebugVisuals",false,"Brief local markers for authorized targets and predicted/closest points.");
            TargetAssistEnabled=ConfigBindings.Server(file,section,"TargetAssistEnabled",true,"Select a legal enemy near the crosshair.");
            TargetAssistAngle=Bind(file,"TargetAssistAngle",12,1,30,"Maximum assist cone angle in degrees.");
            TargetAssistRange=Bind(file,"TargetAssistRange",30,1,60,"Maximum assist range in metres.");
            PredictionEnabled=ConfigBindings.Server(file,section,"PredictionEnabled",true,"Lead a moving assisted target.");
            MaxPredictionTime=Bind(file,"MaxPredictionTime",1,0.05f,2,"Maximum prediction horizon in seconds.");
            SteeringEnabled=ConfigBindings.Server(file,section,"SteeringEnabled",true,"Allow brief limited steering toward the original assisted target.");
            SteeringDuration=Bind(file,"SteeringDuration",0.7f,0.05f,1,"Maximum steering duration in seconds.");
            SteeringMaxTurnRate=Bind(file,"SteeringMaxTurnRate",50,1,90,"Maximum correction degrees per second at reference mass.");
            SteeringMassInfluence=Bind(file,"SteeringMassInfluence",0.35f,0,1,"Exponent applied to launch mass response for steering only.");
            SteeringMaximumTotalAngle=Bind(file,"SteeringMaximumTotalAngle",35,0,90,"Cumulative applied steering angle budget in degrees.");
            CloseRangeSteeringDistance=Bind(file,"CloseRangeSteeringDistance",6,0,10,"Distance allowing a bounded increase in steering rate.");
            CloseRangeSteeringMultiplier=Bind(file,"CloseRangeSteeringMultiplier",1.25f,1,2,"Close-range rate multiplier; total angle budget still applies.");
            TargetOcclusionGrace=Bind(file,"TargetOcclusionGrace",0.12f,0,0.3f,"Retain an authorized ID briefly while occluded; never steer without LOS.");
            NearMissAssistEnabled=ConfigBindings.Server(file,section,"NearMissAssistEnabled",true,"Authorize a close contact with the original assisted target using server geometry.");
            NearMissTolerance=Bind(file,"NearMissTolerance",0.30f,0,0.35f,"Additional surface gap allowed for an assisted contact.");
            NearMissMaxTolerance=Bind(file,"NearMissMaxTolerance",0.35f,0,0.35f,"Server hard cap on assisted surface gap.");
            NearMissSmallTargetOnly=ConfigBindings.Server(file,section,"NearMissSmallTargetOnly",true,"Restrict assisted close contacts to small target colliders.");
            SmallTargetMaxRadius=Bind(file,"SmallTargetMaxRadius",0.7f,0.05f,1.5f,"Maximum actual target capsule radius for small-target assist.");
            SteeringMaxTargetDistance=Bind(file,"SteeringMaxTargetDistance",30,1,60,"Maximum lock distance from flying object.");
            PreLaunchLiftEnabled=ConfigBindings.Server(file,section,"PreLaunchLiftEnabled",true,"Prepare a short collision-checked vertical lift.");
            PreLaunchLiftHeight=Bind(file,"PreLaunchLiftHeight",1.2f,0.1f,2,"Maximum vertical lift relative to original body position.");
            PreLaunchLiftDuration=Bind(file,"PreLaunchLiftDuration",0.18f,0.08f,0.5f,"Preparation movement duration in seconds.");
            ImprovedLineOfSightEnabled=ConfigBindings.Server(file,section,"ImprovedLineOfSightEnabled",true,"Check visible object surfaces and a safe lift corridor around minor terrain obstruction.");
        }
        internal float Cost(float skill) => AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, 1, skill).Cost;
        internal float Power(float skill) => AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, 1, skill).ThrowSpeed;
        private static ConfigEntry<float> Bind(ConfigFile file,string key,float value,float min,float max,string description) =>
            ConfigBindings.Server(file,SorceryConfigSections.QuickThrow,key,value,new ConfigDescription(description,new FiniteRange(min,max,value)));
        private sealed class FiniteRange : AcceptableValueRange<float>
        {
            private readonly float fallback;
            internal FiniteRange(float min,float max,float fallback):base(min,max){this.fallback=fallback;}
            public override bool IsValid(object value)=>value is float number&&TelekinesisBalance.Finite(number)&&base.IsValid(value);
            public override object Clamp(object value)=>value is float number&&TelekinesisBalance.Finite(number)?base.Clamp(value):fallback;
        }
    }
}
