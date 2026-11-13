using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug=UnityEngine.Debug;

// Offline engine checks, not Valheim gameplay/lighting/FPS acceptance.
public static class DreamVeilRenderChecks
{
    private const string Pending="UtilitySorcery.DreamVeilChecks.Pending";
    private const BindingFlags Members=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    private static string Output=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.tools/DreamVeilPreview"));
    private static IEnumerator steps;
    private static int lastFrame=-1;
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        SessionState.SetBool(Pending,true);Watch();EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod]
    private static void Resume()
    {
        if(!SessionState.GetBool(Pending,false))return;
        Watch();if(EditorApplication.isPlaying)EditorApplication.delayCall+=StartChecks;
    }
    private static void Watch(){EditorApplication.playModeStateChanged-=StateChanged;EditorApplication.playModeStateChanged+=StateChanged;}
    private static void StateChanged(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode)StartChecks();
        else if(state==PlayModeStateChange.EnteredEditMode && SessionState.GetBool(Pending,false))Finish(1);
    }
    private static void StartChecks(){if(steps!=null)return;steps=Verify();lastFrame=-1;EditorApplication.update+=Tick;}
    private static void Tick()
    {
        if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
        try {if(!steps.MoveNext())Finish(0);}
        catch(Exception error){Debug.LogException(error);Finish(1);}
    }
    internal static void Finish(int code){EditorApplication.update-=Tick;EditorApplication.playModeStateChanged-=StateChanged;SessionState.SetBool(Pending,false);EditorApplication.Exit(code);}
    private static void Require(bool condition,string label)
    {if(!condition)throw new InvalidOperationException("Dream veil: "+label);Debug.Log("[DreamVeilCheck] PASS "+label);}
    internal static IEnumerator Verify()
    {
        Directory.CreateDirectory(Output);
        var assembly=Assembly.LoadFrom(Path.Combine(Application.dataPath,"Assemblies/UtilitySorcery.dll"));
        var settingsType=assembly.GetType("ReddeqsUtilitySorcery.Dreams.DreamVeilSettings",true);
        var rendererType=assembly.GetType("ReddeqsUtilitySorcery.Dreams.DreamVeilRenderer",true);
        var native=Canvas.GetDefaultCanvasMaterial();
        Require(native && native.shader.isSupported && native.HasProperty("_MainTex") && native.HasProperty("_Color"),"native transparent shader supports the shipped property blocks: "+native.shader.name);
        var material=new Material(native){name="DreamVeilCheckMaterial",color=Color.white,mainTexture=Texture2D.whiteTexture,renderQueue=3000};
        material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
        material.DisableKeyword("UNITY_UI_CLIP_RECT");material.DisableKeyword("UNITY_UI_ALPHACLIP");
        var world=new GameObject("Dream veil render fixture");
        // A real ShadowCaster pass is needed by forward depth textures.
        var opaque=new Material(Shader.Find("Standard")){color=new Color(.12f,.115f,.11f)};
        GameObject Box(Vector3 position,Vector3 size)
        {
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);block.transform.SetParent(world.transform,false);
            block.transform.localPosition=position;block.transform.localScale=size;
            UnityEngine.Object.DestroyImmediate(block.GetComponent<Collider>());block.GetComponent<Renderer>().sharedMaterial=opaque;
            return block;
        }
        Box(new Vector3(-1.25f,0,0),new Vector3(.5f,4,.8f));Box(new Vector3(1.25f,0,0),new Vector3(.5f,4,.8f));
        Box(new Vector3(0,-1.65f,0),new Vector3(3,.3f,4));Box(new Vector3(0,1.65f,0),new Vector3(3,.3f,4));
        var cameraObject=new GameObject("Dream veil test camera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.025f,.025f,.025f);camera.nearClipPlane=.05f;
        camera.fieldOfView=65;camera.renderingPath=RenderingPath.Forward;
        var target=new RenderTexture(384,512,24,RenderTextureFormat.ARGB32);target.Create();camera.targetTexture=target;
        bool nativeSoftShader=false;
        Texture2D Capture(string filename)
        {
            var depthMode=camera.depthTextureMode;camera.Render();
            if(nativeSoftShader)Require(camera.depthTextureMode==depthMode,"temporary forward depth request restored after rendering");
            var previous=RenderTexture.active;RenderTexture.active=target;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);pixels.Apply();
            RenderTexture.active=previous;if(filename!=null)File.WriteAllBytes(Path.Combine(Output,filename),pixels.EncodeToPNG());return pixels;
        }
        int initialMeshes=Resources.FindObjectsOfTypeAll<Mesh>().Count(m=>m.name.StartsWith("Dream veil layer ",StringComparison.Ordinal));
        int initialTextures=Resources.FindObjectsOfTypeAll<Texture2D>().Count(t=>t.name=="Dream soft cloud");
        int initialSystems=Resources.FindObjectsOfTypeAll<ParticleSystem>().Length;
        foreach(bool legacy in new[]{true,false})
        {
            nativeSoftShader=false;
            var settings=Activator.CreateInstance(settingsType,true);
            var owner=Activator.CreateInstance(rendererType,Members,null,new object[]{material,settings,2f,3f,false,legacy},null);
            var root=new GameObject("Dream veil test portal");root.transform.SetParent(world.transform,false);
            var create=rendererType.GetMethod("Create",Members);var apply=rendererType.GetMethod("Apply",Members);
            var instance=create.Invoke(owner,new object[]{root.transform,2f,3f});
            var instanceType=instance.GetType();var fogRoot=(GameObject)instanceType.GetField("Root",Members).GetValue(instance);
            var renderers=(MeshRenderer[])instanceType.GetField("Layers",Members).GetValue(instance);
            Require(renderers.Length==(legacy?3:0) && renderers.All(r=>r.sharedMaterial==material),"comparison sheets or a cloud field with no portal-sized sheets");
            Require(root.GetComponentsInChildren<Collider>().Length==0 && root.GetComponentsInChildren<Light>().Length==0,"no physics or dynamic lights in fog");
            if(!legacy)
            {
                var batch=rendererType.GetField("cloudBatch",Members).GetValue(owner);
                // Give the explicit bundle request real editor frames to finish;
                // a tight reflection loop cannot stand in for async loading.
                var poll=batch.GetType().GetMethod("BeginFrame",Members);
                var pending=batch.GetType().GetField("shaderRequest",Members);
                float deadline=Time.realtimeSinceStartup+11;
                while(pending.GetValue(batch)!=null && Time.realtimeSinceStartup<deadline)
                {poll.Invoke(batch,null);yield return null;}
                Require(pending.GetValue(batch)==null,"native shader acquisition has settled before rendering checks");
                nativeSoftShader=(bool)batch.GetType().GetField("SoftIntersections",Members).GetValue(batch);
                if(!nativeSoftShader)Debug.LogWarning("[DreamVeilCheck] SKIP native soft intersections: Valheim's Custom/Particle (Unlit) shader is not loaded in this editor.");
                var system=(ParticleSystem)batch.GetType().GetField("system",Members).GetValue(batch);
                Require(system.isPaused && !system.emission.enabled,"one paused cloud batch with emission disabled");
                Require(system.GetComponent<ParticleSystemRenderer>().renderMode==ParticleSystemRenderMode.Billboard,"native camera-facing cloud sprites");
                Require(system.GetComponent<ParticleSystemRenderer>().alignment==ParticleSystemRenderSpace.Facing,"each cloud faces the eye independently");
                // A visible centre alone also passes for an untextured rectangle.
                // Isolate one sprite to verify its real GPU alpha mask, with no
                // neighbouring clouds or opaque jamb hiding its square corners.
                camera.transform.position=new Vector3(0,0,-3);camera.transform.LookAt(Vector3.zero);
                var particleRenderer=system.GetComponent<ParticleSystemRenderer>();
                particleRenderer.enabled=false;var clear=Capture(null);
                batch.GetType().GetMethod("BeginFrame",Members).Invoke(batch,null);
                batch.GetType().GetMethod("AddMaskSample",Members).Invoke(batch,new object[]{fogRoot.transform});
                batch.GetType().GetMethod("EndFrame",Members).Invoke(batch,null);
                var masked=Capture("new-single-cloud-mask.png");
                float Difference(Vector3 point)
                {
                    var screen=camera.WorldToScreenPoint(point);int x=(int)screen.x,y=(int)screen.y;
                    return Math.Abs(masked.GetPixel(x,y).b-clear.GetPixel(x,y).b);
                }
                Require(Difference(Vector3.zero)>.1f,"single cloud has a visible centre");
                foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})
                    Require(Difference(new Vector3(x*.65f,y*.65f,0))<.01f,"single cloud corner is transparent: "+x+","+y);
                if(nativeSoftShader)
                {
                    var slab=Box(new Vector3(0,0,.35f),new Vector3(1.6f,1.6f,.1f));
                    float AtSurfaceDistance(float distance)
                    {
                        slab.transform.localPosition=new Vector3(0,0,distance+.05f);
                        particleRenderer.enabled=false;var without=Capture(null);
                        particleRenderer.enabled=true;var with=Capture(null);
                        float difference=Math.Abs(with.GetPixel(192,256).b-without.GetPixel(192,256).b);
                        UnityEngine.Object.Destroy(without);UnityEngine.Object.Destroy(with);return difference;
                    }
                    float far=AtSurfaceDistance(.3f),near=AtSurfaceDistance(.01f);
                    Require(far>.1f && near<far*.25f,"cloud fades near an opaque surface using actual scene depth");
                    UnityEngine.Object.DestroyImmediate(slab);
                }
                UnityEngine.Object.Destroy(clear);UnityEngine.Object.Destroy(masked);system.Clear();particleRenderer.enabled=false;
            }
            var begin=(Action<float>)Delegate.CreateDelegate(typeof(Action<float>),owner,rendererType.GetMethod("BeginFrame",Members));
            var end=(Action)Delegate.CreateDelegate(typeof(Action),owner,rendererType.GetMethod("EndFrame",Members));
            camera.transform.position=new Vector3(0,0,-3);camera.transform.LookAt(Vector3.zero);
            rendererType.GetMethod("SetNearClip",Members).Invoke(owner,new object[]{camera.nearClipPlane});
            var applyArguments=new object[]{instance,1f,camera.transform.position,null};
            for(int i=0;i<100;i++){begin(i*.1f);apply.Invoke(owner,applyArguments);end();}
            var watch=new Stopwatch();long bytes=GC.GetAllocatedBytesForCurrentThread();watch.Start();
            for(int i=0;i<1000;i++){begin(45+i/60f);apply.Invoke(owner,applyArguments);end();}
            watch.Stop();bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Debug.Log("[DreamVeilCost] mode="+(legacy?"sheets":"clouds")+" updates=1000 portal_update_with_reflection_ms="+watch.Elapsed.TotalMilliseconds.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" managed_bytes_including_reflection="+bytes);
            foreach(var pose in new[]{("front",new Vector3(0,0,-3)),("back",new Vector3(0,0,3)),("angle",new Vector3(2,0,-2.5f))})
            {
                camera.transform.position=pose.Item2;camera.transform.LookAt(Vector3.zero);
                begin(200);end();fogRoot.SetActive(false);var clear=Capture(null);
                rendererType.GetMethod("SetNearClip",Members).Invoke(owner,new object[]{camera.nearClipPlane});
                begin(201);
                apply.Invoke(owner,new object[]{instance,1f,camera.transform.position,null});
                end();
                var foggy=Capture((legacy?"old-":"new-")+pose.Item1+".png");
                float difference=Math.Abs(foggy.GetPixel(192,256).b-clear.GetPixel(192,256).b);
                Require(difference>.015f,"visible fog from "+pose.Item1+" mode="+(legacy?"old":"new"));
                if(!legacy && pose.Item1=="front")
                {
                    var wall=camera.WorldToScreenPoint(new Vector3(1.12f,0,-.41f));
                    Require(Math.Abs(foggy.GetPixel((int)wall.x,(int)wall.y).b-clear.GetPixel((int)wall.x,(int)wall.y).b)<.01f,"depth test hides overlap inside opaque jamb");
                }
                UnityEngine.Object.Destroy(clear);UnityEngine.Object.Destroy(foggy);
            }
            begin(202);apply.Invoke(owner,new object[]{instance,0f,camera.transform.position,null});end();Require(!fogRoot.activeSelf,"zero density disables fog");
            var arguments=new object[]{instance};rendererType.GetMethod("Release",Members).Invoke(owner,arguments);
            Require(arguments[0]==null && (int)rendererType.GetProperty("InstanceCount",Members).GetValue(owner)==0,"release removes the complete per-door fog instance");
            ((IDisposable)owner).Dispose();UnityEngine.Object.Destroy(root);yield return null;yield return null;
            Require(Resources.FindObjectsOfTypeAll<Mesh>().Count(m=>m.name.StartsWith("Dream veil layer ",StringComparison.Ordinal))==initialMeshes,"shared meshes return to baseline after disposal");
            Require(Resources.FindObjectsOfTypeAll<Texture2D>().Count(t=>t.name=="Dream soft cloud")==initialTextures,"shared cloud texture returns to baseline after disposal");
            Require(Resources.FindObjectsOfTypeAll<ParticleSystem>().Length==initialSystems,"cloud particle system returns to baseline after disposal");
        }
        UnityEngine.Object.Destroy(world);UnityEngine.Object.Destroy(material);UnityEngine.Object.Destroy(opaque);UnityEngine.Object.Destroy(cameraObject);
        target.Release();UnityEngine.Object.Destroy(target);yield return null;
        Debug.Log("[DreamVeilCheck] Available-shader rendering/resource checks passed; see SKIP messages for missing native shaders. Valheim lighting, gameplay and GPU/FPS remain untested.");
    }
}
