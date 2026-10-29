namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Immutable by convention after server acquisition; never read live config in flight.
    internal sealed class QuickThrowCombatSettings
    {
        internal bool Assist,Prediction,Steering,Lift,ImprovedLOS;
        internal float Angle,Range,PredictionTime,SteeringTime,TurnRate,LockRange,LiftHeight,LiftTime;
        internal float MassScale=1;
        internal static QuickThrowCombatSettings Capture(QuickThrowConfig c)=>new QuickThrowCombatSettings
        {
            Assist=c.TargetAssistEnabled.Value,Prediction=c.PredictionEnabled.Value,Steering=c.SteeringEnabled.Value,Lift=c.PreLaunchLiftEnabled.Value,
            ImprovedLOS=c.ImprovedLineOfSightEnabled.Value,Angle=c.TargetAssistAngle.Value,Range=c.TargetAssistRange.Value,PredictionTime=c.MaxPredictionTime.Value,
            SteeringTime=c.SteeringDuration.Value,TurnRate=c.SteeringMaxTurnRate.Value,LockRange=c.SteeringMaxTargetDistance.Value,
            LiftHeight=c.PreLaunchLiftHeight.Value,LiftTime=c.PreLaunchLiftDuration.Value
        };
        internal void Write(ZPackage p)
        {
            p.Write(Assist);p.Write(Prediction);p.Write(Steering);p.Write(Lift);p.Write(ImprovedLOS);
            p.Write(Angle);p.Write(Range);p.Write(PredictionTime);p.Write(SteeringTime);p.Write(TurnRate);p.Write(LockRange);p.Write(LiftHeight);p.Write(LiftTime);p.Write(MassScale);
        }
        internal static QuickThrowCombatSettings Read(ZPackage p)=>new QuickThrowCombatSettings
        {
            Assist=p.ReadBool(),Prediction=p.ReadBool(),Steering=p.ReadBool(),Lift=p.ReadBool(),ImprovedLOS=p.ReadBool(),
            Angle=p.ReadSingle(),Range=p.ReadSingle(),PredictionTime=p.ReadSingle(),SteeringTime=p.ReadSingle(),TurnRate=p.ReadSingle(),
            LockRange=p.ReadSingle(),LiftHeight=p.ReadSingle(),LiftTime=p.ReadSingle(),MassScale=p.ReadSingle()
        };
    }
}
