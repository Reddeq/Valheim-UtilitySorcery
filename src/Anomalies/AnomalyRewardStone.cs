using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace ReddeqsUtilitySorcery.Anomalies
{
    // Private low-poly standing-stone fragments, with genuinely closed
    // backs, broken lower edges and a planar face for the engraved symbol.
    internal sealed class AnomalyRewardStone : IDisposable
    {
        internal const float FaceDepth=.105f, Clearance=.60f;
        internal Mesh Mesh {get;private set;}
        internal Material Material {get;private set;}
        private Texture2D albedo, bump;

        internal static Vector2[] Outline(int index)
        {
            // Ordered CCW as seen from the inscribed face. Each stone has
            // different chips and a sloping, broken bottom, never a flat base.
            return index%2==0 ? new[]
            {
                new Vector2(.275f,.27f),new Vector2(.185f,.405f),new Vector2(.035f,.46f),
                new Vector2(-.15f,.405f),new Vector2(-.27f,.25f),new Vector2(-.335f,.075f),
                new Vector2(-.30f,-.21f),new Vector2(-.24f,-.36f),new Vector2(-.085f,-.45f),
                new Vector2(.075f,-.395f),new Vector2(.25f,-.33f),new Vector2(.335f,-.095f),
                new Vector2(.315f,.11f)
            } : new[]
            {
                new Vector2(.31f,.235f),new Vector2(.215f,.365f),new Vector2(.045f,.445f),
                new Vector2(-.075f,.425f),new Vector2(-.245f,.33f),new Vector2(-.305f,.14f),
                new Vector2(-.32f,-.115f),new Vector2(-.24f,-.315f),new Vector2(-.10f,-.395f),
                new Vector2(.065f,-.46f),new Vector2(.22f,-.35f),new Vector2(.29f,-.20f),
                new Vector2(.335f,.055f)
            };
        }

        internal static Vector3 RingPoint(Vector2 p,int i,int ring,int index)
        {
            float chip=.012f*Mathf.Sin(i*2.7f+index*1.6f);
            float scale=ring==0 ? .86f+chip : ring==3 ? .79f-chip : 1f;
            float depth=ring==0?FaceDepth:ring==1?.047f+chip:ring==2?-.054f+chip:-.102f;
            // Keep the entire front planar. Slightly offset the back to
            // suggest a naturally fractured slab rather than an extrusion.
            float drift=ring>=2?.015f*Mathf.Cos(i*1.7f+index):0f;
            return new Vector3(p.x*scale+drift,p.y*scale,depth);
        }

        internal AnomalyRewardStone(int index)
        {
            try
            {
                Mesh=CreateMesh(index);
                var shader=Shader.Find("Standard");
                if(!shader || !shader.isSupported)shader=Shader.Find("Diffuse");
                if(!shader || !shader.isSupported)throw new InvalidOperationException("No opaque stone shader.");
                Material=new Material(shader){name="US weathered granite",color=Color.white};
                CreateTextures(index);
                Material.mainTexture=albedo;
                if(Material.HasProperty("_Glossiness"))Material.SetFloat("_Glossiness",.09f);
                if(Material.HasProperty("_Metallic"))Material.SetFloat("_Metallic",0f);
                if(Material.HasProperty("_BumpMap"))
                {
                    Material.SetTexture("_BumpMap",bump);Material.SetFloat("_BumpScale",.8f);
                    Material.EnableKeyword("_NORMALMAP");
                }
            }
            catch { Dispose();throw; }
        }

        private static Mesh CreateMesh(int index)
        {
            var outline=Outline(index);
            var vertices=new List<Vector3>();var uvs=new List<Vector2>();var triangles=new List<int>();
            Vector2 FaceUV(Vector3 p)=>new Vector2(p.x/.80f+.5f,p.y/.98f+.5f);
            void Add(Vector3 p,Vector2 uv){vertices.Add(p);uvs.Add(uv);}
            // Face fan with outward winding. Separate face/bevel vertices
            // deliberately retain the faceted chipped rim under world light.
            for(int face=0;face<2;face++)
            {
                int ring=face==0?0:3;
                int first=vertices.Count;
                var center=new Vector3(0,0,face==0?FaceDepth:-.102f);
                Add(center,FaceUV(center));
                for(int i=0;i<outline.Length;i++)
                {
                    var p=RingPoint(outline[i],i,ring,index);Add(p,FaceUV(p));
                }
                for(int i=0;i<outline.Length;i++)
                {
                    int a=first+1+i,b=first+1+(i+1)%outline.Length;
                    triangles.Add(first);triangles.Add(face==0?a:b);triangles.Add(face==0?b:a);
                }
            }
            for(int ring=0;ring<3;ring++)
            for(int i=0;i<outline.Length;i++)
            {
                int j=(i+1)%outline.Length, first=vertices.Count;
                var a=RingPoint(outline[i],i,ring,index);
                var b=RingPoint(outline[i],i,ring+1,index);
                var c=RingPoint(outline[j],j,ring+1,index);
                var d=RingPoint(outline[j],j,ring,index);
                // Map each small edge with actual width/depth, not collapsed
                // XY UVs, so the stone's grain continues around its thickness.
                float u=(i*.213f+index*.17f)%1f, w=(d-a).magnitude*1.35f;
                float v=.23f+ring*.18f, h=(b-a).magnitude*1.35f;
                Add(a,new Vector2(u,v));Add(b,new Vector2(u,v+h));
                Add(c,new Vector2(u+w,v+h));Add(d,new Vector2(u+w,v));
                triangles.Add(first);triangles.Add(first+1);triangles.Add(first+2);
                triangles.Add(first);triangles.Add(first+2);triangles.Add(first+3);
            }
            var mesh=new Mesh{name="US closed chipped rune slab"};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
            mesh.UploadMeshData(true);return mesh;
        }

        private void CreateTextures(int index)
        {
            const int size=192;
            var height=new float[size*size];
            var colors=new Color32[height.Length];var normals=new Color32[height.Length];
            float offset=17.37f+index*31.83f;
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float u=x/(float)size,v=y/(float)size;
                float broad=Mathf.PerlinNoise(u*4f+offset,v*4f+3.1f);
                float mid=Mathf.PerlinNoise(u*13f+offset+9f,v*15f+11f);
                float fine=Mathf.PerlinNoise(u*43f+offset,v*47f+7f);
                float grit=Mathf.PerlinNoise(u*96f+offset,v*91f+19f);
                float fleck=Mathf.Clamp01((grit-.71f)*3.2f);
                float pit=Mathf.Clamp01((.27f-fine)*3.5f);
                float h=.40f*broad+.27f*mid+.18f*fine+.15f*grit-.12f*pit;
                height[y*size+x]=h;
                float value=Mathf.Clamp(.18f+.38f*h+.05f*fleck-.09f*pit,.13f,.54f);
                float patina=Mathf.Clamp01((broad-.62f)*2.1f)*Mathf.Clamp01(mid);
                // Muted charcoal-grey granite; faint grey-green weathering.
                colors[y*size+x]=new Color(value*(.97f-.12f*patina),value*(1f+.05f*patina),
                    value*(1.025f-.22f*patina),1f);
            }
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float dx=height[y*size+Math.Min(size-1,x+1)]-height[y*size+Math.Max(0,x-1)];
                float dy=height[Math.Min(size-1,y+1)*size+x]-height[Math.Max(0,y-1)*size+x];
                var n=new Vector3(-dx*3.2f,-dy*3.2f,1f).normalized;
                // Unity's unpacker accepts the alpha/green packed tangent
                // normal convention, including uncompressed runtime maps.
                normals[y*size+x]=new Color(1f,n.y*.5f+.5f,n.z*.5f+.5f,n.x*.5f+.5f);
            }
            albedo=new Texture2D(size,size,TextureFormat.RGBA32,true)
            {name="US granite diffuse",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            albedo.SetPixels32(colors);albedo.Apply(true,true);
            bump=new Texture2D(size,size,TextureFormat.RGBA32,true,true)
            {name="US granite relief",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
            bump.SetPixels32(normals);bump.Apply(true,true);
        }

        public void Dispose()
        {
            if(Mesh)Object.Destroy(Mesh);
            if(Material)Object.Destroy(Material);
            if(albedo)Object.Destroy(albedo);
            if(bump)Object.Destroy(bump);
            Mesh=null;Material=null;albedo=bump=null;
        }
    }
}