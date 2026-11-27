using System;
using System.Reflection;

namespace ReddeqsUtilitySorcery.Progression
{
    // Valheim builds differ in their location metadata layout. Resolve the
    // actual runtime fields/properties rather than emitting a call to a
    // reference-assembly-only SoftReference.Name getter or hash registry.
    internal static class OdinLocationIdentity
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static object Read(object target, string name)
        {
            if (target == null) return null;
            try
            {
                var type = target.GetType();
                var field = type.GetField(name, Flags);
                if (field != null) return field.GetValue(target);
                var property = type.GetProperty(name, Flags);
                return property != null && property.GetIndexParameters().Length == 0
                    ? property.GetValue(target, null) : null;
            }
            catch (Exception) { return null; }
        }

        private static string Text(object target, string member)
        {
            var value = Read(target, member) as string;
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        internal static string Name(object location)
        {
            // Newer ZoneLocation definitions expose the prefab name directly.
            var name = Text(location, "m_prefabName");
            if (name != null) return name;
            var prefab = Read(location, "m_prefab");
            return Text(prefab, "m_name") ?? Text(prefab, "Name")
                ?? Text(location, "m_name");
        }

        internal static bool IsStoneCircle(string name) =>
            string.Equals(name, OdinCircleSelection.LocationName, StringComparison.Ordinal);
    }
}
