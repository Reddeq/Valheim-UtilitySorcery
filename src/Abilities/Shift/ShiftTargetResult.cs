using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Shift
{
    public enum ShiftDestinationType { None, Surface, Air }
    public enum ShiftFailure { Unspecified, None, NoSurface, BlockedPath, OutOfRange, NoClearance, InvalidPlayer, NoCamera, InvalidSupport, AreaNotReady }

    public readonly struct ShiftTargetResult
    {
        public bool Success { get; }
        public Vector3 Destination { get; }
        public ShiftDestinationType DestinationType { get; }
        public ShiftFailure FailureReason { get; }
        private ShiftTargetResult(bool success, Vector3 destination, ShiftDestinationType type, ShiftFailure failure)
        {
            Success = success;
            Destination = destination;
            DestinationType = type;
            FailureReason = failure;
        }
        public static ShiftTargetResult Found(Vector3 destination, ShiftDestinationType type) =>
            new ShiftTargetResult(true, destination, type, ShiftFailure.None);
        public static ShiftTargetResult Failed(ShiftFailure failure) =>
            new ShiftTargetResult(false, default, ShiftDestinationType.None, failure);
    }
}
