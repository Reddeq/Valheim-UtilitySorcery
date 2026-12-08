using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Authored gameplay defaults; not exposed as configuration entries.
    internal sealed class QuickThrowConfig
    {
        internal readonly TuningValue<bool> Enabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> EnableVfx = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> InventoryFallbackEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> CombatDebugVisuals = new TuningValue<bool>(false);
        internal readonly TuningValue<bool> NearMissAssistEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> NearMissSmallTargetOnly = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> TargetAssistEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> PredictionEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> SteeringEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> PreLaunchLiftEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<bool> ImprovedLineOfSightEnabled = new TuningValue<bool>(true);
        internal readonly TuningValue<float> HoldThreshold = new TuningValue<float>(0.30f);
        internal readonly TuningValue<float> SearchRadius = new TuningValue<float>(10f);
        internal readonly TuningValue<float> SkillGain = new TuningValue<float>(1f);
        internal readonly TuningValue<float> SteeringMassInfluence = new TuningValue<float>(0.35f);
        internal readonly TuningValue<float> SteeringMaximumTotalAngle = new TuningValue<float>(35f);
        internal readonly TuningValue<float> CloseRangeSteeringDistance = new TuningValue<float>(6f);
        internal readonly TuningValue<float> CloseRangeSteeringMultiplier = new TuningValue<float>(1.25f);
        internal readonly TuningValue<float> TargetOcclusionGrace = new TuningValue<float>(0.12f);
        internal readonly TuningValue<float> NearMissTolerance = new TuningValue<float>(0.30f);
        internal readonly TuningValue<float> NearMissMaxTolerance = new TuningValue<float>(0.35f);
        internal readonly TuningValue<float> SmallTargetMaxRadius = new TuningValue<float>(0.7f);
        internal readonly TuningValue<float> TargetAssistAngle = new TuningValue<float>(12f);
        internal readonly TuningValue<float> TargetAssistRange = new TuningValue<float>(30f);
        internal readonly TuningValue<float> MaxPredictionTime = new TuningValue<float>(1f);
        internal readonly TuningValue<float> SteeringDuration = new TuningValue<float>(0.7f);
        internal readonly TuningValue<float> SteeringMaxTurnRate = new TuningValue<float>(50f);
        internal readonly TuningValue<float> SteeringMaxTargetDistance = new TuningValue<float>(30f);
        internal readonly TuningValue<float> PreLaunchLiftHeight = new TuningValue<float>(1.2f);
        internal readonly TuningValue<float> PreLaunchLiftDuration = new TuningValue<float>(0.18f);
        internal readonly TuningValue<int> UnlockCost = new TuningValue<int>(5);
        internal readonly ConfigEntry<bool> DebugLogging;
        internal readonly ConfigEntry<bool> CombatDiagnostics;

        internal QuickThrowConfig(ConfigFile file)
        {
            DebugLogging = ConfigBindings.DebugLogging(file);
            CombatDiagnostics = ConfigBindings.DebugLogging(file);
        }
    }
}
