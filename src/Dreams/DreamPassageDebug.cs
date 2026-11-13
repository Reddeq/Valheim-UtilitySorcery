using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Explicit debug command only. One bounded mesh shows opening planes and normals.
    internal sealed class DreamPassageDebug : MonoBehaviour
    {
        private Mesh mesh;
        private Material material;
        internal static DreamPassageDebug Create(Transform parent,IEnumerable<DreamPassage> passages)
        {
            var root=new GameObject("Dream passage diagnostic planes");root.transform.SetParent(parent,false);
            var owner=root.AddComponent<DreamPassageDebug>();
            var vertices=new List<Vector3>();var indices=new List<int>();
            void Line(Vector3 a,Vector3 b){indices.Add(vertices.Count);vertices.Add(a);indices.Add(vertices.Count);vertices.Add(b);}
            foreach(var passage in passages)
            {
                Vector3 Point(float x,float y,float z)=>DreamFloorPlanner.Add(passage.Center,DreamFloorPlanner.Rotate(DreamFloorPlanner.P(x,y,z),passage.Turn));
                float w=passage.Width/2,h=passage.Height/2;
                Line(Point(-w,-h,0),Point(w,-h,0));Line(Point(w,-h,0),Point(w,h,0));
                Line(Point(w,h,0),Point(-w,h,0));Line(Point(-w,h,0),Point(-w,-h,0));
                Line(Point(0,0,0),Point(0,0,1));Line(Point(0,0,1),Point(.15f,0,.7f));Line(Point(0,0,1),Point(-.15f,0,.7f));
            }
            owner.mesh=new Mesh {name="Dream portal diagnostic lines"};owner.mesh.SetVertices(vertices);owner.mesh.SetIndices(indices.ToArray(),MeshTopology.Lines,0);owner.mesh.RecalculateBounds();
            owner.material=new Material(Canvas.GetDefaultCanvasMaterial()) {color=Color.cyan,mainTexture=Texture2D.whiteTexture};
            owner.material.SetInt("unity_GUIZTestMode",(int)CompareFunction.LessEqual);
            root.AddComponent<MeshFilter>().sharedMesh=owner.mesh;root.AddComponent<MeshRenderer>().sharedMaterial=owner.material;
            return owner;
        }
        private void OnDestroy(){if(mesh)Destroy(mesh);if(material)Destroy(material);}
    }
}
