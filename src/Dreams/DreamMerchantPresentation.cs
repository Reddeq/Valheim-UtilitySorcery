using System;
using System.Linq;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamMerchantPresentation
    {
        internal const float FadeSeconds = .25f, HitRadius = .26f;
        internal static float Spacing(bool compact) => compact ? .58f : .65f;
        internal static float Size(bool compact) => compact ? .38f : .42f;
        internal static DreamPoint Cell(int index, int side, bool compact, float bodyRadius)
        {
            if (index < 0 || index >= DreamEncounter.MaximumOffers || (side != -1 && side != 1)
                || !DreamPoint.FiniteValue(bodyRadius) || bodyRadius <= 0) throw new ArgumentOutOfRangeException(nameof(index));
            float spacing = Spacing(compact), center = bodyRadius + spacing + Size(compact) / 2 + .12f;
            return DreamFloorPlanner.P(side * (center + (index % 3 - 1) * spacing),
                (compact ? 1.35f : 1.5f) + (1 - index / 3) * spacing, .1f);
        }
        internal static float Bob(double time, int index)
            => (float)(.055 * Math.Sin(time * 2 * Math.PI / (2.6 + .1 * (index % 3)) + index * 2.399963));
        internal static float Angle(double time, int index) => (float)((time * (14 + index * .5)) % 360);
        internal static float Fade(float elapsed) => Math.Max(0, Math.Min(1, elapsed / FadeSeconds));
        internal static bool SameOffer(DreamOffer a, DreamOffer b) => a != null && b != null
            && a.id == b.id && a.prefab == b.prefab && a.price == b.price && a.amount == b.amount && a.tier == b.tier;
        internal static bool SameEncounter(DreamEncounter a, DreamEncounter b) => ReferenceEquals(a, b)
            || a != null && b != null && a.kind == b.kind && a.room == b.room && a.marker == b.marker
                && a.position.Equals(b.position) && a.yaw == b.yaw;
        internal static bool Receipt(DreamRun before, DreamRun after, string request, string offer)
        {
            if (before?.content?.encounter?.kind != DreamEncounterKind.Merchant
                || after?.content?.encounter?.kind != DreamEncounterKind.Merchant || string.IsNullOrEmpty(request)
                || before.id != after.id || before.floor != after.floor || before.revision != after.revision
                || before.content.operations.Contains(request) || !after.content.operations.Contains(request)) return false;
            var old = before.content.encounter.offers.FirstOrDefault(o => o.id == offer);
            var sold = after.content.encounter.offers.FirstOrDefault(o => o.id == offer);
            return SameOffer(old, sold) && !old.sold && sold.sold;
        }
    }
    // Published sold state may precede the buyer's RPC reply. Disable targeting
    // immediately, but reserve the success animation/sound for the actual receipt.
    internal sealed class DreamMerchantOfferState
    {
        internal bool Awaiting { get; private set; }
        internal bool Sold { get; private set; }
        internal bool Confirmed { get; private set; }
        internal bool CanInteract => !Sold && !Awaiting;
        internal bool HideQuietly => Sold && !Awaiting && !Confirmed;
        internal bool Begin()
        { if (!CanInteract) return false; Awaiting = true; return true; }
        internal void Publish(bool sold) { Sold |= sold; }
        internal void Release(bool contentAvailable) { if (contentAvailable) Awaiting = false; }
        internal bool Confirm()
        {
            if (Confirmed) return false;
            Confirmed = Sold = true; Awaiting = false; return true;
        }
    }
}
