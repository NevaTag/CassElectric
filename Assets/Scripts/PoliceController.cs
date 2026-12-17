using UnityEngine;

namespace CassPrototype
{
    public enum PoliceRole
    {
        Patrol = 0,
        Chase = 1,
        Intercept = 2
    }

    // One radio car. The manager gives it a target point + target speed each tick
    // (chase target speed follows the rider's live speed up to the mode cap); the
    // controller handles steering, accel/brake and the handbrake cut-off hold.
    public class PoliceController : MonoBehaviour
    {
        public int unitIndex;
        public PoliceRole role = PoliceRole.Patrol;
        public float yaw;
        public float speed;
        public float targetSpeed;
        public Vector3 targetPoint;
        public int currentNode = -1;
        public int nextNode = -1;
        public int prevNode = -1;
        public bool chasing;
        public float holdTimer;
        public float holdYaw;
        public int interceptAxis;
        // Solid body footprint (metres), mirrored by the root BoxCollider and the
        // police manager's rider-touch test.
        public float halfWidth = 1.03f;
        public float halfLength = 2.25f;

        public float CurrentKmh => Mathf.Abs(speed) * 3.6f;
        public float TargetKmh => Mathf.Abs(targetSpeed) * 3.6f;
        public float ChaseCapKmh => GameSettings.PoliceChaseKmh(GameSettings.PoliceMode);
        public bool Holding => holdTimer > 0f;

        public void Step(float dt, float groundY)
        {
            if (dt <= 0f) return;
            Vector3 pos = transform.position;
            float dist;
            float desiredYaw;

            if (holdTimer > 0f)
            {
                // Parked across the lane: turn broadside and brake hard.
                holdTimer = Mathf.Max(0f, holdTimer - dt);
                desiredYaw = holdYaw;
                dist = 0f;
            }
            else
            {
                Vector3 to = targetPoint - pos;
                to.y = 0f;
                dist = to.magnitude;
                desiredYaw = dist > 0.05f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : yaw;
            }

            float diff = Mathf.DeltaAngle(yaw, desiredYaw);
            float turnRate = role == PoliceRole.Intercept ? 230f : (role == PoliceRole.Chase ? 165f : 140f);
            yaw += Mathf.Clamp(diff, -turnRate * dt, turnRate * dt);

            float wanted = holdTimer > 0f ? 0f : targetSpeed;
            if (holdTimer <= 0f)
            {
                if (Mathf.Abs(diff) > 48f && dist > 3.5f)
                    wanted = Mathf.Min(wanted, Mathf.Max(6.5f, dist * 0.75f));
                if (role == PoliceRole.Patrol && dist < 2.4f)
                    wanted = Mathf.Min(wanted, 2f);
                // Chase cars are deliberately not slowed near the rider: they are solid
                // and contact is what puts the rider down.
            }

            float rate = wanted > speed ? 11f : (holdTimer > 0f ? 44f : 24f);
            speed = Mathf.MoveTowards(speed, wanted, rate * dt);

            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            pos += fwd * speed * dt;
            pos.y = groundY;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }
}
