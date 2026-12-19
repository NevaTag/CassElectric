using UnityEngine;
using UnityEngine.InputSystem;

namespace CassPrototype
{
    // Transform-driven arcade scooter controller built for SampleScene's G4 rig.
    //  - W/S speed, A/D steering, ground follow + gravity
    //  - Real wheelie dynamics: throttle lifts the front, gravity pulls it back,
    //    S (rear brake) slams it down. Hold W too long at speed and it loops over:
    //    past loopOutAngle the balance is lost, the bike flips back to loopCrashAngle
    //    and the rider goes down (crash state, slide, recovery).
    //  - Hitting a wall above wallCrashSpeed also crashes; below it just stops dead.
    //  - Tricks: 1 one-hander, 2 no-hander, 3 feet swap (stance only, no multiplier
    //    weight, overlaps with the arm tricks), 4 handlebar stand (rider climbs onto
    //    the handlebars and balances in a T-pose while the scooter still drives).
    //    Arm tricks raise the multiplier cap: default 2.0x, one-hander 2.2x,
    //    no-hander 2.5x.
    //  - Shift latches a wheelie: once Shift+W has lifted the front, holding W
    //    alone keeps the wheelie up until W is released, S is tapped or it crashes.
    public class ScooterController : MonoBehaviour
    {
        [Header("VISUAL RIG")]
        public Transform steeringPivot;
        public SuspensionVisual frontSuspension;
        public SuspensionVisual rearSuspension;
        public Transform rideAnchor;
        public Transform frontWheelPivot;
        public Transform rearWheelPivot;
        public PlayerRig rig;
        public CashLevelSystem economy;

        [Header("GEOMETRY (metres)")]
        public float rearAxleOffset = 0.70f;
        public float rideHeight = 0.02f;
        public float frontWheelRadius = 0.21f;
        public float rearWheelRadius = 0.21f;

        [Header("DRIVE TUNING")]
        // Acceleration and braking come from GameSettings (pause SETTINGS sliders, 10-70,
        // default 40, 70 = the stock 9.5 m/s^2 / 18 m/s^2 feel).
        public float coastDeceleration = 1.4f;
        public float reverseAcceleration = 3.5f;
        public float reverseMaxSpeed = 2.4f;
        public float steeringYawRate = 78f;
        public float maxSteerVisualAngle = 26f;

        [Header("WHEELIE PHYSICS")]
        public float wheelieMinSpeed = 7f;
        public float wheelieLiftTorque = 310f;      // deg/s^2 from throttle
        public float gravityTorque = 380f;          // deg/s^2 pulling the front down
        public float wheelieDamping = 2.0f;         // 1/s
        public float lowSpeedDropTorque = 90f;      // deg/s^2 when not holding Shift
        public float rearBrakeTorque = 520f;        // deg/s^2 from S while holding Shift
        public float loopOutAngle = 62f;            // past balance point: loop-over starts
        public float maxWheelieAngle = 76f;         // normal wheelie ceiling before loop-over
        public float loopCrashAngle = 112f;         // tip-over angle where the bike goes down
        public float loopOverTorque = 430f;         // deg/s^2 acceleration once past balance
        public float speedLiftBase = 0.80f;         // lift scale at 0 speed
        public float speedLiftGain = 0.35f;         // extra lift at max speed
        public float steerWobbleTorque = 28f;

        [Header("CRASH + RECOVERY")]
        public float crashDuration = 1.8f;          // seconds down before the rider remounts
        public float recoveryDuration = 0.35f;      // upright blend after the crash
        public float crashFriction = 14f;           // m/s^2 slide decay while down
        public float crashYawSpin = 34f;            // deg/s yaw drift during the slide
        public float crashRollDeg = 68f;            // lean onto the side while down
        public float crashRollSpring = 130f;        // roll spring pull to the down angle (1/s^2)
        public float crashRollDamp = 13f;           // roll spring damping (1/s); underdamped -> bounce past 68 deg
        public float crashPitchDeg = 9f;            // nose-down pitch while down
        public float crashPitchSpring = 90f;        // pitch spring (1/s^2)
        public float crashPitchDamp = 12f;          // pitch damping (1/s)
        public float crashLateralSlide = 0.45f;     // fraction of impact speed that skids sideways
        public float crashLateralFriction = 18f;    // m/s^2 sideways skid decay
        public float wallCrashBounce = 0.18f;       // fraction of wall impact reflected back off the wall
        public float crashBounceMinSpeed = 5.5f;    // m/s wall impact needed for the hop
        public float crashBounceScale = 2.0f;       // hop m/s per m/s of impact above the minimum
        public float crashBounceGravity = 22f;      // m/s^2 pulling the hop back down
        public float crashSpinMax = 120f;           // deg/s peak yaw spin on a hard hit
        public float wallCrashSpeed = 6f;           // m/s impact needed for a wall crash

        [Header("DISMOUNT")]
        public float dismountStopDecel = 80f;       // m/s^2: a parked scooter stops dead and stays put

        [Header("GROUND")]
        public float groundFollowSpeed = 14f;
        public float groundProbeUp = 1.2f;
        public float groundProbeDown = 4f;
        public float gravity = 20f;
        public LayerMask groundMask = 1;

        [Header("JUMP (SPACE)")]
        public float jumpSpeed = 6.4f;           // m/s launch: about 0.9 m at the default rise gravity
        public float riseGravity = 26f;          // m/s^2 while the hop is still climbing
        public float fallGravity = 34f;          // m/s^2 on the way down: heavier, snappier landing
        public float jumpCutGravity = 62f;       // m/s^2 when Space is released early (short hop)
        public float airSteerScale = 0.45f;      // steering authority while off the ground
        public float airDrag = 0.6f;             // m/s^2 forward drag while airborne
        public float landCompressScale = 0.05f;  // suspension squash per m/s of landing speed

        [Header("OBSTACLES")]
        public LayerMask obstacleMask = 1;
        public float obstacleRadius = 0.30f;        // sphere radius swept ahead of the deck
        public float obstacleHeight = 0.80f;        // sphere centre above the ride plane (clears kerbs)
        public float obstacleFrontOffset = 1.05f;   // front wheel reach ahead of the rear contact point
        public float obstacleSkin = 0.05f;          // stop this far short of the wall
        // Surfaces at or below this normal Y (0 = vertical wall, 1 = flat ground) count as
        // obstacles. Sloped terrain, hills and ramps are ground, not walls.
        public float obstacleMaxNormalY = 0.55f;

        public bool IsMounted { get; set; }
        public float SpeedMps { get; private set; }
        public float CurrentKmh => Mathf.Abs(SpeedMps) * 3.6f;
        public float WheelieAngle => wheelieDeg;
        public float WheelieRate => wheelieRate;
        public bool WheelieActive => grounded && wheelieDeg > 6f;
        public bool WheelieLatched => wheelieLatched;
        public bool HandlebarStandActive => rig != null && rig.HandlebarStanding;
        public bool IsLoopingOut => loopout;
        public bool IsLoopingOver => loopout && !crashed;
        public bool IsCrashed => crashed;
        public bool IsRecovering => recovering;
        // Police hold: after the slide the rider stays down until W gets them back on.
        public bool IsAwaitingRemount => crashed && policeHold && !remountRequested && crashTimer <= 0f;
        public bool RemountRequested => remountRequested;
        public float CrashTimer => crashTimer;
        public float CrashRoll => crashRoll;
        public float CrashPitch => crashPitch;
        public float CrashBounce => crashBounce;
        public float CrashLateralSpeed => crashLateral;
        public int CrashCount => crashCount;
        public bool IsGrounded => grounded;
        public bool IsAirborne => airborne;
        public float AirTime => airTime;
        public float LandCompress => landCompress;
        public float GroundHeight => groundPos.y;

        float yaw;
        float steerInput;
        float steerVisual;
        float wheelieDeg;
        float wheelieRate;
        float leanRoll;
        float verticalVelocity;
        Vector3 groundPos;
        bool grounded;
        bool loopout;
        bool lockout;
        bool wheelieAnnounced;
        bool wheelieLatched;
        bool crashed;
        bool recovering;
        float crashTimer;
        float recoverTimer;
        float crashRoll;
        float crashRollVel;
        float crashPitch;
        float crashPitchVel;
        float crashLateral;
        float crashBounce;
        float crashBounceVel;
        float crashYawRate;
        float crashImpact;
        int crashSide = 1;
        int crashCount;
        bool policeHold;
        bool remountRequested;
        bool wasMounted;
        bool airborne;
        bool jumpHeld;
        bool jumpHeldPrev;
        float airTime;
        float landCompress;
        bool trick1Held, trick2Held, feetSwapHeld, trick4Held;
        readonly RaycastHit[] wallHits = new RaycastHit[16];

        static bool IsGroundMesh(string name)
        {
            return name == "OFFROAD" || name == "ROADS" || name == "SIDEWALKS" ||
                   name == "HIGHWAY" || name == "BRIDGE" || name == "Cube" || name == "RIVER";
        }

        // Finds the nearest wall-like hit on the swept path. Walkable ground (hills,
        // offroad slopes, road ramps, kerbs) is ignored so terrain never reads as a wall.
        bool FindWallHit(Vector3 probe, Vector3 moveDir, float distance, out float hitDistance)
        {
            hitDistance = float.MaxValue;
            bool blocked = false;
            int count = Physics.SphereCastNonAlloc(probe, obstacleRadius, moveDir, wallHits, distance,
                obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count && i < wallHits.Length; i++)
            {
                RaycastHit h = wallHits[i];
                if (h.collider == null) continue;
                if (h.normal.y > obstacleMaxNormalY) continue;
                if (IsGroundMesh(h.collider.gameObject.name)) continue;
                if (h.distance < hitDistance)
                {
                    hitDistance = h.distance;
                    blocked = true;
                }
            }
            return blocked;
        }

        void Start()
        {
            yaw = transform.eulerAngles.y;
            groundPos = transform.position - Vector3.up * rideHeight;
            grounded = false;
            wheelieDeg = 0f;
            wheelieRate = 0f;
            ApplyUpgradeVisuals();
            ScooterUpgrades.Changed += ApplyUpgradeVisuals;
        }

        void OnDestroy()
        {
            ScooterUpgrades.Changed -= ApplyUpgradeVisuals;
        }

        // A fitted motor pair puts a hub motor in the front wheel. The visual is a
        // copy of the rear wheel mesh, so the two ends read identically.
        void ApplyUpgradeVisuals()
        {
            bool pair = ScooterUpgrades.EquippedCount(UpgradeSection.MOTOR) >= ScooterUpgrades.MaxPairCount;
            ScooterMotorVisual.Apply(frontWheelPivot, rearWheelPivot, pair);
        }

        // Hard placement used by the garage spawner and the smoke test. Everything the
        // controller owns is reset, so a warp never leaves a stale crash or wheelie
        // state driving the scooter away from the bay it was just put in.
        public void WarpTo(Vector3 groundPoint, float yawDegrees)
        {
            yaw = yawDegrees;
            groundPos = groundPoint;
            transform.position = groundPos + Vector3.up * rideHeight;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            SpeedMps = 0f;
            steerInput = 0f;
            steerVisual = 0f;
            wheelieDeg = 0f;
            wheelieRate = 0f;
            leanRoll = 0f;
            verticalVelocity = 0f;
            grounded = false;
            loopout = false;
            lockout = false;
            wheelieAnnounced = false;
            wheelieLatched = false;
            crashed = false;
            recovering = false;
            crashTimer = 0f;
            recoverTimer = 0f;
            crashRoll = 0f;
            crashRollVel = 0f;
            crashPitch = 0f;
            crashPitchVel = 0f;
            crashLateral = 0f;
            crashBounce = 0f;
            crashBounceVel = 0f;
            crashYawRate = 0f;
            crashImpact = 0f;
            airborne = false;
            airTime = 0f;
            landCompress = 0f;
            policeHold = false;
            remountRequested = false;
            trick1Held = false;
            trick2Held = false;
            feetSwapHeld = false;
            trick4Held = false;

            if (rig != null)
            {
                rig.ResetStunts();
                rig.Crashed = false;
                rig.Mounted = IsMounted;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Keyboard kb = Keyboard.current;
            bool riding = IsMounted && !PauseMenu.IsPaused && !CassNetworkUI.BlocksGameplay;
            bool controlsLive = riding && !crashed && !recovering && !loopout;

            bool w = false, s = false, a = false, d = false, shift = false;
            bool trick1Now = false, trick2Now = false, feetSwapNow = false, trick4Now = false;
            bool jumpNow = false;
            if (riding && kb != null)
            {
                shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jumpHeld = kb.spaceKey.isPressed;
                jumpNow = jumpHeld;

                if (controlsLive)
                {
                    w = kb.wKey.isPressed;
                    s = kb.sKey.isPressed;
                    a = kb.aKey.isPressed;
                    d = kb.dKey.isPressed;
                    // Space hops the scooter; edge-detected so one press is one hop.
                    if (jumpNow && !jumpHeldPrev && grounded && !airborne) Jump();
                    // Edge-detect the trick keys on held state: one press is one toggle
                    // even if the input system updates more than once in a frame.
                    trick1Now = kb.digit1Key.isPressed;
                    trick2Now = kb.digit2Key.isPressed;
                    feetSwapNow = kb.digit3Key.isPressed;
                    trick4Now = kb.digit4Key.isPressed;

                    if (rig != null)
                    {
                        if (trick1Now && !trick1Held) ToggleArmTrick(ArmPose.ONE_HANDER, "ONE-HANDER", 1.0f);
                        if (trick2Now && !trick2Held) ToggleArmTrick(ArmPose.NO_HANDER, "NO-HANDER", 1.6f);
                        // Feet swap is a stance change only: no heat, no cash, no cap.
                        // It never resets Arms, so it overlaps one-hander / no-hander.
                        if (feetSwapNow && !feetSwapHeld) rig.ToggleFeetSwap();
                        if (trick4Now && !trick4Held) ToggleHandlebarStand();
                    }
                }
            }
            trick1Held = trick1Now;
            trick2Held = trick2Now;
            feetSwapHeld = feetSwapNow;
            trick4Held = trick4Now;
            jumpHeldPrev = jumpNow;
            bool wHeldRaw = riding && kb != null && kb.wKey.isPressed;

            float maxMps = Mathf.Max(1f, GameSettings.MaxSpeedMs);
            float acceleration = GameSettings.AccelerationMs2;
            float brakeDeceleration = GameSettings.BrakeDecelerationMs2;
            float speed = SpeedMps;
            float speedAtStart = SpeedMps;

            // ---- THROTTLE / BRAKE / REVERSE ----
            if (!crashed && !recovering && !loopout && !airborne)
            {
                if (w && !s)
                {
                    if (speed < 0f)
                        speed = Mathf.MoveTowards(speed, 0f, brakeDeceleration * dt);
                    else
                    {
                        float ratio = Mathf.Clamp01(speed / maxMps);
                        float accel = acceleration * (1f - 0.72f * ratio);
                        speed = Mathf.Min(maxMps, speed + accel * dt);
                    }
                }
                else if (s && !w)
                {
                    if (speed > 0.25f)
                        speed = Mathf.MoveTowards(speed, 0f, brakeDeceleration * dt);
                    else
                        speed = Mathf.Max(-reverseMaxSpeed, speed - reverseAcceleration * dt);
                }
                else if (w && s)
                {
                    speed = Mathf.MoveTowards(speed, 0f, brakeDeceleration * dt);
                }
                else
                {
                    speed = Mathf.MoveTowards(speed, 0f, coastDeceleration * dt);
                }

                if (speed > maxMps)
                    speed = Mathf.MoveTowards(speed, maxMps, brakeDeceleration * dt);
            }
            else if (airborne)
            {
                // No tyre on the road: keep the launch speed, just bleed a little drag.
                speed = Mathf.MoveTowards(speed, 0f, airDrag * dt);
            }

            // ---- STEERING ----
            float targetSteer = (!crashed && !recovering && !loopout) ? ((d ? 1f : 0f) - (a ? 1f : 0f)) : 0f;
            steerInput = Mathf.MoveTowards(steerInput, targetSteer, 6f * dt);

            float speedAbs = Mathf.Abs(speed);
            float turnFactor = Mathf.Clamp01(speedAbs / 5f);            // no pivoting on the spot
            float highSpeedTaper = Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(speedAbs / maxMps));
            float dir = speed >= 0f ? 1f : -1f;
            if (!crashed && !recovering)
                yaw += steerInput * steeringYawRate * turnFactor * highSpeedTaper * dir * (airborne ? airSteerScale : 1f) * dt;

            steerVisual = Mathf.MoveTowards(steerVisual, steerInput * maxSteerVisualAngle, 240f * dt);
            if (steeringPivot != null)
                steeringPivot.localRotation = Quaternion.Euler(0f, steerVisual, 0f);

            // ---- CRASH STATE (down + recovery) ----
            if (crashed)
            {
                crashTimer = Mathf.Max(0f, crashTimer - dt);
                speed = Mathf.MoveTowards(speed, 0f, crashFriction * dt);
                crashLateral = Mathf.MoveTowards(crashLateral, 0f, crashLateralFriction * dt);
                float slide01 = Mathf.Clamp01((Mathf.Abs(speed) + Mathf.Abs(crashLateral)) / 8f);
                yaw += crashYawRate * slide01 * dt;
                crashYawRate = Mathf.MoveTowards(crashYawRate, 0f, 110f * dt);

                // Roll: underdamped spring kicks the bike onto its side, rolls it
                // past the rest angle and lets it settle with a short bounce.
                float rollTarget = crashSide * crashRollDeg;
                crashRollVel += ((rollTarget - crashRoll) * crashRollSpring - crashRollVel * crashRollDamp) * dt;
                crashRoll += crashRollVel * dt;

                // Nose drops onto the deck while down and settles with the same spring feel.
                crashPitchVel += ((crashPitchDeg - crashPitch) * crashPitchSpring - crashPitchVel * crashPitchDamp) * dt;
                crashPitch += crashPitchVel * dt;

                // Hard wall hits hop the bike once; gravity brings it back down.
                if (crashBounce > 0f || crashBounceVel > 0f)
                {
                    crashBounceVel -= crashBounceGravity * dt;
                    crashBounce += crashBounceVel * dt;
                    if (crashBounce <= 0f) { crashBounce = 0f; crashBounceVel = 0f; }
                }

                // The tail settles on the deck while the bike slides.
                wheelieDeg = Mathf.MoveTowards(wheelieDeg, wheelieDeg > 15f ? maxWheelieAngle : 0f, 150f * dt);
                wheelieRate = 0f;
                // While police have the rider: W gets them back on. Latch the request
                // so a tap during the slide still counts once the bike has stopped.
                if (policeHold && wHeldRaw) remountRequested = true;
                if (crashTimer <= 0f && (!policeHold || remountRequested)) EndCrash();
            }
            else if (recovering)
            {
                recoverTimer -= dt;
                speed = 0f;
                crashRollVel = 0f;
                crashPitchVel = 0f;
                crashBounce = 0f;
                crashBounceVel = 0f;
                crashLateral = Mathf.MoveTowards(crashLateral, 0f, 6f * dt);
                crashRoll = Mathf.MoveTowards(crashRoll, 0f, crashRollDeg * 3f * dt);
                crashPitch = Mathf.MoveTowards(crashPitch, 0f, crashPitchDeg * 4f * dt);
                wheelieDeg = Mathf.MoveTowards(wheelieDeg, 0f, 200f * dt);
                wheelieRate = 0f;
                if (recoverTimer <= 0f)
                {
                    recovering = false;
                    crashRoll = 0f;
                    crashPitch = 0f;
                    crashLateral = 0f;
                    wheelieDeg = 0f;
                    loopout = false;
                    lockout = false;
                }
            }

            SpeedMps = speed;
            float accelNow = dt > 0f ? Mathf.Clamp((speed - speedAtStart) / dt, -25f, 25f) : 0f;

            // ---- WHEELIE DYNAMICS + ECONOMY ----
            if (IsMounted)
            {
                if (loopout && !crashed && !recovering)
                {
                    // Past the balance point: gravity pulls the nose over the top.
                    float over = Mathf.Sin(Mathf.Clamp(wheelieDeg, 0f, 180f) * Mathf.Deg2Rad);
                    wheelieRate += loopOverTorque * Mathf.Max(0.12f, over) * dt;
                    wheelieDeg += wheelieRate * dt;
                    // Dragging the tail kills forward speed before the bike goes down.
                    speed = Mathf.MoveTowards(speed, 0f, crashFriction * 0.5f * dt);
                    SpeedMps = speed;
                    if (wheelieDeg >= loopCrashAngle)
                    {
                        wheelieDeg = loopCrashAngle;
                        wheelieRate = 0f;
                        StartCrash(true);
                    }
                }
                else if (!crashed && !recovering && !airborne)
                {
                    // Shift+W latches the wheelie: once the front is up past 8 deg,
                    // holding W alone keeps it lifting until W is let go or S is tapped.
                    bool canLift = grounded && !lockout && (shift || wheelieLatched) && speed > wheelieMinSpeed && (wheelieDeg > 1.5f || w);
                    float lift = 0f;

                    if (canLift)
                    {
                        if (w)
                        {
                            float speed01 = Mathf.Clamp01(speed / maxMps);
                            lift += wheelieLiftTorque * (speedLiftBase + speedLiftGain * speed01);
                        }
                        if (s) lift -= rearBrakeTorque;     // rear brake drops the nose
                    }
                    else
                    {
                        lift -= lowSpeedDropTorque;
                    }

                    // Steering at a steep angle adds wobble: balance gets lively up high.
                    if (canLift && Mathf.Abs(steerInput) > 0.1f && wheelieDeg > 25f)
                        wheelieRate += steerInput * steerWobbleTorque * Mathf.Clamp01((wheelieDeg - 25f) / 30f) * dt;

                    float gravTorque = gravityTorque * Mathf.Sin(wheelieDeg * Mathf.Deg2Rad);
                    float angAccel = lift - gravTorque - wheelieDamping * wheelieRate;
                    wheelieRate += angAccel * dt;
                    wheelieDeg += wheelieRate * dt;

                    if (wheelieDeg <= 0f)
                    {
                        wheelieDeg = 0f;
                        wheelieRate = 0f;
                        if (loopout) loopout = false;
                    }

                    // Latch the wheelie once the front is up while shifting + throttling.
                    if (shift && w && grounded && speed > wheelieMinSpeed && wheelieDeg > 8f)
                        wheelieLatched = true;
                    if (!w || s || !grounded || wheelieDeg <= 1.5f)
                        wheelieLatched = false;

                    if (wheelieDeg >= loopOutAngle && !loopout)
                    {
                        // Balance lost: the loop-over begins. No recoil, the nose
                        // keeps rising until loopCrashAngle and the rider bails.
                        loopout = true;
                        lockout = true;
                        wheelieLatched = false;
                        wheelieRate = Mathf.Max(wheelieRate, 32f);
                        if (economy != null) economy.NotifyLoopOut();
                        if (rig != null) rig.ResetStunts();
                        SyncMultiplierCap();
                        wheelieAnnounced = false;
                    }

                    if (!loopout && wheelieDeg >= maxWheelieAngle)
                    {
                        wheelieDeg = maxWheelieAngle;
                        wheelieRate = Mathf.Min(wheelieRate, 0f);
                    }

                    if (!shift && !wheelieLatched) lockout = false; // release Shift to unlock a new attempt
                }

                bool scoring = grounded && !loopout && !crashed && !recovering && wheelieDeg > 8f;
                if (economy != null)
                {
                    if (crashed || recovering)
                    {
                        economy.TickCrash(dt);
                    }
                    else
                    {
                        economy.TickRide(dt, speed, maxMps, wheelieDeg, scoring, scoring ? GetTrickWeight() : 0f);
                        if (grounded && !loopout && !crashed && wheelieDeg > 10f && !wheelieAnnounced)
                        {
                            wheelieAnnounced = true;
                            economy.NotifyWheelieStart();
                        }
                        if (wheelieDeg < 3f) wheelieAnnounced = false;
                    }
                }
            }
            else
            {
                // Rider stepped off: park it. Kill any leftover speed the frame the
                // mount releases and keep bleeding speed so the scooter sits still
                // instead of coasting away on its own.
                if (wasMounted)
                {
                    speed = 0f;
                    SpeedMps = 0f;
                    verticalVelocity = 0f;
                    airborne = false;
                    airTime = 0f;
                    landCompress = 0f;
                    crashRoll = 0f;
                    crashRollVel = 0f;
                    crashPitch = 0f;
                    crashPitchVel = 0f;
                    crashLateral = 0f;
                    crashBounce = 0f;
                    crashBounceVel = 0f;
                    crashYawRate = 0f;
                }
                speed = Mathf.MoveTowards(speed, 0f, dismountStopDecel * dt);
                SpeedMps = speed;
                wheelieRate = 0f;
                wheelieDeg = Mathf.MoveTowards(wheelieDeg, 0f, 240f * dt);
                loopout = false;
                lockout = false;
                wheelieLatched = false;
                wheelieAnnounced = false;
                crashed = false;
                recovering = false;
                crashTimer = 0f;
                recoverTimer = 0f;
                policeHold = false;
                remountRequested = false;
                crashRoll = Mathf.MoveTowards(crashRoll, 0f, 360f * dt);
                crashPitch = Mathf.MoveTowards(crashPitch, 0f, crashPitchDeg * 6f * dt);
                crashBounce = 0f;
                crashBounceVel = 0f;
                crashLateral = 0f;
                if (economy != null) economy.TickIdle(dt);
            }
            wasMounted = IsMounted;

            // Multiplier cap always follows the live arm pose: 2.0 default,
            // 2.2 one-hander, 2.5 no-hander. Feet swap never touches it.
            SyncMultiplierCap();

            // ---- LEAN INTO TURNS ----
            float leanTarget = -steerInput * turnFactor * highSpeedTaper * 9f;
            if (crashed) leanTarget = 0f;
            leanRoll = Mathf.Lerp(leanRoll, leanTarget, 1f - Mathf.Exp(-8f * dt));

            // ---- GROUND FOLLOW ----
            Quaternion yawNow = Quaternion.Euler(0f, yaw, 0f);
            Vector3 fwd = yawNow * Vector3.forward;
            float stepDist = speed * dt;
            // Sideways skid while crashed: the bike slides out from under the rider
            // rather than stopping on a rail.
            Vector3 gp = groundPos + fwd * stepDist + yawNow * Vector3.right * (crashLateral * dt);

            // Transform-driven scooter has no rigidbody, so sweep the nose against static walls
            // (buildings, houses) and stop dead instead of ghosting through them. A hard hit
            // turns into a crash; a slow bump just stops.
            if (Mathf.Abs(stepDist) > 1e-5f)
            {
                Vector3 moveDir = fwd * Mathf.Sign(stepDist);
                Vector3 probe = groundPos + Vector3.up * obstacleHeight + moveDir * obstacleFrontOffset;
                float wallDistance;
                if (FindWallHit(probe, moveDir, Mathf.Abs(stepDist) + obstacleSkin, out wallDistance))
                {
                    float allowed = Mathf.Max(0f, wallDistance - obstacleSkin);
                    gp = groundPos + moveDir * Mathf.Min(Mathf.Abs(stepDist), allowed);
                    float impact = Mathf.Abs(speed);
                    float travelSign = Mathf.Sign(stepDist);
                    speed = 0f;
                    SpeedMps = 0f;
                    if (impact >= wallCrashSpeed && !crashed && !recovering)
                    {
                        StartCrash(loopout, impact, true);
                        // Bounce back off the wall: the impact reflects as reverse travel
                        // that crash friction then bleeds away.
                        speed = -travelSign * impact * wallCrashBounce;
                        SpeedMps = speed;
                    }
                }
            }

            bool hitGround = Physics.Raycast(gp + Vector3.up * groundProbeUp, Vector3.down,
                out RaycastHit hit, groundProbeUp + groundProbeDown, groundMask, QueryTriggerInteraction.Ignore);
            float targetY = hitGround ? hit.point.y : gp.y;

            if (airborne)
            {
                // Jump arc: lighter while climbing, heavier on the way down, and a short
                // hop when Space is let go early. Landing snaps to the surface and
                // squashes the suspension by the impact speed.
                airTime += dt;
                float g = verticalVelocity > 0f ? (jumpHeld ? riseGravity : jumpCutGravity) : fallGravity;
                verticalVelocity -= g * dt;
                gp.y += verticalVelocity * dt;
                grounded = false;
                if (hitGround && verticalVelocity <= 0f && gp.y <= targetY + 0.01f)
                {
                    gp.y = targetY;
                    landCompress = Mathf.Clamp(Mathf.Abs(verticalVelocity) * landCompressScale, 0f, 0.14f);
                    verticalVelocity = 0f;
                    airborne = false;
                    grounded = true;
                    airTime = 0f;
                }
            }
            else if (hitGround)
            {
                float targetSurface = hit.point.y;
                // Follow hills and slopes directly: smoothing the height lagged the bike
                // under rising terrain at speed (and then it never caught back up).
                float maxSnap = Mathf.Max(0.4f, Mathf.Abs(stepDist) * 2.5f);
                if (!grounded || Mathf.Abs(targetSurface - gp.y) <= maxSnap)
                    gp.y = targetSurface;
                else
                    gp.y = Mathf.Lerp(gp.y, targetSurface, 1f - Mathf.Exp(-groundFollowSpeed * dt));
                verticalVelocity = 0f;
                grounded = true;
            }
            else
            {
                verticalVelocity -= fallGravity * dt;
                gp.y += verticalVelocity * dt;
                grounded = false;
            }
            groundPos = gp;
            landCompress = Mathf.MoveTowards(landCompress, 0f, 0.35f * dt);

            // ---- APPLY TRANSFORM (pivot around rear tyre contact) ----
            Quaternion yawRot = yawNow;
            Vector3 rearPivot = groundPos + Vector3.up * (rideHeight + crashBounce) + yawRot * new Vector3(0f, 0f, -rearAxleOffset);
            Quaternion rot = Quaternion.Euler(-wheelieDeg + crashPitch, yaw, leanRoll + crashRoll);
            transform.position = rearPivot + rot * new Vector3(0f, 0f, rearAxleOffset);
            transform.rotation = rot;

            // ---- SUSPENSION + WHEEL SPIN ----
            if (frontSuspension != null && rearSuspension != null)
            {
                float sn = Mathf.Clamp01(speedAbs / maxMps);
                float t = Time.time;
                float roadF = (Mathf.PerlinNoise(t * 11f, 0.37f) - 0.5f) * 1.4f;
                float roadR = (Mathf.PerlinNoise(t * 11f, 5.71f) - 0.5f) * 1.4f;

                float brakeDive = (s && speed > 0.5f) ? 0.45f : 0f;
                float accelSquat = (w && speed > 0.5f) ? 0.35f : 0f;
                float wheelie01 = Mathf.Clamp01(wheelieDeg / 45f);

                float frontComp = Mathf.Clamp01(0.22f * sn + roadF * sn * 0.55f + brakeDive - wheelie01 * 0.85f + landCompress * 5f);
                float rearComp = Mathf.Clamp01(0.22f * sn + roadR * sn * 0.55f + accelSquat + wheelie01 * 0.30f + landCompress * 5f);
                if (crashed) { frontComp = 0.55f; rearComp = 0.7f; }

                frontSuspension.Tick(speed, frontComp, dt);
                rearSuspension.Tick(speed, rearComp, dt);
            }

            // ---- FEED RIDER PRESENTER ----
            if (rig != null)
            {
                rig.Mounted = IsMounted;
                rig.Crashed = IsMounted && (crashed || recovering);
                rig.SetLean(wheelieDeg, steerInput * turnFactor * highSpeedTaper);
                rig.SetRideDynamics(SpeedMps, accelNow, steerInput * turnFactor * highSpeedTaper);
            }
        }

        bool IsScoringWheelie => IsMounted && grounded && !loopout && !crashed && !recovering && wheelieDeg > 8f;

        // Space hop. Ground follow takes over from the next frame: the scooter leaves
        // the surface with jumpSpeed and lands under rise/fall gravity.
        void Jump()
        {
            airborne = true;
            grounded = false;
            airTime = 0f;
            verticalVelocity = jumpSpeed;
            wheelieRate = 0f;
            wheelieLatched = false;
        }

        // Police car made contact: always puts the rider down, whatever the speed.
        public bool StartPoliceCrash()
        {
            if (!IsMounted || crashed) return false;
            StartCrash(false);
            return true;
        }

        // Called by PoliceManager when the crash catch window starts.
        public void HoldForPolice()
        {
            if (crashed) policeHold = true;
        }

        // Called when the pursuit ends / fleet rebuilds: drop the hold so the rider
        // auto-recovers again once the crash timer is up.
        public void ReleasePoliceHold()
        {
            policeHold = false;
        }

        // Caught: the police end the crash for you and the rider recovers upright.
        public void ForceRecover()
        {
            if (crashed) EndCrash();
        }

        void StartCrash(bool fromLoopOver, float impactSpeed = -1f, bool wallImpact = false)
        {
            if (crashed) return;
            crashed = true;
            recovering = false;
            policeHold = false;
            remountRequested = false;
            airborne = false;
            airTime = 0f;
            landCompress = 0f;
            loopout = fromLoopOver || loopout;
            lockout = true;
            wheelieLatched = false;
            crashCount++;
            crashTimer = Mathf.Max(0.1f, crashDuration);
            crashSide = steerInput < -0.1f ? -1 : (steerInput > 0.1f ? 1 : ((crashCount & 1) == 0 ? 1 : -1));
            crashImpact = impactSpeed >= 0f ? impactSpeed : Mathf.Abs(SpeedMps);
            // Impact kick: roll snaps over with enough energy to bounce past the
            // rest angle, the bike skids sideways and a hard enough hit spins it.
            crashRollVel = crashSide * (150f + crashImpact * 6.5f);
            // Nose kick: the front slams down on impact and the pitch spring bounces it
            // back to the resting nose-down angle, so a fast crash visibly noses in.
            crashPitch = 0f;
            crashPitchVel = Mathf.Clamp(crashImpact * 9f, 18f, 130f);
            crashLateral = crashSide * crashImpact * crashLateralSlide;
            crashBounce = 0f;
            crashBounceVel = wallImpact && crashImpact >= crashBounceMinSpeed
                ? Mathf.Min(3.2f, (crashImpact - crashBounceMinSpeed) * crashBounceScale)
                : 0f;
            crashYawRate = crashSide * Mathf.Min(crashSpinMax, crashYawSpin * (0.6f + crashImpact * 0.12f));
            wheelieRate = 0f;
            wheelieAnnounced = false;
            if (rig != null)
            {
                rig.ResetStunts();
                rig.Crashed = true;
            }
            SyncMultiplierCap();
            if (!fromLoopOver && economy != null)
                economy.NotifyCrash();
        }

        void EndCrash()
        {
            crashed = false;
            recovering = true;
            crashTimer = 0f;
            recoverTimer = Mathf.Max(0.05f, recoveryDuration);
            policeHold = false;
            remountRequested = false;
            crashRollVel = 0f;
            crashPitchVel = 0f;
            crashBounce = 0f;
            crashBounceVel = 0f;
            crashYawRate = 0f;
            if (rig != null) rig.Crashed = false;
        }

        void SyncMultiplierCap()
        {
            if (economy == null) return;
            float cap = rig != null ? CashLevelSystem.CapForArms(rig.Arms) : CashLevelSystem.DEFAULT_MULTIPLIER_CAP;
            economy.SetMultiplierCap(cap);
        }

        void ToggleArmTrick(ArmPose pose, string label, float weight)
        {
            bool was = rig.Arms == pose;
            rig.ToggleArms(pose);
            bool now = rig.Arms == pose;
            SyncMultiplierCap();
            if (now && !was) AwardTrick(label, weight);
        }

        void ToggleHandlebarStand()
        {
            if (rig == null) return;
            bool was = rig.HandlebarStand;
            rig.ToggleHandlebarStand();
            bool now = rig.HandlebarStand;
            SyncMultiplierCap();
            if (now && !was) AwardTrick("HANDLEBAR STAND", 1.0f);
        }

        void AwardTrick(string label, float weight)
        {
            if (weight <= 0f) return;
            if (economy != null && IsScoringWheelie)
                economy.NotifyTrickStarted(label, weight);
        }

        float GetTrickWeight()
        {
            if (rig == null) return 0f;
            // Feet swap is stance only: zero weight here, zero multiplier cap.
            if (rig.Arms == ArmPose.ONE_HANDER) return 1.0f;
            if (rig.Arms == ArmPose.NO_HANDER) return 1.6f;
            return 0f;
        }
    }
}
