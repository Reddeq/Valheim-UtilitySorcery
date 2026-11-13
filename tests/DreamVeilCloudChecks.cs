using System;
using UnityEngine;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamVeilCloudChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var settings=new DreamVeilSettings();
        using(var stream=new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(DreamVeilSettings)).WriteObject(stream,settings);stream.Position=0;
            check(DreamVeilSettings.Read(stream).CloudCount==12,"Existing version-1 settings without a cloud count retain the 12-cloud default");
        }
        foreach(int count in new[]{8,12,16})
        foreach(var size in new[]{(1.2f,2.1f),(2f,3f),(4.5f,5f)})
        {
            var config=new DreamVeilSettings {clouds=count};config.Validate();
            var field=new DreamVeilCloudField(config,size.Item1,size.Item2);var copy=new DreamVeilCloudField(config,size.Item1,size.Item2);
            check(field.Clouds.Length==count && field.Clouds.Select(c=>c.Center).SequenceEqual(copy.Clouds.Select(c=>c.Center))
                && field.Clouds.All(c=>c.Center.Finite && c.Width>0 && c.Height>0 && Math.Abs(c.Center.z)<=config.depth/2)
                && field.Clouds.Select(c=>c.Center.z).Distinct().Count()==count,
                "Bounded deterministic cloud volume without discrete sheets: count="+count+" size="+size);
            float oldX=field.Clouds[0].Center.x;field.Update(120);
            check(field.Clouds.All(c=>Math.Abs(c.Center.x)<=size.Item1/2+config.overlap && Math.Abs(c.Center.y)<=size.Item2/2+config.overlap)
                && field.Clouds[0].Center.x!=oldX,"Clouds evolve slowly and stay anchored inside the opening");
        }
        foreach(int count in new[]{0,7,17})
        {
            bool rejected=false;try {new DreamVeilSettings {clouds=count}.Validate();}catch(InvalidDataException){rejected=true;}
            check(rejected,"Out-of-budget cloud count is rejected: "+count);
        }
        bool border=true,finite=true;float minimum=1,maximum=0;
        for(int y=0;y<128;y++)for(int x=0;x<128;x++)
        {
            float alpha=DreamVeilCloudField.SpriteAlpha(x/127f,y/127f);
            finite&=!float.IsNaN(alpha) && alpha>=0 && alpha<=1;minimum=Math.Min(minimum,alpha);maximum=Math.Max(maximum,alpha);
            if(x==0 || x==127 || y==0 || y==127)border&=alpha==0;
        }
        check(border && finite && minimum==0 && maximum>.5f,"Cloud sprite has a fully transparent perimeter and a soft nonuniform interior");
        check(DreamVeilCloudField.SpriteAlpha(.1f,.5f)<DreamVeilCloudField.SpriteAlpha(.5f,.5f)*.2f,
            "The texture fades before its square geometry edge");
        float Near(float x,float y,float z)=>DreamVeilCloudField.NearOpacity(DreamFloorPlanner.P(x,y,z),default,.1f);
        check(Near(0,0,0)==0 && Near(0,0,.1f)==0 && Near(0,0,.5f)==1 && Near(0,0,-.5f)==1,
            "Each near-camera cloud disappears before clipping, symmetrically from both sides");
        check(Near(.2f,0,0)>0 && Near(.2f,0,0)==Near(0,.2f,0) && Near(.2f,0,0)==Near(0,0,.2f),
            "Near fade depends on eye distance, not a cloud's projection onto the look direction");
        var sample=new DreamVeilCloudField(settings,2,3);
        foreach(int rotationSign in new[]{-1,1})
        {
            float total=0,min=1;
            for(int y=0;y<13;y++)for(int x=0;x<9;x++)
            {
                float transmission=1,px=-.9f+x*.225f,py=-1.35f+y*.225f;
                foreach(var cloud in sample.Clouds)
                {
                    double angle=cloud.Rotation*rotationSign;
                    float dx=px-cloud.Center.x,dy=py-cloud.Center.y;
                    float u=.5f+(float)(dx*Math.Cos(angle)+dy*Math.Sin(angle))/cloud.Width;
                    float v=.5f+(float)(-dx*Math.Sin(angle)+dy*Math.Cos(angle))/cloud.Height;
                    transmission*=1-settings.density*cloud.Opacity*DreamVeilCloudField.SpriteAlpha(u,v);
                }
                float alpha=1-transmission;total+=alpha;min=Math.Min(min,alpha);
            }
            check(total/117>.1f && total/117<.5f && min>.02f,"Front-facing analytical cloud coverage stays translucent and nonempty: mean="+(total/117).ToString("F3")+" minimum="+min.ToString("F3"));
        }
        check(sample.Clouds.Any(c=>DreamVeilCloudField.NearOpacity(default,c.Center,.1f)>0),"Camera at the portal plane does not force the complete cloud volume to zero");
        var stopped=new DreamVeilCloudField(new DreamVeilSettings {noiseSpeed=0},2,3);var before=stopped.Clouds.Select(c=>c.Center).ToArray();stopped.Update(1000);
        check(before.SequenceEqual(stopped.Clouds.Select(c=>c.Center)),"Zero noise speed freezes anchored cloud motion");
        for(int i=0;i<100;i++)sample.Update(i*.1f);
        var buffer=sample.Clouds;var watch=new Stopwatch();long allocated=GC.GetAllocatedBytesForCurrentThread();watch.Start();
        for(int i=0;i<10000;i++)sample.Update(i/60f);
        watch.Stop();allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
        check(allocated==0 && ReferenceEquals(buffer,sample.Clouds),"10000 cloud-field updates reuse buffers: allocated="+allocated+" elapsed_ms="+watch.ElapsedMilliseconds);
        check(DreamVeilCloudBatch.HasSceneDepth(RenderingPath.DeferredShading,DepthTextureMode.None),
            "Deferred camera already supplies scene depth without an additional request");
        check(!DreamVeilCloudBatch.HasSceneDepth(RenderingPath.Forward,DepthTextureMode.None)
            && !DreamVeilCloudBatch.HasSceneDepth(RenderingPath.Forward,DepthTextureMode.DepthNormals),
            "Forward fog requests a depth texture when none or only packed depth/normals is available");
        check(DreamVeilCloudBatch.HasSceneDepth(RenderingPath.Forward,DepthTextureMode.Depth|DepthTextureMode.MotionVectors),
            "An existing forward depth request is reused");
        check(DreamVeilCloudBatch.RestoredDepthMode(DepthTextureMode.None,DepthTextureMode.Depth)==DepthTextureMode.None
            && DreamVeilCloudBatch.RestoredDepthMode(DepthTextureMode.DepthNormals,DepthTextureMode.DepthNormals|DepthTextureMode.Depth)==DepthTextureMode.DepthNormals,
            "Owned temporary depth requests restore the previous camera flags");
        check(DreamVeilCloudBatch.RestoredDepthMode(DepthTextureMode.None,DepthTextureMode.Depth|DepthTextureMode.MotionVectors)
            ==(DepthTextureMode.Depth|DepthTextureMode.MotionVectors)
            && DreamVeilCloudBatch.RestoredDepthMode(DepthTextureMode.MotionVectors,DepthTextureMode.None)==DepthTextureMode.None,
            "Depth cleanup preserves camera flags changed by another effect during rendering");
        using var assembly=AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var batch=assembly.MainModule.Types.Single(t=>t.Name=="DreamVeilCloudBatch");
        var calls=batch.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(calls.OfType<GenericInstanceMethod>().Count(m=>m.Name=="AddComponent" && m.GenericArguments.Any(t=>t.Name=="ParticleSystem"))==1
            && calls.Any(m=>m.Name=="Pause") && calls.Any(m=>m.Name=="SetParticles") && !calls.Any(m=>m.Name=="Emit"),
            "One paused, manually filled particle system supplies the floor's billboards without emission");
        var hot=batch.Methods.Where(m=>m.Name=="Add" || m.Name=="BeginFrame" || m.Name=="EndFrame" || m.Name=="BeforeCamera" || m.Name=="AfterCamera")
            .SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(!hot.Any(m=>m.DeclaringType.Name=="Texture2D" || m.DeclaringType.Name=="Material" || m.Name=="AddComponent"),
            "The cloud update path creates no textures, materials or components");
        check(!calls.Any(m=>m.Name=="get_material" || m.DeclaringType.Name=="Physics"),"Clouds use a shared material and never scan physics");
        check(!hot.Any(m=>m.DeclaringType.Name=="Vector3" && m.Name=="Dot"),"Cloud submission no longer projects near fade onto camera forward");
        check(!calls.Any(m=>m.DeclaringType.Name=="QualitySettings" || m.DeclaringType.Name=="Shader" && m.Name.StartsWith("SetGlobal",StringComparison.Ordinal)),
            "Soft fog never changes global quality settings or shader parameters");
        check(calls.Any(m=>m.Name=="LoadAssetAsync" && m.DeclaringType.Name=="AssetBundle")
            && !calls.Any(m=>m.Name=="LoadAsset" || m.Name=="LoadFromFile" || m.Name=="WaitForLoadToComplete"),
            "Native shader acquisition uses an async request without blocking asset loads");
        check(!calls.Any(m=>m.Name=="Unload" || m.Name=="UnloadAllAssetBundles" || m.Name=="UnloadAsset"),
            "Fog never unloads the borrowed game bundle or its shader");
    }
}
