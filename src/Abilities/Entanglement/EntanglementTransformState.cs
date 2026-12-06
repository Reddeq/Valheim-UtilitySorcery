using System;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    internal enum EntanglementTransformPhase
    {
        Idle,
        Transforming,
        PhantomAttack,
        Merging,
        Committing
    }

    // Pure, owner-local lifecycle. A native adapter must supply a monotonically
    // increasing attack serial per player, check attack eligibility and equipment,
    // own the concentration payment and report actual animation completion.
    // The operation ID rejects callbacks from cancelled or previous transforms.
    // No inventory writes, native attacks or network authority are implied here.
    internal sealed class EntanglementTransformState
    {
        private long lastConsumedAttack;
        private Guid operation;
        private bool playerFinished;
        private bool phantomStarted;
        private bool phantomFinished;

        internal EntanglementTransformPhase Phase { get; private set; }

        internal bool TryBegin(bool inAttack, long attackSerial, bool eligible, out Guid id)
        {
            id = Guid.Empty;
            if (!eligible || Phase != EntanglementTransformPhase.Idle)
                return false;
            if (inAttack && (attackSerial <= 0 || attackSerial <= lastConsumedAttack))
                return false;

            operation = Guid.NewGuid();
            id = operation;
            playerFinished = false;
            phantomStarted = false;
            phantomFinished = false;
            if (inAttack)
            {
                lastConsumedAttack = attackSerial;
                Phase = EntanglementTransformPhase.PhantomAttack;
            }
            else
                Phase = EntanglementTransformPhase.Transforming;
            return true;
        }

        internal bool TryStartPhantom(Guid id)
        {
            if (!Matches(id) || Phase != EntanglementTransformPhase.PhantomAttack || phantomStarted)
                return false;
            phantomStarted = true;
            return true;
        }

        internal bool TryFinishPlayerAttack(Guid id)
        {
            if (!Matches(id) || Phase != EntanglementTransformPhase.PhantomAttack || playerFinished)
                return false;
            playerFinished = true;
            AdvanceToMerge();
            return true;
        }

        internal bool TryFinishPhantomAttack(Guid id)
        {
            if (!Matches(id) || Phase != EntanglementTransformPhase.PhantomAttack
                || !phantomStarted || phantomFinished)
                return false;
            phantomFinished = true;
            AdvanceToMerge();
            return true;
        }

        // Claim at the actual end of the merge (or normal transform).
        // Caller must perform a validated, atomic form switch and reconcile
        // its receipt before completing/cancelling the operation.
        internal bool TryClaimSwitch(Guid id)
        {
            if (!Matches(id) || (Phase != EntanglementTransformPhase.Transforming
                && Phase != EntanglementTransformPhase.Merging))
                return false;
            Phase = EntanglementTransformPhase.Committing;
            return true;
        }

        internal bool TryComplete(Guid id)
        {
            if (!Matches(id) || Phase != EntanglementTransformPhase.Committing)
                return false;
            Reset();
            return true;
        }

        internal bool TryCancel(Guid id)
        {
            // A native write may have happened already. Cancellation during
            // commit is only safe after the adapter reconciles the receipt.
            if (!Matches(id) || Phase == EntanglementTransformPhase.Committing)
                return false;
            Reset();
            return true;
        }

        private bool Matches(Guid id) => id != Guid.Empty && id == operation;

        private void AdvanceToMerge()
        {
            if (playerFinished && phantomFinished)
                Phase = EntanglementTransformPhase.Merging;
        }

        private void Reset()
        {
            operation = Guid.Empty;
            Phase = EntanglementTransformPhase.Idle;
            playerFinished = false;
            phantomStarted = false;
            phantomFinished = false;
            // Do not reset the attack serial: cancellation cannot grant a
            // second phantom attack during the same native attack.
        }
    }
}
