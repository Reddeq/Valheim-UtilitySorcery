using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamVeilChecks
{
    internal static void Run(Action<bool,string> check)
    {
        DreamVeilCloudChecks.Run(check);
        var settings=new DreamVeilSettings();settings.Validate();
        using(var stream=new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(DreamVeilSettings)).WriteObject(stream,settings);stream.Position=0;
            var read=DreamVeilSettings.Read(stream);
            check(read.layers==3 && read.depth==.5f && read.overlap==.08f && read.dissolve==.8f,"Compact local VFX settings round-trip independently of run saves");
        }
        foreach(var invalid in new Action<DreamVeilSettings>[] {s=>s.layers=0,s=>s.layers=10,s=>s.depth=float.NaN,
            s=>s.overlap=-1,s=>s.density=1,s=>s.drawDistance=float.PositiveInfinity,s=>s.dissolve=0,s=>s.red=-1})
        {
            var bad=new DreamVeilSettings();invalid(bad);bool rejected=false;
            try {bad.Validate();}catch(InvalidDataException){rejected=true;}
            check(rejected,"Invalid visual parameter is rejected before replacing the active settings");
        }
        var layers=Enumerable.Range(0,3).Select(i=>new DreamVeilSurface(settings,6,6,i)).ToArray();
        var baseline=new DreamVeilSurface(settings,6,6,0,true);
        check(layers.All(l=>l.Vertices.Length==285 && l.Triangles.Length/3==504) && baseline.Vertices.Length==221 && baseline.Triangles.Length/3==384,
            "Three reusable sheets include dedicated feather rows; old comparison retains its original grid");
        check(layers.All(l=>l.Triangles.All(i=>i>=0 && i<l.Vertices.Length)) && layers.All(l=>l.Vertices.All(v=>v.Finite)),"All generated triangles reference finite portal-local vertices");
        foreach(var size in new[]{(1.2f,2.1f),(2f,3f),(4.5f,5f),(6f,6f)})
        {
            float w=size.Item1,h=size.Item2;
            float u=settings.overlap/(w+2*settings.overlap),v=settings.overlap/(h+2*settings.overlap);
            var surface=layers[0];
            check(EdgeAt(surface,u,.5f)>.999f && EdgeAt(surface,1-u,.5f)>.999f
                && EdgeAt(surface,.5f,v)>.999f && EdgeAt(surface,.5f,1-v)>.999f && EdgeAt(surface,u,v)>.999f,
                "Alpha feather is entirely inside wall overlap, including corners: "+w+"x"+h);
            for(int turn=0;turn<4;turn++)
            {
                var normal=DreamFloorPlanner.Direction(turn);
                var left=DreamFloorPlanner.Rotate(DreamFloorPlanner.P(-(w/2+settings.overlap),0,0),turn);
                float dot=left.x*normal.x+left.z*normal.z;
                check(Math.Abs(dot)<.00001f && Math.Abs(left.x+left.z)>w/2,"Rotated overlap expands in the portal plane: "+w+" turn="+turn);
            }
        }
        check(layers[0].Edge[0]==0 && layers[0].Edge[layers[0].Edge.Length-1]==0,"Outer mesh perimeter is transparent behind opaque geometry");
        float difference=layers[0].Alpha.Select((v,i)=>Math.Abs(v-layers[1].Alpha[i])).Average();
        check(difference>.03f,"Adjacent layers have independent cloud patterns");
        var original=layers[0].Alpha.ToArray();layers[0].Update(1f/60);
        check(original.Select((v,i)=>Math.Abs(v-layers[0].Alpha[i])).Max()<.01f,"Slow noise has continuous frame-to-frame opacity");
        layers[0].Update(30);
        check(original.Select((v,i)=>Math.Abs(v-layers[0].Alpha[i])).Average()>.01f,"Two-scale cloud density evolves over time");
        var paused=new DreamVeilSurface(new DreamVeilSettings {noiseSpeed=0},6,6,0);var still=paused.Alpha.ToArray();paused.Update(100);
        check(still.SequenceEqual(paused.Alpha),"Zero noise speed stops cloud motion without hiding the fog");
        foreach(var configuration in new[]{new DreamVeilSettings(),new DreamVeilSettings {layers=5,depth=.1f}})
        {
            float lastMax=float.NegativeInfinity;
            for(int i=0;i<configuration.layers;i++)
            {
                var sheet=new DreamVeilSurface(configuration,6,6,i);sheet.Update(531);
                float offset=DreamVeilSurface.LayerOffset(i,configuration.layers,configuration.depth);
                check(sheet.Vertices.Min(p=>p.z)+offset>lastMax,"Deformed transparent sheets never intersect: layers="+configuration.layers+" layer="+i);
                lastMax=sheet.Vertices.Max(p=>p.z)+offset;
            }
        }
        float opacity=DreamVeilSurface.LayerOpacity(settings.density,3);
        check(Math.Abs((1-Math.Pow(1-opacity,3))-settings.density)<.00001,"Layer count distributes optical density instead of tripling opacity");
        check(DreamVeilSurface.NearOpacity(0)>=.6f && DreamVeilSurface.NearOpacity(1)==1,"Camera proximity reduces front sheets without making an unexplored passage invisible");
        var buffer=layers[0].Vertices;var alpha=layers[0].Alpha;
        for(int i=0;i<100;i++)foreach(var sheet in layers)sheet.Update(i*.1f);
        var watch=new Stopwatch();long bytes=GC.GetAllocatedBytesForCurrentThread();watch.Start();
        for(int i=0;i<3000;i++)foreach(var sheet in layers)sheet.Update(i/15f);
        watch.Stop();bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
        check(bytes==0 && ReferenceEquals(buffer,layers[0].Vertices) && ReferenceEquals(alpha,layers[0].Alpha),
            "9000 shared noise/geometry updates reuse buffers: allocated="+bytes+" elapsed_ms="+watch.ElapsedMilliseconds);
        System.Console.WriteLine("VEIL_SHEET_COMPARISON single: vertices=221 triangles=384; layered: sheets=3 vertices=855 triangles=1512; game uses cloud batch; GPU/FPS not measured by this check.");
        Isolation(check);
    }
    private static float EdgeAt(DreamVeilSurface surface,float u,float v)
    {
        // Independent interpolation over the actual triangles' regular rows. The
        // edge mask must reach full strength before the real opening, not at mesh bounds.
        int columns=Array.FindIndex(surface.V,x=>x>0);
        int rows=surface.U.Length/columns;
        int x=0,y=0;
        while(x<columns-2 && surface.U[x+1]<u)x++;
        while(y<rows-2 && surface.V[(y+1)*columns]<v)y++;
        int i=y*columns+x;
        float tx=(u-surface.U[i])/(surface.U[i+1]-surface.U[i]);
        float ty=(v-surface.V[i])/(surface.V[i+columns]-surface.V[i]);
        float a=surface.Edge[i]*(1-tx)+surface.Edge[i+1]*tx;
        float b=surface.Edge[i+columns]*(1-tx)+surface.Edge[i+columns+1]*tx;
        return a*(1-ty)+b*ty;
    }
    private static void Isolation(Action<bool,string> check)
    {
        using var assembly=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var renderer=assembly.MainModule.Types.Single(t=>t.Name=="DreamVeilRenderer");
        var calls=renderer.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m=>m.DeclaringType.Name=="Texture2D" || m.DeclaringType.Name=="ZNetView" || m.DeclaringType.Name=="Physics"),
            "Sheet comparison renderer creates no textures/network objects and performs no physics scans");
        check(calls.Any(m=>m.Name=="SetPropertyBlock") && !calls.Any(m=>m.Name=="get_material"),"Layers share a material and use property blocks without implicit material clones");
        var instance=renderer.NestedTypes.Single(t=>t.Name=="Instance");
        check(instance.BaseType.FullName=="System.Object","No per-layer or per-portal MonoBehaviour Update is introduced");
        var effects=assembly.MainModule.Types.Single(t=>t.Name=="DreamNavigationEffects");
        var tick=effects.Methods.Single(m=>m.Name=="Tick");
        check(tick.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().Any(m=>m.DeclaringType.Name=="DreamVeilRenderer" && m.Name=="Release"),
            "Completed fog is released independently of the still-visible guidance");
    }
}
