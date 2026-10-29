using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class TelekinesisGeometry
    {
        public static bool SupportedType(System.Type type,bool convex)=>type==typeof(BoxCollider)||type==typeof(SphereCollider)
            ||type==typeof(CapsuleCollider)||type==typeof(MeshCollider)&&convex;
        internal static bool SupportsClosest(Collider collider)=>collider&&SupportedType(collider.GetType(),collider is MeshCollider mesh&&mesh.convex);
    }
}
