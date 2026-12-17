using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    public static class CassInspect3
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            StringBuilder sb = new StringBuilder();
            GameObject scooter = GameObject.Find("Scooter");
            GameObject player = GameObject.Find("Player");
            if (scooter == null || player == null) { Debug.Log("[I3] missing roots"); EditorApplication.Exit(1); return; }

            Transform sr = scooter.transform;
            sb.AppendLine("[I3] scooter world=" + sr.position.ToString("0.000") + " rot=" + sr.eulerAngles.ToString("0.0") + " scale=" + sr.lossyScale.ToString("0.000"));
            sb.AppendLine("[I3] --- SCOOTER RENDERERS (world center / size, scooter-local center) ---");
            foreach (Renderer r in sr.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "GRIP_L" || r.name == "GRIP_R") continue;
                Bounds b = r.bounds;
                Vector3 lc = sr.InverseTransformPoint(b.center);
                sb.AppendLine("[I3] R " + r.name + " | wc=" + b.center.ToString("0.000") + " ws=" + b.size.ToString("0.000") + " | lc=" + lc.ToString("0.000") + " parent=" + (r.transform.parent != null ? r.transform.parent.name : "-"));
            }

            sb.AppendLine("[I3] --- SCOOTER COLLIDERS ---");
            foreach (Collider c in sr.GetComponentsInChildren<Collider>(true))
            {
                Bounds b = c.bounds;
                sb.AppendLine("[I3] C " + c.name + " type=" + c.GetType().Name + " wc=" + b.center.ToString("0.000") + " ws=" + b.size.ToString("0.000") + " lc=" + sr.InverseTransformPoint(b.center).ToString("0.000"));
            }

            sb.AppendLine("[I3] --- SPECIAL TRANSFORMS (scooter-local) ---");
            foreach (string n in new[] { "RIDE_ANCHOR", "STEERING_PIVOT", "WHEEL_REAR_PIVOT", "WHEEL_FRONT_PIVOT", "GRIP_L", "GRIP_R" })
            {
                Transform t = FindDeep(sr, n);
                if (t == null) { sb.AppendLine("[I3] T " + n + " MISSING"); continue; }
                sb.AppendLine("[I3] T " + n + " world=" + t.position.ToString("0.000") + " localInScooter=" + sr.InverseTransformPoint(t.position).ToString("0.000"));
            }

            sb.AppendLine("[I3] --- PLAYER MODEL MESH ---");
            Transform meshT = player.transform.Find("PLAYER_MODEL");
            MeshFilter mf = meshT != null ? meshT.GetComponentInChildren<MeshFilter>(true) : null;
            if (mf != null)
            {
                Mesh m = mf.sharedMesh;
                sb.AppendLine("[I3] mesh=" + m.name + " readable=" + m.isReadable + " xformPos=" + mf.transform.position.ToString("0.000") + " worldScale=" + mf.transform.lossyScale.ToString("0.000") + " worldRot=" + mf.transform.eulerAngles.ToString("0.0"));
                Matrix4x4 M = mf.transform.localToWorldMatrix;
                Vector3[] v = m.vertices;
                // component id ranges from earlier inspection (by min/max match)
                int[][] comps = new int[][]
                {
                    new[] {0}, // legs/body placeholder computed by bounds below
                };
                // Classify vertices by simple rules and print world bounds of groups.
                Vector3 lmin = new Vector3(999, 999, 999), lmax = new Vector3(-999, -999, -999);
                foreach (Vector3 p in v) { lmin = Vector3.Min(lmin, p); lmax = Vector3.Max(lmax, p); }
                sb.AppendLine("[I3] mesh local bounds min=" + lmin.ToString("0.000") + " max=" + lmax.ToString("0.000"));
                Vector3 wl = M.MultiplyPoint3x4(lmin), wh = M.MultiplyPoint3x4(lmax);
                sb.AppendLine("[I3] mesh corners world min=" + Vector3.Min(wl, wh).ToString("0.000") + " max=" + Vector3.Max(wl, wh).ToString("0.000"));

                // connected components, print world-space center/size of each
                int[] tris = m.triangles; int n = m.vertexCount;
                int[] parent = new int[n]; for (int i = 0; i < n; i++) parent[i] = i;
                System.Func<int, int> find = null;
                find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
                for (int i = 0; i < tris.Length; i += 3) { int a = find(tris[i]), b = find(tris[i + 1]), c = find(tris[i + 2]); if (a != b) parent[a] = b; if (b != c) parent[b] = c; }
                for (int i = 0; i < n; i++) parent[i] = find(i);
                var groups = new System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<int>>();
                for (int i = 0; i < n; i++) { int r = parent[i]; if (!groups.ContainsKey(r)) groups[r] = new System.Collections.Generic.List<int>(); groups[r].Add(i); }
                int gi = 0;
                foreach (var kv in groups)
                {
                    Vector3 mn = new Vector3(999, 999, 999), mx = new Vector3(-999, -999, -999);
                    foreach (int i in kv.Value) { Vector3 wp = M.MultiplyPoint3x4(v[i]); mn = Vector3.Min(mn, wp); mx = Vector3.Max(mx, wp); }
                    sb.AppendLine("[I3] COMP" + gi + " verts=" + kv.Value.Count + " wmin=" + mn.ToString("0.000") + " wmax=" + mx.ToString("0.000") + " wsize=" + (mx - mn).ToString("0.000") + " playerLocalCenter=" + player.transform.InverseTransformPoint((mn + mx) * 0.5f).ToString("0.000"));
                    gi++;
                }
            }
            Debug.Log(sb.ToString());
            Debug.Log("[I3] DONE");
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
