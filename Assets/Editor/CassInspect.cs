using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CassPrototype.EditorTools
{
    public static class CassInspect
    {
        const string OUT = @"C:\Users\GotDe\AppData\Local\Temp\opencode";

        public static void Inspect()
        {
            StringBuilder sb = new StringBuilder();
            GameObject pm = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/player model.fbx");
            sb.AppendLine("=== PLAYER MODEL ASSET ===");
            if (pm == null) sb.AppendLine("MISSING");
            else
            {
                GameObject inst = Object.Instantiate(pm);
                foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
                    sb.AppendLine("node: " + t.name + " parent=" + (t.parent ? t.parent.name : "-") + " lp=" + t.localPosition + " lr=" + t.localEulerAngles + " ls=" + t.localScale);
                Bounds b = new Bounds();
                bool has = false;
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    sb.AppendLine("renderer: " + r.name + " type=" + r.GetType().Name + " boundsCenter=" + r.bounds.center + " size=" + r.bounds.size + " mats=" + r.sharedMaterials.Length);
                    foreach (Material m in r.sharedMaterials) sb.AppendLine("   mat: " + (m ? (m.name + " shader=" + m.shader.name) : "null"));
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                        sb.AppendLine("   mesh: " + mf.sharedMesh.name + " verts=" + mf.sharedMesh.vertexCount + " submeshes=" + mf.sharedMesh.subMeshCount + " bounds=" + mf.sharedMesh.bounds.size);
                    if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
                }
                sb.AppendLine("TOTAL BOUNDS center=" + b.center + " size=" + b.size);
                RenderModel(inst, "front", new Vector3(0f, 0.5f, 1f), b);
                RenderModel(inst, "back", new Vector3(0f, 0.5f, -1f), b);
                RenderModel(inst, "left", new Vector3(-1f, 0.5f, 0f), b);
                RenderModel(inst, "right", new Vector3(1f, 0.5f, 0f), b);
                Object.DestroyImmediate(inst);
            }
            File.WriteAllText(Path.Combine(OUT, "inspect_model.txt"), sb.ToString());

            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            StringBuilder s2 = new StringBuilder();
            s2.AppendLine("=== SAMPLE SCENE ===");
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                s2.AppendLine("ROOT " + root.name + " active=" + root.activeSelf + " worldPos=" + root.transform.position + " rot=" + root.transform.eulerAngles + " scale=" + root.transform.lossyScale);
                foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                    s2.AppendLine("   R " + GetPath(r.transform) + " activeChain=" + r.gameObject.activeInHierarchy + " boundsC=" + r.bounds.center + " boundsS=" + r.bounds.size + " mat=" + (r.sharedMaterial ? r.sharedMaterial.name : "null") + " goWorld=" + r.transform.position);
                foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
                    s2.AppendLine("   C " + GetPath(c.transform) + " type=" + c.GetType().Name + " boundsC=" + c.bounds.center + " boundsS=" + c.bounds.size);
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.parent == null || t == root.transform) continue;
                    if (root.name == "Scooter" || root.name == "LightingOptions" || root.name == "Map")
                        s2.AppendLine("   T " + GetPath(t) + " worldPos=" + t.position + " worldRot=" + t.eulerAngles + " lossyScale=" + t.lossyScale + " active=" + t.gameObject.activeSelf);
                }
            }
            var camGo = GameObject.Find("Main Camera");
            if (camGo != null)
            {
                Camera cam = camGo.GetComponent<Camera>();
                s2.AppendLine("MainCamera pos=" + camGo.transform.position + " rot=" + camGo.transform.eulerAngles + " fov=" + cam.fieldOfView + " aspect=" + cam.aspect + " clip=" + cam.nearClipPlane + "/" + cam.farClipPlane + " target=" + cam.targetTexture);
            }
            File.WriteAllText(Path.Combine(OUT, "inspect_scene.txt"), s2.ToString());
            Debug.Log("[CASS INSPECT] done");
        }

        static string GetPath(Transform t)
        {
            StringBuilder sb = new StringBuilder(t.name);
            while (t.parent != null) { t = t.parent; sb.Insert(0, t.name + "/"); }
            return sb.ToString();
        }

        static void RenderModel(GameObject model, string tag, Vector3 dir, Bounds b)
        {
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameObject inst = Object.Instantiate(model);
                Bounds fb = new Bounds();
                bool has = false;
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
                {
                    if (!has) { fb = r.bounds; has = true; } else fb.Encapsulate(r.bounds);
                }
                // normalize into a clean copy
                float h = Mathf.Max(0.001f, fb.size.y);
                float maxDim = Mathf.Max(fb.size.x, Mathf.Max(fb.size.y, fb.size.z));
                Vector3 center = fb.center;

                GameObject camGo = new GameObject("cam");
                Camera cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<UniversalAdditionalCameraData>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.3f, 0.32f, 0.36f, 1f);
                cam.fieldOfView = 30f;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 100f;

                float dist = maxDim * 2.0f;
                Vector3 d = dir.normalized;
                Vector3 focus = center + Vector3.up * 0.0f;
                camGo.transform.position = focus + d * dist + Vector3.up * 0.1f * maxDim;
                camGo.transform.LookAt(focus);

                GameObject lightGo = new GameObject("sun");
                Light l = lightGo.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.4f;
                lightGo.transform.rotation = Quaternion.Euler(40f, 30f, 0f);

                var rt = new RenderTexture(640, 640, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(640, 640, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 640, 640), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(OUT, "preview_model_" + tag + ".png"), tex.EncodeToPNG());
                cam.targetTexture = null;
                RenderTexture.active = null;
            }
            catch (System.Exception e)
            {
                File.AppendAllText(Path.Combine(OUT, "inspect_model.txt"), "\nrender " + tag + " failed: " + e);
            }
        }
    }
}
