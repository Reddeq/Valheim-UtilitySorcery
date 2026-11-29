using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Abilities.Clairvoyance
{
    // Owner-local; the image effect consumes the outcome of the resource calculation,
    // never the modifier toggle alone. Scene brightness cannot change the reserve.
    internal sealed class CatsEyeReserve
    {
        private readonly SorceryPersistence progression;
        private Player owner;
        private int state;

        internal CatsEyeReserve(SorceryPersistence progression) => this.progression = progression;
        internal int StateFor(Player player) => player && player == owner ? state : 0;
        internal bool IsReserved(Player player) => StateFor(player) == 2 && progression.IsAwakened(player);

        internal void Apply(Player player, ref float maximum)
        {
            owner = player;
            bool selected = progression.AbilityAssigned(player, AbilityIds.Clairvoyance)
                && progression.ModifierEnabled(player, AbilityIds.Clairvoyance, ModifierIds.CatsEye);
            float reserve = selected ? AbilityBalanceRuntime.Get(player, AbilityIds.Clairvoyance, ModifierIds.CatsEye).Reserve : 0f;
            maximum = Remaining(maximum, reserve, selected, out state);
        }

        // Same disabled / unavailable / reserved values as the trance reserve status.
        internal static float Remaining(float available, float reserve, bool selected, out int state)
        {
            state = !selected ? 0 : available < reserve ? 1 : 2;
            return state == 2 ? available - reserve : available;
        }
    }
}
