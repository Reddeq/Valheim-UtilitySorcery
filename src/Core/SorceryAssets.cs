namespace ReddeqsUtilitySorcery.Core
{
    public static class SorceryAudioIds
    {
        public const string AbilityError = "ability_error";
        public const string AbilitySwitch = "ability_switch";
        public const string TelekinesisGrab = "telekinesis_grab";
        public const string TelekinesisThrow = "telekinesis_throw";
        public const string TelekinesisRelease = "telekinesis_release";
        public const string TelekinesisLoop = "telekinesis_loop";
        public const string Impulse = "impulse";
        public const string RecallFlight = "recall_flight";
        public const string RecallCatch = "recall_catch";
        public const string QuickThrowPrepare = "quick_throw_prepare";
        public const string QuickThrowLaunch = "quick_throw_launch";
        public const string ShiftCast = "shift_cast";
        public const string ClairvoyanceActivate = "clairvoyance_activate";
        public const string ClairvoyanceDeactivate = "clairvoyance_deactivate";
        public const string TranceAmbient = "trance_ambient";
        internal const string TranceRuneClick = "trance_rune_click";
        public const string RunicDeerAmbient = "runic_deer_ambient";
        public const string RunicDeerShift = "runic_deer_shift";
        public const string RunicBearAmbient = "runic_bear_ambient";
        public const string RunicBearCastStart = "runic_bear_cast_start";
        public const string RunicBearCastHold = "runic_bear_cast_hold";
        public const string RunicBearLaunch = "runic_bear_launch";
        public const string RunicBearHit = "runic_bear_hit";
    }

    public static class SorceryAssets
    {
        public static class Audio
        {
            public const string AbilityError = "ReddeqsUtilitySorcery.Assets.error.wav";
            public const string AbilitySwitch = "ReddeqsUtilitySorcery.Assets.rune_change.wav";
            // Retired resource names are retained for compatibility; no longer embedded or played.
            public const string TelekinesisGrab = "ReddeqsUtilitySorcery.Assets.telekinesis_grab.wav";
            public const string TelekinesisThrow = "ReddeqsUtilitySorcery.Assets.telekinesis_throw_last.wav";
            public const string TelekinesisLoop = "ReddeqsUtilitySorcery.Assets.telekinesis_loop.wav";
            public const string Impulse = "ReddeqsUtilitySorcery.Assets.impulse.wav";
            public const string Recall = "ReddeqsUtilitySorcery.Assets.recall.wav";
            public const string RecallCatch = "ReddeqsUtilitySorcery.Assets.recall_catch.wav";
            public const string Shift = "ReddeqsUtilitySorcery.Assets.shift.wav";
            public const string ClairvoyanceActivate = "ReddeqsUtilitySorcery.Assets.clairvoyance_activate.wav";
            public const string ClairvoyanceDeactivate = "ReddeqsUtilitySorcery.Assets.clairvoyance_deactivate.wav";
            internal const string OffensiveShiftAim = "ReddeqsUtilitySorcery.Assets.offensive_shift_aim.wav";
            public const string TranceAmbient = "ReddeqsUtilitySorcery.Assets.trance_ambient.wav";
            internal const string TranceRuneClick = "ReddeqsUtilitySorcery.Assets.trance_rune_click.wav";
            public const string RunicBearAmbient = "ReddeqsUtilitySorcery.Assets.runic_bear_ambient.wav";
            public const string RunicDeerAmbient = "ReddeqsUtilitySorcery.Assets.runic_deer_ambient.wav";
            // Optional original recording; the registry already provides a fallback when absent.
            public const string RunicDeerShift = "ReddeqsUtilitySorcery.Assets.runic_deer_shift.wav";
        }
        public static class Textures
        {
            public const string TelekinesisRune = "ReddeqsUtilitySorcery.Assets.telekinesis.png";
            public const string ClairvoyanceRune = "ReddeqsUtilitySorcery.Assets.clairvoyance.png";
            public const string ShiftRune = "ReddeqsUtilitySorcery.Assets.shift.png";
            public const string SorcerersMarkRune = "ReddeqsUtilitySorcery.Assets.sorcerers_mark_t1.png";
        }
        public static class Modifiers
        {
            public const string CatsEye = "cats_eye.png";
            public const string Impulse = "impulse.png";
            public const string Recall = "recall.png";
            public const string QuickThrow = "quick_throw.png";
            public const string Afterimage = "afterimage.png";
            public const string Suspension = "suspension.png";
            public const string Push = "push.png";
            public const string Pull = "pull.png";
            public const string AirShift = "air_shift.png";
            public const string ActiveDefensiveShift = "active_defensive_shift.png";
            public const string PassiveDefensiveShift = "passive_defensive_shift.png";
            public const string OffensiveShift = "offensive_shift.png";
        }
        // Modifier identity is lowerCamelCase; its asset name is a separate namespace.
        public static string ModifierTextureFile(string id)
        {
            switch (id)
            {
                case ModifierIds.CatsEye: return Modifiers.CatsEye;
                case ModifierIds.Impulse: return Modifiers.Impulse;
                case ModifierIds.Recall: return Modifiers.Recall;
                case ModifierIds.QuickThrow: return Modifiers.QuickThrow;
                case ModifierIds.Afterimage: return Modifiers.Afterimage;
                case ModifierIds.Suspension: return Modifiers.Suspension;
                case ModifierIds.Push: return Modifiers.Push;
                case ModifierIds.Pull: return Modifiers.Pull;
                case ModifierIds.AirShift: return Modifiers.AirShift;
                case ModifierIds.ActiveDefensiveShift: return Modifiers.ActiveDefensiveShift;
                case ModifierIds.PassiveDefensiveShift: return Modifiers.PassiveDefensiveShift;
                case ModifierIds.OffensiveShift: return Modifiers.OffensiveShift;
                default: return id + ".png";
            }
        }
    }
}
