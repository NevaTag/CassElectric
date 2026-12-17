using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    public static class CassInspectMesh
    {
        public static void Run()
        {
            string path = "Assets/player model.fbx";
            ModelImporter mi = AssetImporter.GetAtPath(path) as ModelImporter;
            Debug.Log("[MESH] importer=" + (mi != null) + " readable=" + (mi != null ? mi.isReadable.ToString() : "?") + " importNormals=" + (mi != null ? mi.importNormals.ToString() : "?"));
            if (mi != null && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); Debug.Log("[MESH] set readable true"); }
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (fbx == null) { Debug.Log("[MESH] no fbx"); EditorApplication.Exit(1); return; }
            var sb = new StringBuilder();
            foreach (var mf in fbx.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh m = mf.sharedMesh; if (m == null) continue;
                sb.AppendLine("[MESH] " + mf.name + " mesh=" + m.name + " verts=" + m.vertexCount + " readable=" + m.isReadable + " bounds=" + m.bounds.size.ToString("0.000") + " sub=" + m.subMeshCount);
                if (!m.isReadable) continue;
                int[] tris = m.triangles; int n = m.vertexCount;
                int[] parent = new int[n]; for (int i=0;i<n;i++) parent[i]=i;
                System.Func<int,int> find = null;
                find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
                for (int i=0;i<tris.Length;i+=3){ int a=find(tris[i]), b=find(tris[i+1]), c=find(tris[i+2]); if(a!=b) parent[a]=b; if(b!=c) parent[b]=c; }
                var groups = new Dictionary<int,List<int>>();
                for (int i=0;i<n;i++){ int r=find(i); if(!groups.ContainsKey(r)) groups[r]=new List<int>(); groups[r].Add(i); }
                Vector3[] v = m.vertices;
                sb.AppendLine("[MESH] COMPONENTS=" + groups.Count);
                int gi=0;
                foreach (var kv in groups)
                {
                    Vector3 min=new Vector3(9999,9999,9999), max=new Vector3(-9999,-9999,-9999);
                    foreach(int i in kv.Value){ min=Vector3.Min(min,v[i]); max=Vector3.Max(max,v[i]); }
                    sb.AppendLine("[MESH]   comp"+gi+" verts="+kv.Value.Count+" min="+min.ToString("0.000")+" max="+max.ToString("0.000")+" center="+((min+max)*0.5f).ToString("0.000")+" size="+(max-min).ToString("0.000"));
                    gi++;
                }
                sb.AppendLine("[MESH] BIND root local pos=" + mf.transform.localPosition.ToString("0.000") + " rot=" + mf.transform.localEulerAngles.ToString("0.0") + " scale=" + mf.transform.localScale.ToString("0.000"));
            }
            Debug.Log(sb.ToString());
            Debug.Log("[MESH] DONE");
            EditorApplication.Exit(0);
        }
    }
}
