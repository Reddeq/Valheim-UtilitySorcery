using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Offline engine checks. No Player, world, inventory or game startup is required.
public static class InventoryQuickThrowPrefabChecks
{
    public static void Audit() => Execute(false);
    public static void Run() => Execute(true);
    private static void Execute(bool verify)
    {
        var checks=0;
        var fixture="Assets/InventoryQuickThrowPhysicsFixture.prefab";
        GameObject root=null,instance=null;
        AssetBundle bundle=null;
        try
        {
            if(AssetDatabase.LoadAssetAtPath<GameObject>(fixture))throw new InvalidOperationException("Fixture path already exists.");
            root=new GameObject("Inventory physics fixture");
            root.AddComponent<Rigidbody>();
            var child=new GameObject("Item collider");child.transform.SetParent(root.transform,false);child.AddComponent<BoxCollider>();
            var prefab=PrefabUtility.SaveAsPrefabAsset(root,fixture);
            UnityEngine.Object.DestroyImmediate(root);root=null;
            var collider=prefab.GetComponentInChildren<Collider>();var body=prefab.GetComponent<Rigidbody>();
            Debug.Log("InventoryPrefabChecks asset attached="+(collider.attachedRigidbody==body)
                +" parent="+(collider.GetComponentInParent<Rigidbody>()==body));
            instance=UnityEngine.Object.Instantiate(prefab);
            var live=instance.GetComponentInChildren<Collider>();
            Require(live.attachedRigidbody==instance.GetComponent<Rigidbody>(),"live collider is attached to its body",ref checks);
            Require(collider.GetComponentInParent<Rigidbody>()==body,"prefab hierarchy identifies its root body",ref checks);
            UnityEngine.Object.DestroyImmediate(instance);instance=null;

            var game=Environment.GetEnvironmentVariable("VALHEIM_INSTALL");
            if(string.IsNullOrEmpty(game))throw new InvalidOperationException("VALHEIM_INSTALL is required.");
            bundle=AssetBundle.LoadFromFile(System.IO.Path.Combine(game,"valheim_Data/StreamingAssets/SoftRef/Bundles/c4210710"));
            if(!bundle)throw new InvalidOperationException("Cannot load installed native item bundle.");
            var mod=Assembly.Load("UtilitySorcery");
            var extraction=mod.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.InventoryQuickThrowExtraction",true);
            var supported=extraction.GetMethod("SupportedPrefab",BindingFlags.Static|BindingFlags.NonPublic);
            var itemType=Assembly.Load("assembly_valheim").GetType("ItemDrop",true);
            foreach(var name in new[]{"Stone","AxeStone"})
            {
                var found=false;
                foreach(var asset in bundle.GetAllAssetNames().Where(p=>p.EndsWith("/"+name+".prefab",StringComparison.OrdinalIgnoreCase)))
                {
                    var item=bundle.LoadAsset<GameObject>(asset);
                    if(!item || !item.GetComponent(itemType))continue;
                    found=true;var rigidbody=item.GetComponent<Rigidbody>();
                    foreach(var shape in item.GetComponentsInChildren<Collider>())
                        Debug.Log("InventoryPrefabChecks "+name+" collider="+shape.name+" enabled="+shape.enabled+" trigger="+shape.isTrigger
                            +" attached="+(shape.attachedRigidbody==rigidbody)+" parent="+(shape.GetComponentInParent<Rigidbody>()==rigidbody));
                    var accepted=(bool)supported.Invoke(null,new object[]{item});
                    Debug.Log("InventoryPrefabChecks "+name+" supported="+accepted);
                    if(verify)Require(accepted,"real "+name+" prefab is supported by shipped inventory extraction",ref checks);
                }
                Require(found,"real "+name+" item prefab was inspected",ref checks);
            }
            Debug.Log("InventoryPrefabChecks PASSED checks="+checks+" verify="+verify);
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
        finally
        {
            if(instance)UnityEngine.Object.DestroyImmediate(instance);
            if(root)UnityEngine.Object.DestroyImmediate(root);
            if(bundle)bundle.Unload(true);
            AssetDatabase.DeleteAsset(fixture);
        }
    }
    private static void Require(bool condition,string message,ref int checks)
    {if(!condition)throw new InvalidOperationException(message);checks++;Debug.Log("InventoryPrefabChecks PASS "+message);}
}
