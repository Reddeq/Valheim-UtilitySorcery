namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamAmbientProfile
    {
        // Runtime preset mapping; deliberately adds nothing to saved arena layouts.
        internal static string EnvironmentName(DreamFloorLayout layout) => layout == null ? null
            : layout.kind != DreamFloorKind.Arena ? DreamInteriorProfile.EnvironmentName(layout)
            : layout.arena?.preset == "misty-meadow" ? "Misty" : "";
        internal static string EventList(string profile) => profile == "Crypt" || profile == "SunkenCrypt" ? profile : "";
    }
}
