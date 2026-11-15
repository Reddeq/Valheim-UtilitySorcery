using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.UI
{
    internal static class TranceSlotPages
    {
        internal static int? Resolve(PlayerSorceryData data, int? page)
        {
            // A delayed debug reply can turn a locked visual position into a real saved slot.
            if (page < 0 && page >= -data.slots.Count) return data.slots[-page.Value - 1].id;
            if (page > 0 && !data.slots.Exists(slot => slot.id == page)) return null;
            return page;
        }
    }
}
