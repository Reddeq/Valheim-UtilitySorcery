using System;
using ReddeqsUtilitySorcery.UI;

internal static class TranceNodeClickChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var clicks = new TranceNodeClicks();
        check(!clicks.Register("shift", null, null, 1), "node single click only selects");
        check(clicks.Register("shift", null, null, 1.2f), "same logical node activates across view rebuilds");
        check(!clicks.Register("shift", null, null, 1.3f), "triple click cannot execute a second action");
        check(!clicks.Register("telekinesis", null, null, 1.4f), "different ability starts a new click pair");
        check(!clicks.Register("telekinesis", "recall", null, 1.5f), "ability and modifier never share a click pair");
        check(!clicks.Register("telekinesis", "impulse", null, 1.6f), "different modifiers never share a click pair");
        check(clicks.Register("telekinesis", "impulse", null, 1.8f), "modifier double click activates once");
        clicks.Register("shift", null, null, 2);
        check(!clicks.Register("shift", null, null, 2.5f), "slow clicks do not activate");
        clicks.Reset();
        check(!clicks.Register("shift", null, null, 2.6f), "background, button or close resets pending clicks");
        check(!clicks.Register(null, null, 1, 2.7f), "slot selection never executes an ability action");
        check(!clicks.Register("shift", null, null, 2.8f), "slot click breaks a pending ability pair");
        check(!clicks.Register("shift", null, null, 0), "time reset cannot complete an old pair");
    }
}
