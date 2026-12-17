using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CassPrototype.EditorTools
{
    public static class CassInspect2
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();

            sb.AppendLine("[INSPECT] RENDER SETTINGS skybox=" + (RenderSettings.skybox != null ? RenderSettings.skybox.name : "null") +
                          " ambientMode=" + RenderSettings.ambientMode + " fog=" + RenderSettings.fog + " sun=" + (RenderSettings.sun != null ? RenderSettings.sun.name : "null"));
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>("Assets/Scenes/SampleScene/LightingSettings.lighting");
            if (ls == null) ls = AssetDatabase.LoadAssetAtPath<LightingSettings>("Assets/Settings/LightingSettings.lighting");
            sb.AppendLine("[INSPECT] LIGHTING ASSET=" + (ls != null ? ls.name : "none"));

            GameObject lighting = GameObject.Find("LightingOptions");
            if (lighting != null)
            {
                sb.AppendLine("[INSPECT] LIGHTINGOPTIONS active=" + lighting.activeSelf);
                Dump(lighting.transform, 0, sb);
            }
            else sb.AppendLine("[INSPECT] LightingOptions NOT FOUND");

            sb.AppendLine("[INSPECT] --- SCOOTER ---");
            GameObject scooter = GameObject.Find("Scooter");
            if (scooter != null) Dump(scooter.transform, 0, sb);
            else sb.AppendLine("[INSPECT] Scooter NOT FOUND");

            sb.AppendLine("[INSPECT] --- PLAYER ---");
            GameObject player = GameObject.Find("Player");
            if (player != null) Dump(player.transform, 0, sb);

            sb.AppendLine("[INSPECT] --- MESHES ---");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r.gameObject.name.Contains("STICKMAN") || r.transform.root.name == "Player")
                {
                    Mesh m = null;
                    if (r is SkinnedMeshRenderer smr) { m = smr.sharedMesh; sb.AppendLine("[INSPECT] SMR bones=" + (smr.bones != null ? smr.bones.Length : 0)); }
                    else if (r is MeshRenderer mr) { var mf = r.GetComponent<MeshFilter>(); if (mf != null) m = mf.sharedMesh; }
                    if (m == null) continue;
                    sb.AppendLine("[INSPECT] MESH " + m.name + " verts=" + m.vertexCount + " submeshes=" + m.subMeshCount + " readable=" + m.isReadable + " bounds=" + m.bounds.size.ToString("0.000") + " tris=" + m.triangles.Length / 3);
                    if (m.isReadable) DumpComponents(m, sb);
                }
            }

            sb.AppendLine("[INSPECT] --- GRIPS ---");
            foreach (string n in new[] { "GripLstl1", "GripRstl1", "Handlebarstl1", "STEERING_PIVOT", "RIDE_ANCHOR", "PLAYER_MODEL", "MODEL_ALIGN", "STICKMAN_MESH" })
            {
                GameObject g = GameObject.Find(n);
                if (g == null) { sb.AppendLine("[INSPECT] " + n + " missing"); continue; }
                var rend = g.GetComponentInChildren<Renderer>();
                sb.AppendLine("[INSPECT] " + n + " world=" + g.transform.position.ToString("0.000") + " rot=" + g.transform.eulerAngles.ToString("0.0") + " scale=" + g.transform.lossyScale.ToString("0.000") + (rend != null ? " bounds=" + rend.bounds.center.ToString("0.000") + "/" + rend.bounds.size.ToString("0.000") : ""));
            }

            Debug.Log(sb.ToString());
            Debug.Log("[INSPECT] DONE");
            EditorApplication.Exit(0);
        }

        static void Dump(Transform t, int depth, StringBuilder sb)
        {
            string pad = new string(' ', depth * 2);
            var comps = new List<string>();
            foreach (var c in t.GetComponents<Component>())
            {
                if (c == null) { comps.Add("NULL"); continue; }
                string extra = "";
                if (c is Light l) extra = " type=" + l.type + " color=" + l.color + " intensity=" + l.intensity + " shadows=" + l.shadows;
                if (c is Renderer rr) extra = " mat=" + (rr.sharedMaterial != null ? rr.sharedMaterial.name : "null") + " bounds=" + rr.bounds.size.ToString("0.0");
                if (c is Skybox s) extra = " skyboxMat=" + (s.material != null ? s.material.name : "null");
                if (c is Camera cam) extra = " clear=" + cam.clearFlags;
                if (c is Volume v) extra = " profile=" + (v.sharedProfile != null ? v.sharedProfile.name : "null");
                comps.Add(c.GetType().Name + extra);
            }
            sb.AppendLine("[INSPECT] " + pad + t.name + " active=" + t.gameObject.activeSelf + " world=" + t.position.ToString("0.000") + " | " + string.Join("; ", comps));
            for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1, sb);
        }

        static void DumpComponents(Mesh m, StringBuilder sb)
        {
            int[] tris = m.triangles;
            int n = m.vertexCount;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            System.Func<int,int> find = null;
            find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            for (int i = 0; i < tris.Length; i += 3)
            {
                int a = find(tris[i]), b = find(tris[i+1]), c = find(tris[i+2]);
                if (a != b) parent[a] = b;
                if (b != c) parent[b] = c;
            }
            var groups = new Dictionary<int, List<int>>();
            for (int i = 0; i < n; i++) { int r = find(i); if (!groups.ContainsKey(r)) groups[r] = new List<int>(); groups[r].Add(i); }
            Vector3[] v = m.vertices;
            sb.AppendLine("[INSPECT] COMPONENTS=" + groups.Count);
            int gi = 0;
            foreach (var kv in groups)
            {
                Vector3 min = new Vector3(9999,9999,9999), max = new Vector3(-9999,-9999,-9999);
                foreach (int i in kv.Value) { min = Vector3.Min(min, v[i]); max = Vector3.Max(max, v[i]); }
                sb.AppendLine("[INSPECT]   comp" + gi + " verts=" + kv.Value.Count + " min=" + min.ToString("0.000") + " max=" + max.ToString("0.000") + " center=" + ((min+max)*0.5f).ToString("0.000") + " size=" + (max-min).ToString("0.000"));
                gi++;
            }
        }
    }
}
