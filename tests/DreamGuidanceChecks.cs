using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamGuidanceChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var state=new DreamGuidanceLight.FadeState();
        state.Advance(-1,1);check(state.Current==-1 && state.Fade==0,"No route keeps the guidance dark");
        state.Advance(2,.2f);check(state.Current==2 && Math.Abs(state.Fade-.5f)<.0001f,"A route fades in over 0.4 seconds");
        state.Advance(2,.2f);check(state.Fade==1,"The active cue reaches full intensity without overshoot");
        state.Advance(3,.2f);check(state.Current==2 && Math.Abs(state.Fade-.5f)<.0001f,"A new target first fades out at the old doorway");
        state.Advance(2,.1f);check(state.Current==2 && Math.Abs(state.Fade-.75f)<.0001f,"Returning to the current target reverses its fade without relocating");
        state.Advance(3,.3f);check(state.Current==3 && state.Fade<.0001f,"The cue relocates only when dark");
        state.Advance(3,1);state.Advance(4,.6f);
        check(state.Current==4 && Math.Abs(state.Fade-.5f)<.0001f,"A long frame consumes fade-out time before fading in at the new target");
        state.Advance(-1,1);check(state.Current==-1 && state.Fade==0,"Losing the route fades the cue out completely");
        state.Advance(2,0);state.Advance(2,float.NaN);state.Advance(2,-1);
        check(state.Current==-1 && state.Fade==0,"Invalid or zero time cannot advance the light");
        foreach(int turn in new[]{0,1,2,3})
        {
            var center=DreamFloorPlanner.P(4,6,8);var normal=DreamFloorPlanner.Direction(turn);
            var a=DreamGuidanceLight.Position(center,3,normal,true);var b=DreamGuidanceLight.Position(center,3,normal,false);
            check(Math.Abs(a.y-4.9f)<.0001f && Math.Abs(b.y-4.9f)<.0001f
                && Math.Abs((a.x-center.x)*normal.x+(a.z-center.z)*normal.z-.25f)<.0001f
                && Math.Abs((b.x-center.x)*normal.x+(b.z-center.z)*normal.z+.25f)<.0001f,
                "The light sits above the threshold and inside the destination side, rotation="+turn);
        }
        using var assembly=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var light=assembly.MainModule.Types.Single(t=>t.Name=="DreamGuidanceLight");
        var calls=light.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(calls.OfType<GenericInstanceMethod>().Count(m=>m.Name=="AddComponent" && m.GenericArguments.Any(t=>t.Name=="Light"))==1,
            "A guidance owner creates one reusable light");
        var tick=light.Methods.Single(m=>m.Name=="Tick").Body.Instructions;
        check(!tick.Select(i=>i.Operand).OfType<MethodReference>().Any(m=>m.Name=="AddComponent" || m.Name=="Instantiate" || m.DeclaringType.Name=="Physics"),
            "Guidance updates do not create lights or scan physics");
        var effects=assembly.MainModule.Types.Single(t=>t.Name=="DreamNavigationEffects");
        check(effects.Methods.Single(m=>m.Name=="Dispose").Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>()
            .Any(m=>m.DeclaringType.Name=="DreamGuidanceLight" && m.Name=="Dispose"),"Floor teardown releases its guidance owner");
    }
}
