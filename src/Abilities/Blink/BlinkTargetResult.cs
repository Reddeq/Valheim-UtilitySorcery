using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Blink
{
    public enum BlinkDestinationType { None, Surface, Air }
    public enum BlinkFailure { Unspecified, None, NoSurface, BlockedPath, OutOfRange, NoClearance, InvalidPlayer, NoCamera, InvalidSupport, AreaNotReady }

    public readonly struct BlinkTargetResult
    {
        public bool Success { get; }
        public Vector3 Destination { get; }
        public BlinkDestinationType DestinationType { get; }
        public BlinkFailure FailureReason { get; }
        private BlinkTargetResult(bool success, Vector3 destination, BlinkDestinationType type, BlinkFailure failure)
        {
            Success = success;
            Destination = destination;
            DestinationType = type;
            FailureReason = failure;
        }
        public static BlinkTargetResult Found(Vector3 destination, BlinkDestinationType type) =>
            new BlinkTargetResult(true, destination, type, BlinkFailure.None);
        public static BlinkTargetResult Failed(BlinkFailure failure) =>
            new BlinkTargetResult(false, default, BlinkDestinationType.None, failure);
    }
}
