using System;
using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamPreparationChecks
{
    internal static void Run(Action<bool,string> check)
    {
        using var assembly=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        IEnumerable<TypeDefinition> Nested(TypeDefinition type)=>new[]{type}.Concat(type.NestedTypes.SelectMany(Nested));
        var types=assembly.MainModule.Types.SelectMany(Nested).ToArray();
        MethodDefinition Implementation(MethodDefinition method)
        {
            var iterator = method.CustomAttributes.SingleOrDefault(a=>a.AttributeType.Name=="IteratorStateMachineAttribute");
            return iterator == null ? method : ((TypeReference)iterator.ConstructorArguments[0].Value).Resolve().Methods.Single(m=>m.Name=="MoveNext");
        }
        MethodReference[] Calls(MethodDefinition method)=>Implementation(method).HasBody?Implementation(method).Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray():Array.Empty<MethodReference>();
        var room=types.Single(t=>t.Name=="DreamRoom");
        var content=types.Single(t=>t.Name=="DreamContentPlacement");
        var runtime=Nested(room).Concat(Nested(content)).SelectMany(t=>t.Methods).SelectMany(Calls).ToArray();
        check(!runtime.Any(m=>m.DeclaringType.Name=="DreamFloorTraversal" || m.DeclaringType.Name=="DreamTraversalGrid"
            || m.DeclaringType.Name=="DreamEndCaps" && m.Name=="Validate"),"Dungeon preparation and content never call physical flood/cap diagnostics, even in diagnostic builds");
        var update=Calls(room.Methods.Single(m=>m.Name=="Update"));
        check(update.Any(m=>m.DeclaringType.Name=="DreamFloorPlanner" && m.Name=="Validate"),"Loaded dungeon layouts still pass strict mathematical validation");
        var prepare=Implementation(room.Methods.Single(m=>m.Name=="PrepareDungeon"));var calls=Calls(prepare).Select(m=>m.Name).ToArray();
        check(Array.IndexOf(calls,"BuildGeometry")<Array.IndexOf(calls,"SyncTransforms") && Array.IndexOf(calls,"SyncTransforms")<Array.IndexOf(calls,"set_Ready")
            && !calls.Contains("RequireColliders") && calls.Contains("get_Exhausted") && calls.Contains("MoveNext")
            && Nested(room).SelectMany(t=>t.Methods).Any(m=>m.HasBody && m.Body.ExceptionHandlers.Any(h=>h.HandlerType==Mono.Cecil.Cil.ExceptionHandlerType.Finally)),"Ready follows staged construction and one physics synchronization, with failure cleanup and no full collider scan");
        check(Array.IndexOf(calls,"Prepare")<Array.IndexOf(calls,"set_Ready") && Array.IndexOf(calls,"HasNewerLoaded")<Array.IndexOf(calls,"set_Ready"),
            "Previous floor is hidden only after all new dungeon preparation succeeds and staleness is checked");
        check(calls.Contains("IsValid") && calls.Contains("GetString") && calls.Contains("get_PreparedRevision"),
            "Staged dungeon acceptance rechecks root validity and unchanged run/layout/revision after all yields");
        var catalog=types.Single(t=>t.Name=="DreamRoomCatalog");
        check(!Calls(catalog.Methods.Single(m=>m.Name=="Instantiate")).Any(m=>m.Name=="RequireColliders")
            && Calls(catalog.Methods.Single(m=>m.Name=="Poll")).Any(m=>m.Name=="RequireColliders")
            && Calls(catalog.Methods.Single(m=>m.Name=="Poll")).Any(m=>m.Name=="set_FailureReason")
            && update.Any(m=>m.Name=="get_FailureReason"),"Templates validate collision assets once; missing templates and catalog errors still fail the transition");
        var teleport=types.Single(t=>t.Name=="DreamTeleportService");
        var readiness=Calls(teleport.Methods.Single(m=>m.Name=="CheckReadiness")).Select(m=>m.Name).ToArray();
        check(new[]{"IsAreaReady","get_Ready","get_FailureReason","GetBool","GetString","GetInt","Raycast","Clear"}.All(readiness.Contains)
            && !readiness.Contains("OverlapBox") && !readiness.Contains("GetComponentsInChildren"),
            "Teleport requires a matching complete Ready floor, owned support and a free spawn capsule without full geometry queries");
        var gate=Calls(teleport.Methods.Single(m=>m.Name=="Gate")).Select(m=>m.Name).ToArray();
        check(gate.Contains("Ready") && gate.Contains("Invoke"),"Native teleport timer remains gated by readiness while transition protection is held");
        check(Calls(teleport.Methods.Single(m=>m.Name=="Clear")).Any(m=>m.Name=="Body"),"Spawn clearance uses the actual player capsule dimensions");
        var manager=types.Single(t=>t.Name=="DreamRunManager");
        check(manager.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand is MethodReference m && m.Name=="Ready" && m.Parameters.Count==1),
            "Transition completion can force a fresh readiness check before releasing protection");
        check(types.Any(t=>t.Name=="DreamArenaTraversal") && runtime.Any(m=>m.DeclaringType.Name=="DreamArenaTraversal" && m.Name=="Validate"),
            "Arena retains its own mandatory physical validation");
#if DREAM_DIAGNOSTICS
        check(new[]{"DreamFloorTraversal","DreamTraversalGrid","DreamProfilingBench"}.All(n=>types.Any(t=>t.Name==n)),"Explicit diagnostic build retains the native traversal tools");
#else
        check(!types.Any(t=>new[]{"DreamFloorTraversal","DreamTraversalGrid","DreamProfilingBench","DreamTraversalReference"}.Contains(t.Name))
            && !types.Single(t=>t.Name=="DreamEndCaps").Methods.Any(m=>m.Name=="Validate" || m.Name=="Samples" || m.Name=="CapsuleSamples"),
            "Release contains no dungeon physics diagnostics, grid, reference traversal or probe helpers");
#endif
        var layout=DreamFloorPlanner.Generate(294140637,2);
        var pending=DreamLootPlanner.Generate(layout);pending.placed=true;
        var run=new DreamRun{layout=layout,content=pending};var before=DreamCodec.Encode(run);
        DreamContentPlacement.Resolve(run);
        check(before==DreamCodec.Encode(run),"Already placed historical content is never moved or regenerated");
        foreach(var index in Enumerable.Range(0,layout.rooms.Count).Where(i=>DreamFloorPlanner.Definition(layout.rooms[i].room).kind==DreamRoomKind.Room))
        {
            var candidates=DreamContentPlacement.Candidates(layout,index).ToArray();
            check(candidates.Length<=121*DreamFloorPlanner.Definition(layout.rooms[index].room).ports.Select(p=>p.point.y).Distinct().Count()
                && candidates.All(p=>DreamContentPlacement.Allowed(layout,index,p)),"Local content candidates are bounded and preserve portal/exit exclusions: room="+index);
        }
    }
}
