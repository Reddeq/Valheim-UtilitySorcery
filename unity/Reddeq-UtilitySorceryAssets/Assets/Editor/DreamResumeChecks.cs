using System;
using System.IO;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

// Native PhysX regression for the reported checkpoint; no game/engine stand-ins.
public static class DreamResumeChecks
{
    public static void Verify()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var assembly = Assembly.LoadFrom(Path.Combine(Application.dataPath, "Assemblies/UtilitySorcery.dll"));
        var service = assembly.GetType("ReddeqsUtilitySorcery.Dreams.DreamTeleportService", true);
        var foot = service.GetMethod("ClearanceFoot", BindingFlags.Static | BindingFlags.NonPublic);
        if (foot == null) throw new InvalidOperationException("Build the updated mod before running resume checks.");
        // Radius/height audited from installed Player.prefab. Position is the
        // reported standing checkpoint, not the authored .2 m elevated entrance.
        const float radius = .49f, height = 1.85f;
        var point = new Vector3(32.55696f,5000,31.249817f);
        int mask = LayerMask.GetMask("piece");
        bool Clear(Vector3 target, bool corrected)
        {
            var bottom = corrected ? (Vector3)foot.Invoke(null,new object[] {target,radius}) : target+Vector3.up*radius;
            return !Physics.CheckCapsule(bottom,target+Vector3.up*(height-radius),radius,mask,QueryTriggerInteraction.Ignore);
        }
        void Require(bool condition,string label)
        {
            if (!condition) throw new InvalidOperationException("Dream resume regression: " + label);
            Debug.Log("[DreamResume] PASS " + label);
        }
        GameObject Box(string name,Vector3 center,Vector3 size)
        {
            var obj = new GameObject(name); obj.layer = LayerMask.NameToLayer("piece");
            obj.transform.position = center; obj.AddComponent<BoxCollider>().size = size;
            return obj;
        }
        var floor = Box("Support floor",new Vector3(point.x,4999.5f,point.z),new Vector3(10,1,10));
        try
        {
            Physics.SyncTransforms();
            Require(Physics.Raycast(point+Vector3.up,Vector3.down,3,mask),"support is present at saved standing checkpoint");
            Require(!Clear(point,false),"previous capsule query reproduces contact rejection at 5000 m");
            Require(Clear(point,true),"corrected sole accepts the standing checkpoint");
            Require(Clear(point+Vector3.up*.2f,true),"elevated initial entrance remains clear");
            var wall = Box("Wall",point+new Vector3(.45f,1,0),new Vector3(.1f,2,2));
            Physics.SyncTransforms(); Require(!Clear(point,true),"full body radius still rejects a nearby wall");
            UnityEngine.Object.DestroyImmediate(wall);
            var ceiling = Box("Low ceiling",point+Vector3.up*1.89f,new Vector3(2,.1f,2));
            Physics.SyncTransforms(); Require(!Clear(point,true),"unchanged head clearance rejects a low ceiling");
            UnityEngine.Object.DestroyImmediate(ceiling);
            var obstacle = Box("Obstacle",point+Vector3.up*.1f,new Vector3(.4f,.2f,.4f));
            Physics.SyncTransforms(); Require(!Clear(point,true),"actual landing obstruction still blocks resume");
            UnityEngine.Object.DestroyImmediate(obstacle);
            Physics.SyncTransforms(); Require(Clear(point,true),"removing obstruction restores clearance");
        }
        finally { UnityEngine.Object.DestroyImmediate(floor); }
    }
}