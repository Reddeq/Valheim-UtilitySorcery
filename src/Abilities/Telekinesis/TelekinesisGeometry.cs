using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class TelekinesisGeometry
    {
        public static bool SupportedType(System.Type type,bool convex)=>type==typeof(BoxCollider)||type==typeof(SphereCollider)
            ||type==typeof(CapsuleCollider)||type==typeof(MeshCollider)&&convex;
        internal static bool SupportsClosest(Collider collider)=>collider&&SupportedType(collider.GetType(),collider is MeshCollider mesh&&mesh.convex);
        // Prefab assets have no live physics attachment. GetComponentInParent's
        // default inactive filtering also skips their parents. Walk explicitly,
        // stopping at the nearest body so nested bodies cannot be misattributed.
        internal static Rigidbody PrefabBody(Collider collider)
        {
            for(var current=collider?collider.transform:null;current;current=current.parent)
            {var body=current.GetComponent<Rigidbody>();if(body)return body;}
            return null;
        }
    }
}
