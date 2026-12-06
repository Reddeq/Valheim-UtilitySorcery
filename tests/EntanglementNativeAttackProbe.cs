using System;
using System.Linq;
using Mono.Cecil;

internal static class EntanglementNativeAttackProbe
{
    // Diagnostic only. Read the actual installed game assembly, not API stubs.
    // The resulting CI log is the evidence for designing a detached Attack
    // execution adapter. Do not initialize a Unity character in FrameworkChecks.
    internal static void Run(Action<bool, string> check)
    {
        using var module = ModuleDefinition.ReadModule(typeof(Attack).Assembly.Location);
        var attack = module.GetType(typeof(Attack).FullName);
        var humanoid = module.GetType(typeof(Humanoid).FullName);
        var visual = module.GetType(typeof(VisEquipment).FullName);
        check(attack != null && humanoid != null && visual != null, "Entanglement native attack and visual metadata can be inspected");
        foreach (var name in new[] { "Start", "Update", "OnAttackTrigger", "DoMeleeAttack", "DoAreaAttack", "Stop" })
            check(attack.Methods.Any(m => m.Name == name && m.HasBody),
                "Entanglement actual native Attack." + name + " implementation is available");
        check(ReddeqsUtilitySorcery.Abilities.Entanglement.EntanglementNativeMelee.NativeContractAvailable,
            "Entanglement detached melee method and field contracts match the real game assembly");
        var melee = attack.Methods.Single(m => m.Name == "DoMeleeAttack" && m.Parameters.Count == 0);
        var instructions = melee.Body.Instructions;
        check(instructions.Count(i => i.Operand is MethodReference call && call.Name == "get_transform"
            && i.Previous?.Operand is FieldReference field && field.Name == "m_character") == 4,
            "Entanglement geometry patch targets exactly four verified native attacker transforms");
        Dump(attack, "Start", "Update", "OnAttackTrigger", "DoMeleeAttack", "DoAreaAttack", "Stop", "Clone",
            "GetAttackOrigin", "GetMeleeAttackDir", "GetAttackDir", "UseAmmo", "HaveAmmo", "OnTrailStart");
        Dump(humanoid, "StartAttack", "UpdateAttack", "OnAttackTrigger", "IsInAttack", "InAttack", "EquipItem", "UnequipItem");
        Dump(visual, "SetRightItem", "SetLeftItem", "AttachItem", "UpdateEquipmentVisuals");
        var animEvent = module.GetType(typeof(CharacterAnimEvent).FullName);
        System.Console.WriteLine("[Entanglement/native] Animation event methods: " + string.Join(", ", animEvent.Methods.Select(m => m.FullName)));
        Dump(animEvent, animEvent.Methods.Where(m => m.HasBody).Select(m => m.Name).ToArray());
    }

    private static void Dump(TypeDefinition type, params string[] names)
    {
        System.Console.WriteLine("[Entanglement/native] TYPE " + type.FullName);
        foreach (var field in type.Fields.Where(f => !f.IsStatic
            && (type.Name == "Attack" || f.Name.IndexOf("attack", StringComparison.OrdinalIgnoreCase) >= 0
                || f.Name.IndexOf("right", StringComparison.OrdinalIgnoreCase) >= 0
                || f.Name.IndexOf("anim", StringComparison.OrdinalIgnoreCase) >= 0)))
            System.Console.WriteLine("[Entanglement/native] FIELD " + field.FullName);
        foreach (var method in type.Methods.Where(m => names.Contains(m.Name) && m.HasBody))
        {
            System.Console.WriteLine("[Entanglement/native] METHOD " + method.FullName);
            // Full IL for the entry/trigger methods shows control flow, resource
            // consumption and when native hit detection is called. For the long
            // damage routines retain the ordered calls and field accesses.
            var full = type.Name == "Attack" && (method.Name == "Start" || method.Name == "Update"
                || method.Name == "OnAttackTrigger" || method.Name == "Stop");
            foreach (var instruction in method.Body.Instructions)
                if (full || instruction.Operand is MethodReference || instruction.Operand is FieldReference)
                    System.Console.WriteLine("[Entanglement/native] " + instruction);
        }
    }
}
