using System;
using System.Globalization;

namespace ReddeqsUtilitySorcery.Abilities.Entanglement
{
    internal enum EntanglementRecoveryAction { Hold, CompletePair, RestoreOriginals }

    internal readonly struct EntanglementWorldJournal
    {
        internal readonly bool First;
        internal readonly Guid Operation;
        internal readonly ZDOID Other;
        internal EntanglementWorldJournal(bool first, Guid operation, ZDOID other)
        { First = first; Operation = operation; Other = other; }
        internal static bool TryParse(string value, out EntanglementWorldJournal journal)
        {
            journal = default;
            if (string.IsNullOrEmpty(value) || value.Length > 96) return false;
            var parts = value.Split('|');
            if (parts.Length != 4 || (parts[0] != "A" && parts[0] != "B")
                || !Guid.TryParseExact(parts[1], "N", out var operation) || operation == Guid.Empty
                || !long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var user)
                || !uint.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                || user == 0 || id == 0) return false;
            journal = new EntanglementWorldJournal(parts[0] == "A", operation, new ZDOID(user, id));
            return true;
        }

        internal bool Matches(ZDOID own, ZDOID other, EntanglementWorldJournal counterpart) =>
            Operation != Guid.Empty && Operation == counterpart.Operation && First != counterpart.First
            && Other == other && counterpart.Other == own && own != other;
    }

    // Only positive, mutually consistent native evidence permits a write.
    // In particular, a malformed pair token is not an ordinary first weapon.
    internal static class EntanglementRecoveryRules
    {
        internal const string Ordinary = "ordinary";

        internal static EntanglementRecoveryAction Decide(bool journalsMatch, bool firstOrdinary,
            bool firstExactPair, bool secondMatches, int secondStack, bool secondSpent,
            bool firstCommitted, bool firstRollback)
        {
            if (!journalsMatch || !secondMatches || firstOrdinary == firstExactPair) return EntanglementRecoveryAction.Hold;
            if (firstExactPair && !firstRollback && secondStack == 0)
                return EntanglementRecoveryAction.CompletePair;
            if (firstOrdinary && !firstCommitted && !secondSpent && (secondStack == 0 || secondStack == 1))
                return EntanglementRecoveryAction.RestoreOriginals;
            return EntanglementRecoveryAction.Hold;
        }
    }
}
