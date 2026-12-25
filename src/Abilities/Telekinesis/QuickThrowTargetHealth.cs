namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class QuickThrowTargetHealth
    {
        // GetHealth on a real initialized Character uses that instance's native
        // GetMaxHealth fallback. A prefab is never evidence for a specific ZDO.
        public static string Decision(bool live,bool nativeDead,float liveHealth,bool hasHealth,float zdoHealth)
        {
            if(live&&nativeDead)return "TargetDead";
            var value=live?liveHealth:zdoHealth;
            if(!live&&!hasHealth||!TelekinesisBalance.Finite(value))return "TargetHealthUnavailable";
            return value<=0?"TargetDead":"TargetConfirmed";
        }
    }
}
