using System;
using System.Reflection;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Valheim 1.0.30 renamed SoftReference<T>.Name to name. Do not bind
    // either getter in IL: a DLL built against one version must also load on the other.
    internal static class SoftReferenceName<TReference>
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly PropertyInfo NameProperty = Find("name") ?? Find("Name");

        private static PropertyInfo Find(string name)
        {
            var property = typeof(TReference).GetProperty(name, Flags);
            return property != null && property.PropertyType == typeof(string)
                && property.GetGetMethod(true) != null && property.GetIndexParameters().Length == 0
                ? property : null;
        }

        internal static string Get(TReference reference)
        {
            if (NameProperty == null)
                throw new MissingMemberException(typeof(TReference).FullName, "name/Name");
            return (string)NameProperty.GetValue(reference);
        }
    }
}
