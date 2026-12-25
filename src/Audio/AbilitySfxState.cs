using System;
using System.Collections.Generic;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;

namespace ReddeqsUtilitySorcery.Audio
{
    internal enum SfxCommand { None, Hold, Prepare, Release, Interrupt, Launch, Feedback, RecallStart, RecallCaught, RecallCancel, ClairvoyanceActivate, ClairvoyanceDeactivate }

    // Only cosmetic receipts live here. No ability, inventory or resource state is changed.
    internal sealed class AbilitySfxState
    {
        private const int ReceiptLimit = 256;
        private readonly Dictionary<Guid, int> receipts = new Dictionary<Guid, int>();
        private readonly Queue<Guid> order = new Queue<Guid>();
        private bool clairvoyanceActive;
        internal SfxCommand Receive(AbilityEffectKind kind, string ability, Guid operation)
        {
            if (kind == AbilityEffectKind.Failed) return SfxCommand.Feedback;
            if (kind == AbilityEffectKind.Selected) return SfxCommand.Interrupt;
            if (ability == AbilityIds.Clairvoyance)
            {
                if (kind == AbilityEffectKind.Activated && !clairvoyanceActive)
                { clairvoyanceActive = true; return SfxCommand.ClairvoyanceActivate; }
                if (kind == AbilityEffectKind.Deactivated && clairvoyanceActive)
                { clairvoyanceActive = false; return SfxCommand.ClairvoyanceDeactivate; }
                return SfxCommand.None;
            }
            if (ability != AbilityIds.Telekinesis) return SfxCommand.None;
            switch (kind)
            {
                case AbilityEffectKind.Grabbed: return Accept(operation, 1, 2) ? SfxCommand.Hold : SfxCommand.None;
                case AbilityEffectKind.QuickPreparing: return Accept(operation, 1, 2) ? SfxCommand.Prepare : SfxCommand.None;
                case AbilityEffectKind.Released: return SfxCommand.Release;
                case AbilityEffectKind.Interrupted:
                case AbilityEffectKind.Deactivated: return SfxCommand.Interrupt;
                case AbilityEffectKind.Thrown:
                case AbilityEffectKind.QuickThrown:
                    return Accept(operation, 2) ? SfxCommand.Launch : SfxCommand.None;
                case AbilityEffectKind.ImpulseCommitted:
                    return Accept(operation, 2) ? SfxCommand.Feedback : SfxCommand.None;
                case AbilityEffectKind.RecallReturnStarted:
                    return operation != Guid.Empty && Accept(operation, 4, 8) ? SfxCommand.RecallStart : SfxCommand.None;
                case AbilityEffectKind.RecallCaught:
                    return operation != Guid.Empty && Accept(operation, 8) ? SfxCommand.RecallCaught : SfxCommand.None;
                case AbilityEffectKind.RecallCancelled:
                    return operation != Guid.Empty && Accept(operation, 8) ? SfxCommand.RecallCancel : SfxCommand.None;
                default: return SfxCommand.None;
            }
        }
        private bool Accept(Guid operation, int bit, int blockedBy = 0)
        {
            if (operation == Guid.Empty) return true; // Existing selection/observer events have no transaction ID.
            if (receipts.TryGetValue(operation, out var flags))
            {
                if ((flags & (bit | blockedBy)) != 0) return false;
                receipts[operation] = flags | bit;
                return true;
            }
            if (receipts.Count >= ReceiptLimit) receipts.Remove(order.Dequeue());
            receipts.Add(operation, bit); order.Enqueue(operation);
            return true;
        }
        internal static string Sound(AbilityEffectKind kind)
        {
            switch (kind)
            {
                case AbilityEffectKind.Thrown:
                    return SorceryAudioIds.TelekinesisThrow;
                case AbilityEffectKind.QuickThrown: return SorceryAudioIds.QuickThrowLaunch;
                case AbilityEffectKind.ImpulseCommitted: return SorceryAudioIds.Impulse;
                case AbilityEffectKind.Grabbed: return SorceryAudioIds.TelekinesisLoop;
                case AbilityEffectKind.QuickPreparing: return SorceryAudioIds.QuickThrowPrepare;
                case AbilityEffectKind.RecallReturnStarted: return SorceryAudioIds.RecallFlight;
                case AbilityEffectKind.RecallCaught: return SorceryAudioIds.RecallCatch;
                case AbilityEffectKind.Failed: return SorceryAudioIds.AbilityError;
                case AbilityEffectKind.Selected: return SorceryAudioIds.AbilitySwitch;
                default: return null;
            }
        }
        internal void Clear() { receipts.Clear(); order.Clear(); clairvoyanceActive = false; }
    }

    // Used by the actual source pools, with a fixed upper bound even during rapid bursts.
    internal sealed class SfxVoiceBudget
    {
        private readonly double[] ends;
        private readonly long[] age;
        private long sequence;
        internal SfxVoiceBudget(int count) { ends = new double[count]; age = new long[count]; }
        internal int Acquire(double now, double duration)
        {
            var slot = 0;
            for (var i = 0; i < ends.Length; i++)
            {
                if (ends[i] <= now) { slot = i; break; }
                if (age[i] < age[slot]) slot = i;
            }
            ends[slot] = now + duration; age[slot] = ++sequence;
            return slot;
        }
    }

    internal sealed class RecallSfxSlots
    {
        private readonly Guid[] operations;
        internal RecallSfxSlots(int count) { operations = new Guid[count]; }
        internal int Find(Guid id) => id == Guid.Empty ? -1 : Array.IndexOf(operations,id);
        internal int Acquire(Guid id)
        {
            if (id == Guid.Empty || Find(id) >= 0) return -1;
            var index = Array.IndexOf(operations,Guid.Empty);
            if (index >= 0) operations[index] = id;
            return index;
        }
        internal void Release(Guid id)
        {
            var index = Find(id);
            if (index >= 0) operations[index] = Guid.Empty;
        }
    }

    internal sealed class SfxGain
    {
        internal float Value { get; private set; }
        private float target, rate;
        internal void To(float value, float seconds)
        {
            target = value;
            rate = seconds > 0 ? Math.Abs(target-Value)/seconds : float.MaxValue;
        }
        internal float Tick(float seconds)
        {
            var step = Math.Max(0,seconds)*rate;
            Value = Value < target ? Math.Min(target,Value+step) : Math.Max(target,Value-step);
            return Value;
        }
        internal void Clear() { Value = target = rate = 0; }
    }

    internal static class RecallAudioTiming
    {
        internal const float QuietStart = 0.25f, QuietEnd = 0.70f, QuietFade = 0.04f;
        internal static float Climax(float length) => Math.Max(0,length-0.12f);
        internal static float Offset(float length, float remaining) => Math.Max(0,Climax(length)-Math.Max(0.06f,remaining));
        internal static bool NeedsBed(float length, float remaining) => remaining > Climax(length)-QuietStart;
        internal static float BedGain(float position) => Math.Max(0,Math.Min(1,
            Math.Min((position-QuietStart)/QuietFade,(QuietEnd-position)/QuietFade)));
    }
}
