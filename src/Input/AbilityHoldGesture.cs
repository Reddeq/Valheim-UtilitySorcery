namespace ReddeqsUtilitySorcery.Input
{
    public enum AbilityGestureAction { None, Tap, Hold }
    public sealed class AbilityHoldGesture
    {
        private enum State { Idle, Pressed, Triggered, Cancelled }
        private State state;
        private float started, threshold;
        private bool allowHold;
        public bool Pending => state == State.Pressed;
        public bool Active => state != State.Idle;
        public void Press(float now, float seconds,bool allowHold=true)
        {
            if(state!=State.Idle)return;
            started=now; threshold=seconds;this.allowHold=allowHold; state=State.Pressed;
        }
        public void Cancel() { if(state!=State.Idle)state=State.Cancelled; }
        public AbilityGestureAction Tick(bool mainHeld,bool modifiersHeld,float now)
        {
            if(state==State.Idle)return AbilityGestureAction.None;
            if(!modifiersHeld&&mainHeld)state=State.Cancelled;
            if(state==State.Pressed)
            {
                if(allowHold&&now-started>=threshold) { state=mainHeld?State.Triggered:State.Idle; return AbilityGestureAction.Hold; }
                if(!mainHeld) { state=State.Idle; return AbilityGestureAction.Tap; }
            }
            if(!mainHeld)state=State.Idle;
            return AbilityGestureAction.None;
        }
        public void Reset() => state=State.Idle;
    }
}
