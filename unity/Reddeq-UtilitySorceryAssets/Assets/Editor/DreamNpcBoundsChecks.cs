using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Real Unity skinning regression; no Valheim world or native NPC is instantiated.
[InitializeOnLoad]
public static class DreamNpcBoundsChecks
{
    private const string Pending = "UtilitySorcery.DreamNpcBoundsChecks";
    static DreamNpcBoundsChecks()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.EraseBool(Pending); VerifyAll();
        };
    }
    public static void Run()
    {
        // StandingBounds disposes its temporary mesh with runtime Destroy.
        if (Application.isPlaying) { VerifyAll(); return; }
        SessionState.SetBool(Pending, true);
        EditorApplication.isPlaying = true;
    }
    private static void VerifyAll()
    {
        int exitCode = 0;
        try
        {
            var type = Assembly.Load("UtilitySorcery").GetType("ReddeqsUtilitySorcery.Dreams.DreamNpcVisual", true);
            var measure = type.GetMethod("StandingBounds", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (float height in new[] { 0f, 5000f })
            {
                Verify(measure, 133.37889f, .95f, 1.85f, Vector3.zero, height);
                Verify(measure, 130f, 1f, 6.6f, new Vector3(-.13f, 3.68f, -1.75f), height);
            }
            Debug.Log("DreamNpcBoundsChecks PASSED: imported skin scales, placement and dream altitude.");
        }
        catch (Exception error) { Debug.LogException(error); exitCode = 1; }
        EditorApplication.Exit(exitCode);
    }
    private static void Verify(MethodInfo measure, float importScale, float modelScale,
        float height, Vector3 offset, float altitude)
    {
        var anchor = new GameObject("NPC bounds regression"); var mesh = new Mesh();
        try
        {
            anchor.transform.position = new Vector3(123, altitude, -57);
            anchor.transform.rotation = Quaternion.Euler(0, 90, 0);
            var model = new GameObject("Model"); model.transform.SetParent(anchor.transform, false);
            model.transform.localScale = Vector3.one * modelScale;
            var bone = new GameObject("Bone"); bone.transform.SetParent(model.transform, false);
            var skin = new GameObject("Skin").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(model.transform, false); skin.transform.localPosition = offset;
            skin.transform.localScale = Vector3.one * importScale;
            mesh.vertices = new[] { new Vector3(-.4f, 0, -.2f), new Vector3(.4f, 0, -.2f),
                new Vector3(0, height, .2f) };
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] /= importScale;
            mesh.vertices = vertices; mesh.triangles = new[] { 0, 1, 2 };
            mesh.boneWeights = new[] { Weight(), Weight(), Weight() };
            mesh.bindposes = new[] { bone.transform.worldToLocalMatrix * skin.transform.localToWorldMatrix };
            mesh.RecalculateBounds(); skin.sharedMesh = mesh;
            skin.bones = new[] { bone.transform }; skin.rootBone = bone.transform;
            var bounds = (Bounds)measure.Invoke(null, new object[] { model.transform, anchor.transform });
            var expectedSize = new Vector3(.8f, height, .4f) * modelScale;
            var expectedCenter = (offset + Vector3.up * height * .5f) * modelScale;
            if ((bounds.size - expectedSize).magnitude > .01f || (bounds.center - expectedCenter).magnitude > .01f)
                throw new InvalidOperationException("Import scale applied incorrectly: " + importScale
                    + " at altitude " + altitude + "; actual=" + bounds + "; expected size=" + expectedSize);
        }
        finally { UnityEngine.Object.Destroy(anchor); UnityEngine.Object.Destroy(mesh); }
    }
    private static BoneWeight Weight() => new BoneWeight { boneIndex0 = 0, weight0 = 1 };
}
