// Stage in an isolated Unity project's Assets/Editor with the mod and game DLLs.
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class SpectralShiftGraphicsCheck
{
    public static void Run()
    {
        var type = Type.GetType("ReddeqsUtilitySorcery.Effects.SpectralShiftVfx, UtilitySorcery");
        if (type == null) throw new Exception("Missing spectral shift snapshot");
        var glow = (IDisposable)Activator.CreateInstance(type.Assembly.GetType("ReddeqsUtilitySorcery.Effects.SurfaceGlowSystem"), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[]{null,null}, null);
        // Keep native game behaviours dormant; the active rig is rendered independently.
        var actor = new GameObject("Fixture"); actor.SetActive(false);
        var player = actor.AddComponent<Player>();
        var equipment = actor.AddComponent<VisEquipment>();
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        var bone = new GameObject("Bone");
        var skin = bone.AddComponent<SkinnedMeshRenderer>();
        var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere); sphere.SetActive(false);
        var mesh = UnityEngine.Object.Instantiate(sphere.GetComponent<MeshFilter>().sharedMesh);
        var weights = new BoneWeight[mesh.vertexCount];
        for (int i=0;i<weights.Length;i++) weights[i] = new BoneWeight {weight0=1};
        mesh.boneWeights=weights; mesh.bindposes=new[]{Matrix4x4.identity};
        skin.bones=new[]{bone.transform}; skin.rootBone=bone.transform; skin.sharedMesh=mesh;
        skin.localBounds=mesh.bounds; skin.sharedMaterial=cube.GetComponent<Renderer>().sharedMaterial;
        equipment.m_bodyModel=skin;
        var helmet=GameObject.CreatePrimitive(PrimitiveType.Cube);
        helmet.transform.position=Vector3.up;helmet.transform.localScale=Vector3.one*.4f;
        var arbitrary=GameObject.CreatePrimitive(PrimitiveType.Cube);
        arbitrary.transform.SetParent(helmet.transform);arbitrary.transform.position=Vector3.down;
        typeof(VisEquipment).GetField("m_helmetItemInstance",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(equipment,helmet);
        var black = new Material(Shader.Find("Unlit/Color")){color=Color.black};
        skin.sharedMaterial=black; helmet.GetComponent<Renderer>().sharedMaterial=black;
        arbitrary.SetActive(false);
        var original=skin.sharedMaterial;
        type.GetMethod("Play",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{player,Vector3.left,Vector3.right});
        if(skin.sharedMaterial!=original)throw new Exception("Source material replaced");
        bone.transform.position=Vector3.right; helmet.transform.position=Vector3.right+Vector3.up;
        var root=GameObject.Find("Shift spectral snapshot");
        var snapshots=root.GetComponentsInChildren<MeshFilter>();
        if(bone.GetComponentsInChildren<SkinnedMeshRenderer>().Length!=2)throw new Exception("Arrival does not follow the live skinned body");
        if(snapshots.Length!=2)throw new Exception("Only departure should use frozen meshes");
        var baked=snapshots[0].sharedMesh;var tint=snapshots[0].GetComponent<Renderer>().sharedMaterial;
        var camera = new GameObject().AddComponent<Camera>(); camera.orthographic=true; camera.orthographicSize=2;
        camera.aspect=1; camera.transform.position=Vector3.back*5; camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
        var rt=new RenderTexture(128,128,24); camera.targetTexture=rt;
        var pixels=new Texture2D(128,128);
        void Render(){camera.Render();RenderTexture.active=rt;pixels.ReadPixels(new Rect(0,0,128,128),0,0);pixels.Apply();}
        cube.SetActive(false);Render();
        float departure=pixels.GetPixel(32,64).b, arrival=pixels.GetPixel(96,64).b;
        float edge=pixels.GetPixel(47,64).b, arrivalEdge=pixels.GetPixel(111,64).b;
        if(edge < departure*1.35f || arrivalEdge < arrival*1.35f || Mathf.Max(departure,arrival)>.35f)
            throw new Exception("Flat or overly bright ghost: centre/edge="+departure+"/"+edge+", arrival="+arrival+"/"+arrivalEdge);
        if(departure<.05f || arrival<.05f || pixels.GetPixel(64,64).b>.02f)throw new Exception("Snapshot placement: "+departure+", "+arrival);
        if(pixels.GetPixel(32,96).b<.05f || pixels.GetPixel(32,32).b>.02f)throw new Exception("Gear inclusion or child FX exclusion failed");
        cube.SetActive(true);cube.transform.position=Vector3.left+Vector3.back;
        cube.GetComponent<Renderer>().sharedMaterial=new Material(Shader.Find("Unlit/Color")){color=Color.black};Render();
        if(pixels.GetPixel(32,64).b>.02f)throw new Exception("Ghost shows through wall");
        bone.transform.position+=Vector3.down;helmet.transform.position+=Vector3.down;
        var fx=root.GetComponent(type);var started=type.GetField("started",BindingFlags.Instance|BindingFlags.NonPublic);
        void Tick(float elapsed){started.SetValue(fx,Time.unscaledTime-elapsed);type.GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(fx,null);Render();}
        Tick(.19f);float held=pixels.GetPixel(96,32).b;
        if(Mathf.Abs(held-arrival)>.02f || pixels.GetPixel(96,64).b<.03f || pixels.GetPixel(96,96).b>.02f)throw new Exception("Arrival must follow moving body and helmet and hold brightness");
        Tick(.36f);float fading=pixels.GetPixel(96,32).b;
        if(fading>=held || fading<=.005f)throw new Exception("Arrival should fade after the hold");
        Tick(.51f);if(pixels.GetPixel(96,32).b>.02f || root)throw new Exception("Arrival must expire at half a second");
        type.GetMethod("Dispose",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);Render();
        if(pixels.GetPixel(96,64).b>.02f)throw new Exception("Ghost visible after unload");
        if(root || baked || tint || !mesh || !original)throw new Exception("Incorrect snapshot resource ownership");
        glow.Dispose();
        Debug.Log("Spectral Shift PASS: "+SystemInfo.graphicsDeviceType+" departure centre/edge="+departure+"/"+edge+" arrival="+arrival+"/"+arrivalEdge+"; gap, occlusion and unload dark");
    }
}
