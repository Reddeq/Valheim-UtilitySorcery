namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Immutable by convention after server acquisition; never read live config in flight.
    internal sealed class QuickThrowCombatSettings
    {
        internal bool Assist,Prediction,Steering,Lift,ImprovedLOS;
        internal float Angle,Range,PredictionTime,SteeringTime,TurnRate,LockRange,LiftHeight,LiftTime;
        internal float MassScale=1;
        internal bool NearMiss,SmallOnly;
        internal float MassInfluence,TotalAngle,CloseDistance,CloseMultiplier,OcclusionGrace,Tolerance,MaxTolerance,SmallRadius;
        internal float SteeringResponse=>QuickThrowPrediction.SteeringResponse(MassScale,MassInfluence);
        internal float SteeringRate(float distance)=>TurnRate*SteeringResponse*(distance<=CloseDistance?CloseMultiplier:1);
        internal static QuickThrowCombatSettings Capture(QuickThrowConfig c)=>new QuickThrowCombatSettings
        {
            Assist=c.TargetAssistEnabled.Value,Prediction=c.PredictionEnabled.Value,Steering=c.SteeringEnabled.Value,Lift=c.PreLaunchLiftEnabled.Value,
            ImprovedLOS=c.ImprovedLineOfSightEnabled.Value,Angle=c.TargetAssistAngle.Value,Range=c.TargetAssistRange.Value,PredictionTime=c.MaxPredictionTime.Value,
            SteeringTime=c.SteeringDuration.Value,TurnRate=c.SteeringMaxTurnRate.Value,LockRange=c.SteeringMaxTargetDistance.Value,
            LiftHeight=c.PreLaunchLiftHeight.Value,LiftTime=c.PreLaunchLiftDuration.Value,
            NearMiss=c.NearMissAssistEnabled.Value,SmallOnly=c.NearMissSmallTargetOnly.Value,MassInfluence=c.SteeringMassInfluence.Value,
            TotalAngle=c.SteeringMaximumTotalAngle.Value,CloseDistance=c.CloseRangeSteeringDistance.Value,CloseMultiplier=c.CloseRangeSteeringMultiplier.Value,
            OcclusionGrace=c.TargetOcclusionGrace.Value,Tolerance=c.NearMissTolerance.Value,MaxTolerance=c.NearMissMaxTolerance.Value,SmallRadius=c.SmallTargetMaxRadius.Value
        };
        internal void Write(ZPackage p)
        {
            p.Write(Assist);p.Write(Prediction);p.Write(Steering);p.Write(Lift);p.Write(ImprovedLOS);
            p.Write(Angle);p.Write(Range);p.Write(PredictionTime);p.Write(SteeringTime);p.Write(TurnRate);p.Write(LockRange);p.Write(LiftHeight);p.Write(LiftTime);p.Write(MassScale);
            p.Write(NearMiss);p.Write(SmallOnly);p.Write(MassInfluence);p.Write(TotalAngle);p.Write(CloseDistance);p.Write(CloseMultiplier);
            p.Write(OcclusionGrace);p.Write(Tolerance);p.Write(MaxTolerance);p.Write(SmallRadius);
        }
        internal static QuickThrowCombatSettings Read(ZPackage p)=>new QuickThrowCombatSettings
        {
            Assist=p.ReadBool(),Prediction=p.ReadBool(),Steering=p.ReadBool(),Lift=p.ReadBool(),ImprovedLOS=p.ReadBool(),
            Angle=p.ReadSingle(),Range=p.ReadSingle(),PredictionTime=p.ReadSingle(),SteeringTime=p.ReadSingle(),TurnRate=p.ReadSingle(),
            LockRange=p.ReadSingle(),LiftHeight=p.ReadSingle(),LiftTime=p.ReadSingle(),MassScale=p.ReadSingle(),
            NearMiss=p.ReadBool(),SmallOnly=p.ReadBool(),MassInfluence=p.ReadSingle(),TotalAngle=p.ReadSingle(),CloseDistance=p.ReadSingle(),CloseMultiplier=p.ReadSingle(),
            OcclusionGrace=p.ReadSingle(),Tolerance=p.ReadSingle(),MaxTolerance=p.ReadSingle(),SmallRadius=p.ReadSingle()
        };
    }
}
