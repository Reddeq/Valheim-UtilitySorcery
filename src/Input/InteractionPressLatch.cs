namespace ReddeqsUtilitySorcery.Input
{
    // The interaction's result can end the session midway through vanilla's input reads.
    // Keep that entire press consumed, including held reads, without blocking GUI input.
    public sealed class InteractionPressLatch
    {
        private bool consumed;
        private int consumedFrame = -1;

        public bool Consume(bool gameplay, bool captures, bool downRead, bool value, bool anyHeld, int frame, out bool invoke)
        {
            invoke = false;
            if (consumedFrame != frame && !anyHeld) consumed = false;
            if (!gameplay) return false;
            if (consumed) return true;
            if (!captures) return false;
            if (downRead && value)
            {
                consumed = true;
                consumedFrame = frame;
                invoke = true;
            }
            return true;
        }
    }
}
