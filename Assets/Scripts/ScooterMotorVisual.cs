using UnityEngine;

namespace CassPrototype
{
    // Swaps the front wheel for a copy of the rear wheel when a motor pair is
    // fitted. The rear wheel mesh carries the hub motor, so the copy makes the
    // front hub read exactly like the back one without a second model import.
    //
    // Works on the local scooter and on the stripped remote proxies: every call
    // is idempotent, so a build change can flip the visual either way at runtime.
    public static class ScooterMotorVisual
    {
        public const string CloneName = "FRONT_MOTOR_VISUAL";
        const string RearWheelName = "RearWheelstl1";
        const string FrontWheelName = "FrontWheelstl1";

        public static bool Apply(Transform frontPivot, Transform rearPivot, bool pair)
        {
            if (frontPivot == null) return false;

            Transform clone = frontPivot.Find(CloneName);
            if (pair && clone == null && rearPivot != null)
                clone = Build(frontPivot, rearPivot);

            // The stock front wheel and the motor copy are never visible together.
            for (int i = 0; i < frontPivot.childCount; i++)
            {
                Transform child = frontPivot.GetChild(i);
                if (child == null || child == clone) continue;
                child.gameObject.SetActive(!pair);
            }
            if (clone != null) clone.gameObject.SetActive(pair);
            return pair && clone != null;
        }

        static Transform Build(Transform frontPivot, Transform rearPivot)
        {
            Transform source = FindWheel(rearPivot);
            if (source == null) return null;

            GameObject clone = Object.Instantiate(source.gameObject, frontPivot, false);
            clone.name = CloneName;
            clone.transform.localRotation = source.localRotation;
            clone.transform.localScale = source.localScale;
            StripRuntimeComponents(clone);
            SetLayerRecursive(clone, frontPivot.gameObject.layer);

            // The two wheel meshes have different local origins, so centre the
            // copy on the front axle instead of copying the rear local position.
            Bounds bounds;
            if (TryBounds(clone, out bounds))
                clone.transform.position += frontPivot.position - bounds.center;

            return clone.transform;
        }

        static Transform FindWheel(Transform pivot)
        {
            Transform named = FindDeep(pivot, RearWheelName);
            if (named != null && named.GetComponentInChildren<Renderer>(true) != null) return named;

            Transform best = null;
            float bestVolume = -1f;
            Renderer[] renderers = pivot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Vector3 size = r.bounds.size;
                float volume = size.x * size.y * size.z;
                if (volume <= bestVolume) continue;
                bestVolume = volume;
                best = r.transform;
            }
            return best;
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        static bool TryBounds(GameObject root, out Bounds bounds)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool any = false;
            bounds = new Bounds(root.transform.position, Vector3.zero);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled) continue;
                if (!any)
                {
                    bounds = r.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return any;
        }

        static void StripRuntimeComponents(GameObject root)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) Object.DestroyImmediate(colliders[i]);

            Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < bodies.Length; i++) Object.DestroyImmediate(bodies[i]);

            AudioSource[] audio = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < audio.Length; i++) Object.DestroyImmediate(audio[i]);

            Light[] lights = root.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++) Object.DestroyImmediate(lights[i]);

            MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++) Object.DestroyImmediate(behaviours[i]);
        }

        static void SetLayerRecursive(GameObject root, int layer)
        {
            root.layer = layer;
            for (int i = 0; i < root.transform.childCount; i++)
                SetLayerRecursive(root.transform.GetChild(i).gameObject, layer);
        }
    }
}
