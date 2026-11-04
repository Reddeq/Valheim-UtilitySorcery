namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamInteriorProfile
    {
        // Uses the saved room catalog, including generator 1–3 layouts; no new save field.
        internal static string EnvironmentName(DreamFloorLayout layout) => layout.kind == DreamFloorKind.Arena ? null
            : DreamFloorPlanner.Definition(layout.rooms[0].room).theme == Room.Theme.SunkenCrypt ? "SunkenCrypt" : "Crypt";
    }
}
