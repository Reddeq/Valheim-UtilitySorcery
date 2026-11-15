using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamLoadingChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const string run="0123456789abcdef0123456789abcdef", other="1123456789abcdef0123456789abcdef";
        DreamCombatState.Clear();
        check(!DreamCombatState.Enabled(run,1,1),"Geometry and saved Active state cannot grant combat in a fresh session");
        check(DreamCombatState.Apply(run,1,1,1,true) && DreamCombatState.Enabled(run,1,1),"Authoritative release acknowledgement enables the exact floor");
        check(!DreamCombatState.Enabled(other,1,1) && !DreamCombatState.Enabled(run,2,2),"Grants cannot cross runs, floors or revisions");
        DreamCombatState.Apply(run,1,1,2,false);
        check(!DreamCombatState.Apply(run,1,1,1,true) && !DreamCombatState.Apply(run,1,1,2,true)
            && !DreamCombatState.Enabled(run,1,1),"Delayed and duplicate enables cannot undo suspend or exit");
        DreamCombatState.Apply(other,1,1,3,true);
        DreamCombatState.Apply(run,2,2,4,true);
        check(!DreamCombatState.Enabled(run,1,1) && DreamCombatState.Enabled(other,1,1),"New floors invalidate old grants and preserve independent runs");
        DreamCombatState.Clear();
        check(!DreamCombatState.Enabled(run,2,2),"World reset and reconnect require a fresh server grant");

        DreamLayoutValidationCache.Clear();
        var layout=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v12").layout;
        var encoded=DreamCodec.Encode(layout);
        DreamFloorPlanner.Validate(layout); DreamFloorPlanner.Validate(DreamCodec.Copy(layout));
        check(DreamLayoutValidationCache.Count==1 && DreamLayoutValidationCache.Contains(encoded),"Identical detached layouts reuse one strict validation");
        var corrupted=DreamCodec.Copy(layout); corrupted.rooms[1].parent=1;
        bool rejected=false;
        try { DreamFloorPlanner.Validate(corrupted); } catch(InvalidDataException) { rejected=true; }
        check(rejected && DreamLayoutValidationCache.Count==1,"Nested mutation of a cached layout is rejected and never cached");
        for(int i=0;i<DreamLayoutValidationCache.Capacity;i++) DreamLayoutValidationCache.Remember("eviction-test-"+i);
        check(DreamLayoutValidationCache.Count==DreamLayoutValidationCache.Capacity && !DreamLayoutValidationCache.Contains(encoded),"Layout cache is bounded and evicts old contents");
        DreamLayoutValidationCache.Clear();

        for (int version=8;version<=12;version++)
        {
            var saved=DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v"+version);
            var before=DreamCodec.Encode(saved);
            DreamPersistence.ValidateRun(saved); DreamPersistence.ValidateRun(DreamCodec.Copy(saved));
            check(DreamCodec.Encode(saved)==before,"Repeated validation preserves every saved field for generator "+version);
        }
        var large=Enumerable.Range(0,128).Select(seed=>DreamFloorPlanner.Generate(seed,2)).First(l=>l.rooms.Count>=30);
        DreamFloorPlanner.Validate(large);
        check(DreamCodec.Encode(large)==DreamCodec.Encode(DreamCodec.Copy(large)),"Large generator 13 layout remains compatible: rooms="+large.rooms.Count);

        using var mod=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var manager=mod.MainModule.Types.Single(t=>t.Name=="DreamRunManager");
        MethodReference[] Calls(MethodDefinition method)=>method.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        var update=Calls(manager.Methods.Single(m=>m.Name=="Update"));
        check(Array.FindIndex(update,m=>m.Name=="Poll")<Array.FindIndex(update,m=>m.Name=="IsDedicated"),"Catalog is polled every frame on dedicated servers as well as clients");
        var receive=manager.Methods.Single(m=>m.Name=="Receive");
        var instructions=receive.Body.Instructions;
        var failure = receive.Body.ExceptionHandlers.Single(h => h.CatchType?.FullName == "System.Exception"
            && instructions.SkipWhile(i => i != h.HandlerStart).TakeWhile(i => i != h.HandlerEnd)
                .Any(i => Equals(i.Operand, "[DreamRun] Response failed; retaining recovery checkpoint: ")));
        var recovery = instructions.SkipWhile(i => i != failure.HandlerStart).TakeWhile(i => i != failure.HandlerEnd).ToArray();
        var recoveryCalls = recovery.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(recoveryCalls.Any(m => m.Name == "SuspendAndReturn") && recoveryCalls.Any(m => m.Name == "get_Current" && m.DeclaringType.Name == "DreamCharacterContext")
            && recovery.Any(i => i.Operand is FieldReference f && f.Name == "returning")
            && recovery.Any(i => i.Operand is FieldReference f && f.Name == "InFlight"),
            "Failed responses retain normal context recovery and only release a character before installation and teleport");
        check(new[] { "Stop", "ClearRequest", "RestoreDescent", "Release", "Request" }.All(name => recoveryCalls.Any(m => m.Name == name))
            && recovery.Any(i => Equals(i.Operand, "suspend")) && !recoveryCalls.Any(m => m.Name == "Store" || m.Name == "Checkpoint"),
            "Pre-entry failure releases movement/bed/fade and requests server suspension without overwriting the last checkpoint");
        var combatReady=instructions.Single(i=>Equals(i.Operand,"combatReady"));
        check(instructions.TakeWhile(i=>i!=combatReady).Any(i=>i.Operand is MethodReference m && m.Name=="Release")
            && instructions.Any(i=>Equals(i.Operand,"combat")),"Control release precedes combatReady and authenticated broadcast handling is present");
        var server=mod.MainModule.Types.Single(t=>t.Name=="DreamRunServer");
        var serverReceive=Calls(server.Methods.Single(m=>m.Name=="Receive"));
        check(new[]{"Identity","IsRoot","HasRoot","AtEntry","SetCombat"}.All(n=>serverReceive.Any(m=>m.Name==n)),"Server combat admission retains identity, root and entry-position checks");
        var serverCode = server.Methods.Single(m => m.Name == "Receive").Body.Instructions;
        var networkWait = serverCode.Single(i => Equals(i.Operand, "[DreamRun] Ready waiting for network entry position; run="));
        var waitExit = serverCode.SkipWhile(i => i != networkWait).First(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Leave
            || i.OpCode.Code == Mono.Cecil.Cil.Code.Leave_S || i.OpCode.Code == Mono.Cecil.Cil.Code.Ret);
        var waitCode = serverCode.SkipWhile(i => i != networkWait).TakeWhile(i => i != waitExit).ToArray();
        check(!waitCode.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.Name == "Reply" || m.Name == "Transaction" || m.Name == "SetCombat"),
            "A valid ready checkpoint with a stale network position remains pending without an error response, commit or combat grant");
        var readyChecks = serverCode.TakeWhile(i => i != networkWait).Where(i => i.Operand is MethodReference m && m.Name == "AtEntry").ToArray();
        check(readyChecks.Length == 2 && serverCode.SkipWhile(i => i != readyChecks[0]).TakeWhile(i => i != readyChecks[1])
            .Any(i => i.Operand is MethodReference m && m.Name == "Reply"),
            "Checkpoint-position mismatch still rejects immediately before the separate network-position retry gate");
        check(serverCode.TakeWhile(i => i != networkWait).Any(i => i.Operand is FieldReference f && f.Name == "nextEntryDiagnostic")
            && serverCode.TakeWhile(i => i != networkWait).Any(i => i.Operand is float seconds && seconds == 5),
            "Network-position wait diagnostics are throttled instead of logging every ready retry");
        var suspend=Calls(server.Methods.Single(m=>m.Name=="Suspend"));
        check(Array.FindIndex(suspend,m=>m.Name=="SetCombat")<Array.FindIndex(suspend,m=>m.Name=="Transaction"),"Server revokes combat before snapshot, rollback or unload");
        var runtime=mod.MainModule.Types.Single(t=>t.Name=="DreamEnemyRuntime");
        check(Calls(runtime.Methods.Single(m=>m.Name=="CanFight")).Any(m=>m.Name=="CombatEnabled")
            && Calls(runtime.Methods.Single(m=>m.Name=="CanFight")).Any(m=>m.Name=="EnemyGeometryReady"),"AI readiness requires both geometry and server combat permission");
        var damage=runtime.NestedTypes.Single(t=>t.Name=="Damage");
        check(Calls(damage.Methods.Single(m=>m.Name=="Prefix")).Any(m=>m.Name=="ProtectsFromDamage"),"Routed damage also checks server-side transition protection");
        check(Calls(runtime.Methods.Single(m=>m.Name=="AllowsDamage")).Any(m=>m.Name=="GetZDO"),"Damage can resolve the native attacker ZDO without a loaded Character");
        using var game=AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        foreach(var target in new[]{("Character","CustomFixedUpdate","System.Void"),("Character","AddRootMotion","System.Void"),
            ("Humanoid","CustomFixedUpdate","System.Void"),("Humanoid","OnAttackTrigger","System.Void"),
            ("Humanoid","StartAttack","System.Boolean"),("MonsterAI","UpdateAI","System.Boolean")})
            check(game.MainModule.Types.Single(t=>t.Name==target.Item1).Methods.Single(m=>m.Name==target.Item2).ReturnType.FullName==target.Item3,
                "Installed native combat gate signature: "+target.Item1+"."+target.Item2);
        var guard=mod.MainModule.Types.Single(t=>t.Name=="DreamEnemyGuard");
        check(!guard.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>()
            .Any(m=>m.Name.Contains("Health") && m.Name!="GetHealth" || m.Name.Contains("Death") || m.Name=="Destroy"),"Holding enemies changes neither health, death state nor persistence");
    }

    internal static void Cost()
    {
        // Pure mathematical work only. Neither Unity loading nor transition latency.
        var baseline=(Action<DreamFloorLayout,int>)typeof(DreamFloorPlanner).GetMethod("ValidateCore",BindingFlags.Static|BindingFlags.NonPublic)
            .CreateDelegate(typeof(Action<DreamFloorLayout,int>));
        double Measure(Action action) {var clock=Stopwatch.StartNew();for(int i=0;i<100;i++)action();return clock.Elapsed.TotalMilliseconds;}
        var large=Enumerable.Range(0,128).Select(seed=>DreamFloorPlanner.Generate(seed,2)).First(l=>l.rooms.Count>=30);
        foreach(var layout in new[]{DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v12").layout,large})
        {
            Action before=()=>baseline(layout,DreamFloorPlanner.MaximumExpandedRooms);
            Action after=()=>DreamFloorPlanner.Validate(layout);
            for(int i=0;i<10;i++){before();after();}
            for(int repeat=0;repeat<3;repeat++)
            {
                double a,b;
                if(repeat%2==0){a=Measure(before);b=Measure(after);}else{b=Measure(after);a=Measure(before);}
                System.Console.WriteLine("LAYOUT_VALIDATION count=100 rooms="+layout.rooms.Count+" repeat="+repeat+" baseline_ms="+a.ToString("0.###")+" cached_ms="+b.ToString("0.###"));
            }
        }
    }
}
