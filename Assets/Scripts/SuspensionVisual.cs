using UnityEngine;

namespace CassPrototype
{
    // Drives one wheel + its suspension arm: spin from speed, vertical travel from
    // compression, optional swingarm angle. Lives on the scooter root (two instances,
    // one per wheel).
    public class SuspensionVisual : MonoBehaviour
    {
        public Transform wheelPivot;
        public Transform armPivot;
        public float wheelRadius = 0.135f;
        public float maxTravel = 0.055f;
        public float armAngle = 9f;

        Vector3 wheelRestPos;
        Quaternion armRestRot;
        float compression;
        float spin;

        void Awake()
        {
            if (wheelPivot != null) wheelRestPos = wheelPivot.localPosition;
            if (armPivot != null) armRestRot = armPivot.localRotation;
        }

        public void Tick(float speedMps, float compression01, float dt)
        {
            if (wheelPivot == null) return;

            compression01 = Mathf.Clamp01(compression01);
            compression = Mathf.Lerp(compression, compression01, 1f - Mathf.Exp(-16f * dt));

            spin = Mathf.Repeat(spin + speedMps * dt * Mathf.Rad2Deg / Mathf.Max(0.02f, wheelRadius), 360f);

            wheelPivot.localRotation = Quaternion.Euler(spin, 0f, 0f);
            wheelPivot.localPosition = wheelRestPos + Vector3.up * (compression * maxTravel);

            if (armPivot != null)
                armPivot.localRotation = armRestRot * Quaternion.Euler(-compression * armAngle, 0f, 0f);
        }
    }
}
