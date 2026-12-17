using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    public static class CassInspect4
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            GameObject scooter = GameObject.Find("Scooter");
            Transform sr = scooter.transform;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[I4] rear geometry in SCOOTER-LOCAL space (x across, y up, z forward +)");
            foreach (string name in new[] { "Framestl1", "Framestl0011", "Deckmatstl1", "RearSwingarmstl1", "Rearswingarmhinge1", "FrontSwingarmstl1" })
            {
                Transform t = FindDeep(sr, name);
                if (t == null) { sb.AppendLine("[I4] " + name + " MISSING"); continue; }
                MeshFilter mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) { sb.AppendLine("[I4] " + name + " no mesh"); continue; }
                Mesh m = mf.sharedMesh;
                sb.AppendLine("[I4] === " + name + " verts=" + m.vertexCount + " readable=" + m.isReadable + " ===");
                if (!m.isReadable) continue;
                Vector3[] vs = m.vertices;
                Matrix4x4 M = sr.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                // bins along z of width 0.06, record top surface (max y), y-range, x-range
                var bins = new SortedDictionary<int, float[]>();
                foreach (Vector3 v in vs)
                {
                    Vector3 p = M.MultiplyPoint3x4(v);
                    int b = Mathf.FloorToInt(p.z / 0.06f);
                    float[] a;
                    if (!bins.TryGetValue(b, out a)) { a = new[] { 999f, -999f, 999f, -999f, 999f, -999f }; bins[b] = a; }
                    a[0] = Mathf.Min(a[0], p.x); a[1] = Mathf.Max(a[1], p.x);
                    a[2] = Mathf.Min(a[2], p.y); a[3] = Mathf.Max(a[3], p.y);
                    a[4] = Mathf.Min(a[4], p.z); a[5] = Mathf.Max(a[5], p.z);
                }
                foreach (var kv in bins)
                {
                    if (kv.Key < -16 || kv.Key > 8) continue;
                    float[] a = kv.Value;
                    sb.AppendLine("[I4]   zbin " + (kv.Key * 0.06f).ToString("0.00") + ".." + ((kv.Key + 1) * 0.06f).ToString("0.00") +
                                  " x[" + a[0].ToString("0.000") + "," + a[1].ToString("0.000") + "]" +
                                  " y[" + a[2].ToString("0.000") + "," + a[3].ToString("0.000") + "]");
                }
            }
            Debug.Log(sb.ToString());
            Debug.Log("[I4] DONE");
            EditorApplication.Exit(0);
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { Transform t = FindDeep(c, name); if (t != null) return t; }
            return null;
        }
    }
}
