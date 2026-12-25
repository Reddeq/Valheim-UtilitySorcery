using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Real Unity prefab/physics regression. Does not initialize Valheim or a world.
public static class InventoryQuickThrowPrefabChecks
{
    public static void Run()
    {
        var fixture="Assets/InventoryQuickThrowPhysicsFixture_"+Guid.NewGuid().ToString("N")+".prefab";
        GameObject root=null,instance=null;var checks=0;var exitCode=0;
        try
        {

            root=new GameObject("Inventory physics fixture");root.AddComponent<Rigidbody>();
            var child=new GameObject("Item collider");child.transform.SetParent(root.transform,false);child.AddComponent<BoxCollider>();
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,fixture);
            UnityEngine.Object.DestroyImmediate(root);root=null;
            var shape=prefab.GetComponentInChildren<Collider>();var body=prefab.GetComponent<Rigidbody>();
            var geometry=Assembly.Load("UtilitySorcery").GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisGeometry",true);
            var lookup=geometry.GetMethod("PrefabBody",BindingFlags.Static|BindingFlags.NonPublic);
            Rigidbody Find(Collider c)=>(Rigidbody)lookup.Invoke(null,new object[]{c});
            Require(!shape.attachedRigidbody,"reproduced prefab asset without native physics attachment",ref checks);
            Require(Find(shape)==body,"shipped lookup finds body for prefab asset collider",ref checks);
            instance=UnityEngine.Object.Instantiate(prefab);
            var live=instance.GetComponentInChildren<Collider>();
            Require(live.attachedRigidbody==instance.GetComponent<Rigidbody>(),"live instance has native body attachment",ref checks);
            Require(Find(live)==live.attachedRigidbody,"prefab lookup agrees with live engine attachment",ref checks);
            instance.SetActive(false);
            Require(Find(live)==instance.GetComponent<Rigidbody>(),"inactive hierarchy does not hide the body",ref checks);
            var nested=live.gameObject.AddComponent<Rigidbody>();
            Require(Find(live)==nested,"nearest nested body is not attributed to the root",ref checks);
            Require(!Find(null),"missing collider has no body",ref checks);
            Debug.Log("InventoryPrefabChecks PASSED checks="+checks);
        }
        catch(Exception error){Debug.LogException(error);exitCode=1;}
        finally
        {
            if(instance)UnityEngine.Object.DestroyImmediate(instance);
            if(root)UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.DeleteAsset(fixture);
        }
        EditorApplication.Exit(exitCode);
    }
    private static void Require(bool condition,string message,ref int checks)
    {if(!condition)throw new InvalidOperationException(message);checks++;Debug.Log("InventoryPrefabChecks PASS "+message);}
}
