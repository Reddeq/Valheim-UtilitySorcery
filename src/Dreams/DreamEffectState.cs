using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using HarmonyLib;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamEffectState
    {
        // Native effects (poison, burning, regeneration, etc.) keep their remaining
        // damage and tick timers in scalar fields, not just m_time/m_ttl.
        internal static List<DreamScalar> Capture(StatusEffect effect)
        {
            var result = new List<DreamScalar>();
            foreach (var field in Fields(effect.GetType()))
            {
                var value = field.GetValue(effect); Validate(value);
                result.Add(new DreamScalar { owner = field.DeclaringType.FullName, name = field.Name,
                    value = Convert.ToString(value, CultureInfo.InvariantCulture) });
            }
            return result;
        }
        internal static void Restore(StatusEffect effect, List<DreamScalar> data)
        {
            if (data == null) throw new FormatException("Missing dream effect runtime fields.");
            foreach (var state in data)
            {
                var field = Fields(effect.GetType()).Find(f => f.DeclaringType.FullName == state.owner && f.Name == state.name);
                if (field == null) throw new FormatException("Dream effect schema changed: " + state.owner + "." + state.name);
                var value = field.FieldType.IsEnum ? Enum.Parse(field.FieldType, state.value) : Convert.ChangeType(state.value, field.FieldType, CultureInfo.InvariantCulture);
                Validate(value);
                field.SetValue(effect, value);
            }
        }
        private static readonly Dictionary<Type, List<FieldInfo>> Cached = new Dictionary<Type, List<FieldInfo>>();
        private static void Validate(object value)
        {
            if (value is float f && !DreamPoint.FiniteValue(f) || value is double d && (double.IsNaN(d) || double.IsInfinity(d)))
                throw new FormatException("Nonfinite dream effect field.");
        }
        private static List<FieldInfo> Fields(Type type)
        {
            if (Cached.TryGetValue(type, out var result)) return result;
            result = new List<FieldInfo>();
            for (var current = type; current != null && typeof(StatusEffect).IsAssignableFrom(current); current = current.BaseType)
                foreach (var field in AccessTools.GetDeclaredFields(current))
                    if (!field.IsStatic && !field.IsInitOnly && (field.FieldType.IsPrimitive || field.FieldType.IsEnum || field.FieldType == typeof(string))) result.Add(field);
            Cached[type] = result; return result;
        }
    }
}
