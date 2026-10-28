using System;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // Native Eitr is owned on the shooting client's main thread. Keep payment/application
    // together, and refund only the measured debit, as in AbilityController.
    public sealed class ImpulsePayment
    {
        public bool Applied { get; private set; }
        private bool busy;
        public bool TryApply(float cost, float rate, Func<float> current, Action<float> spend,
            Action<float> refund, Action apply, Action rollback)
        {
            if (Applied || busy) return false;
            var before = current();
            if (!ImpulseRules.CanPay(before, cost, rate)) return false;
            var committed = false;
            var reserved = false;
            var spent = 0f;
            busy = true;
            try
            {
                if (cost * rate > 0)
                {
                    reserved = true;
                    try { spend(cost); }
                    finally { spent = Math.Max(0, before - current()); }
                    // A cancelled/partially paid UseEitr must not leave a free enhancement.
                    // Compare the resulting balance: subtracting two large balances
                    // can round the measured debit below a valid fractional price.
                    var after = current();
                    if (!ImpulseRules.Finite(spent) || spent <= 0 || !ImpulseRules.Finite(after)
                        || after > Math.Max(0, before - cost * rate)) return false;
                }
                apply();
                committed = true;
                Applied = true;
                return true;
            }
            finally
            {
                try
                {
                    if (!committed)
                    {
                        try { rollback(); }
                        finally { if (reserved && ImpulseRules.Finite(spent) && spent > 0) refund(spent); }
                    }
                }
                finally { busy = false; }
            }
        }
    }
}
