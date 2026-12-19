using System;
using UnityEngine;

namespace CassPrototype
{
    public enum TimeTheme
    {
        DAY = 0,
        WINTER = 1,
        NIGHT = 2
    }

    public enum PoliceMode
    {
        OFF = 0,
        EASY = 1,
        MEDIUM = 2,
        HARD = 3
    }

    // Ambient traffic density: OFF parks the system, PERFORMANCE keeps a handful
    // of cars alive, NORMAL is the town default and BUSY fills every street.
    public enum NpcCarMode
    {
        OFF = 0,
        PERFORMANCE = 1,
        NORMAL = 2,
        BUSY = 3
    }

    // Shared runtime settings. Persisted in PlayerPrefs so themes, speed, drive
    // feel, police difficulty, player height and audio volumes survive reloads.
    public static class GameSettings
    {
        public const float MIN_SPEED_KMH = 10f;
        public const float MAX_SPEED_KMH = 200f;
        public const float DEFAULT_SPEED_KMH = 70f;

        // Acceleration / braking sliders run 10 - 70; 40 is the default feel,
        // 70 is the stock scooter feel the slider scale was calibrated on.
        public const float MIN_DRIVE = 10f;
        public const float MAX_DRIVE = 70f;
        public const float DEFAULT_DRIVE = 40f;
        public const float LEGACY_DEFAULT_DRIVE = 70f;     // pre-v2 default, migrated once on load
        public const float STOCK_ACCELERATION = 9.5f;      // m/s^2 at slider 70
        public const float STOCK_BRAKE_DECEL = 18f;        // m/s^2 at slider 70

        public const float MIN_HEIGHT_M = 1.00f;
        public const float MAX_HEIGHT_M = 2.20f;
        public const float DEFAULT_HEIGHT_M = 1.45f;
        public const float HEIGHT_STEP_M = 0.05f;

        // First-person FOV slider in degrees; 72 matches the scene camera.
        public const float MIN_FOV = 60f;
        public const float MAX_FOV = 120f;
        public const float DEFAULT_FOV = 72f;

        // Stretched-res slider: 0 keeps the display aspect, 100 narrows the
        // projection down to 4:3 and lets the display stretch it back out.
        public const float MIN_STRETCH = 0f;
        public const float MAX_STRETCH = 100f;
        public const float DEFAULT_STRETCH = 0f;
        public const float STRETCH_MIN_ASPECT = 4f / 3f;

        public const float DEFAULT_MASTER_VOLUME = 0.80f;
        public const float DEFAULT_AMBIENCE_VOLUME = 0.60f;
        public const float DEFAULT_SCOOTER_VOLUME = 0.70f;
        public const float DEFAULT_SFX_VOLUME = 0.80f;

        public const float POLICE_PATROL_KMH = 28f;
        public const float POLICE_EASY_KMH = 50f;
        public const float POLICE_MEDIUM_KMH = 80f;
        public const float POLICE_HARD_KMH = 120f;

        // Police pursuit rules:
        //  - a chase only starts when the rider is mounted, faster than 45 km/h and
        //    within a unit's detection range; patrol cars ignore slow / parked riders.
        //  - chasing units pace the rider's speed (a hair above) and never exceed the
        //    mode cap, so they slow down when the rider slows.
        //  - a unit touching the rider puts them down; while police are on them the
        //    rider has 3 seconds to get back on (W) or they are caught and lose $1000.
        public const float POLICE_CHASE_TRIGGER_KMH = 45f;
        public const float POLICE_DETECT_RANGE = 50f;         // metres
        public const float POLICE_LOSE_RANGE = 90f;           // metres, chase drops past this gap
        public const float POLICE_SPEED_MATCH_BONUS_KMH = 4f; // closes the gap slowly when under the cap
        public const float POLICE_CAUGHT_WINDOW = 3f;         // seconds to get back on after a crash
        public const int POLICE_CAUGHT_PENALTY = 1000;        // dollars lost when caught

        // Payout model: pure speed pays a base rate per second (no wheelie = x1),
        // $0.50/s at 10 km/h rising linearly to $3.00/s at 100 km/h and flat above.
        // Wheelies / tricks multiply that rate by the live multiplier (2.0x / 2.2x / 2.5x caps).
        public const float PAY_MIN_KMH = 10f;
        public const float PAY_MAX_KMH = 100f;
        public const float PAY_AT_MIN_KMH = 0.5f;
        public const float PAY_AT_MAX_KMH = 3.0f;
        public const float XP_PER_DOLLAR = 0.6f;

        public const string KEY_THEME = "cass.theme";
        public const string KEY_SPEED = "cass.maxspeed";
        public const string KEY_ACCEL = "cass.accel";
        public const string KEY_BRAKE = "cass.brake";
        public const string KEY_DRIVE_VERSION = "cass.driveVersion";
        public const int DRIVE_VERSION = 2;
        public const string KEY_POLICE = "cass.police";
        public const string KEY_HEIGHT = "cass.height";
        public const string KEY_FOV = "cass.fov";
        public const string KEY_STRETCH = "cass.stretch";
        public const string KEY_MASTER = "cass.vol.master";
        public const string KEY_AMBIENCE = "cass.vol.ambience";
        public const string KEY_SCOOTER = "cass.vol.scooter";
        public const string KEY_SFX = "cass.vol.sfx";
        public const string KEY_UPDATE_LOG = "cass.ui.updateLog";
        public const string KEY_NPC_CARS = "cass.npc.cars";
        public const string KEY_NPC_COLLISIONS = "cass.npc.collisions";

        // Ambient traffic: street cars cruise 40 km/h, highway cars 80 km/h.
        public const float NPC_STREET_SPEED_KMH = 40f;
        public const float NPC_HIGHWAY_SPEED_KMH = 80f;
        public const int NPC_CARS_OFF = 0;
        public const int NPC_CARS_PERFORMANCE = 6;
        public const int NPC_CARS_NORMAL = 14;
        public const int NPC_CARS_BUSY = 24;
        public const NpcCarMode DEFAULT_NPC_CARS = NpcCarMode.NORMAL;

        public static event Action Changed;

        static bool s_Loaded;
        static TimeTheme s_Theme = TimeTheme.DAY;
        static float s_MaxSpeed = DEFAULT_SPEED_KMH;
        static float s_Acceleration = DEFAULT_DRIVE;
        static float s_Braking = DEFAULT_DRIVE;
        static PoliceMode s_PoliceMode = PoliceMode.EASY;
        static float s_PlayerHeight = DEFAULT_HEIGHT_M;
        static float s_FieldOfView = DEFAULT_FOV;
        static float s_StretchRes = DEFAULT_STRETCH;
        static float s_MasterVolume = DEFAULT_MASTER_VOLUME;
        static float s_AmbienceVolume = DEFAULT_AMBIENCE_VOLUME;
        static float s_ScooterVolume = DEFAULT_SCOOTER_VOLUME;
        static float s_SfxVolume = DEFAULT_SFX_VOLUME;
        static bool s_UpdateLogVisible = true;
        static NpcCarMode s_NpcCarMode = DEFAULT_NPC_CARS;
        static bool s_NpcCarCollisions = true;

        public static TimeTheme Theme
        {
            get { EnsureLoaded(); return s_Theme; }
            set
            {
                EnsureLoaded();
                if (s_Theme == value) return;
                s_Theme = value;
                PlayerPrefs.SetInt(KEY_THEME, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static float MaxSpeedKmh
        {
            get { EnsureLoaded(); return s_MaxSpeed; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(Mathf.Round(value), MIN_SPEED_KMH, MAX_SPEED_KMH);
                if (Mathf.Approximately(s_MaxSpeed, clamped)) return;
                s_MaxSpeed = clamped;
                PlayerPrefs.SetFloat(KEY_SPEED, clamped);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        // Store parts stack on top of the sliders: the slider sets the base, the
        // upgrade percentages multiply it. MaxSpeedMs is what the physics consumes,
        // so every consumer (scooter, audio, speedo) sees the same buffed top end.
        public static float MaxSpeedMs => EffectiveMaxSpeedKmh / 3.6f;

        public static float EffectiveMaxSpeedKmh => MaxSpeedKmh * (1f + ScooterUpgrades.SpeedBonus);

        // 10 - 70 response slider. 40 = default, 70 = stock acceleration (9.5 m/s^2).
        public static float AccelerationSetting
        {
            get { EnsureLoaded(); return s_Acceleration; }
            set { SetDrive(ref s_Acceleration, value, KEY_ACCEL); }
        }

        // 10 - 70 response slider. 40 = default, 70 = stock braking (18 m/s^2).
        public static float BrakingSetting
        {
            get { EnsureLoaded(); return s_Braking; }
            set { SetDrive(ref s_Braking, value, KEY_BRAKE); }
        }

        public static float AccelerationMs2 =>
            STOCK_ACCELERATION * (AccelerationSetting / MAX_DRIVE) * (1f + ScooterUpgrades.AccelerationBonus);

        public static float BrakeDecelerationMs2 =>
            STOCK_BRAKE_DECEL * (BrakingSetting / MAX_DRIVE) * (1f + ScooterUpgrades.BrakeBonus);

        public static PoliceMode PoliceMode
        {
            get { EnsureLoaded(); return s_PoliceMode; }
            set
            {
                EnsureLoaded();
                if (s_PoliceMode == value) return;
                s_PoliceMode = value;
                PlayerPrefs.SetInt(KEY_POLICE, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static float PoliceChaseKmh(PoliceMode mode)
        {
            switch (mode)
            {
                case PoliceMode.EASY: return POLICE_EASY_KMH;
                case PoliceMode.MEDIUM: return POLICE_MEDIUM_KMH;
                case PoliceMode.HARD: return POLICE_HARD_KMH;
                default: return 0f;
            }
        }

        public static float CurrentPoliceChaseKmh => PoliceChaseKmh(PoliceMode);

        public static bool PoliceEnabled => PoliceMode != PoliceMode.OFF;

        public static string PoliceModeLabel(PoliceMode mode)
        {
            switch (mode)
            {
                case PoliceMode.OFF: return "OFF";
                case PoliceMode.EASY: return "EASY";
                case PoliceMode.MEDIUM: return "MEDIUM";
                case PoliceMode.HARD: return "HARD";
                default: return "OFF";
            }
        }

        // Player height in metres (model + camera eye level + CharacterController).
        public static float PlayerHeight
        {
            get { EnsureLoaded(); return s_PlayerHeight; }
            set
            {
                EnsureLoaded();
                float snapped = Mathf.Round(value / HEIGHT_STEP_M) * HEIGHT_STEP_M;
                float clamped = Mathf.Clamp(Mathf.Round(snapped * 100f) / 100f, MIN_HEIGHT_M, MAX_HEIGHT_M);
                if (Mathf.Approximately(s_PlayerHeight, clamped)) return;
                s_PlayerHeight = clamped;
                PlayerPrefs.SetFloat(KEY_HEIGHT, clamped);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static float PlayerHeightScale => PlayerHeight / DEFAULT_HEIGHT_M;

        // First-person camera FOV in whole degrees, clamped to 60 - 120.
        public static float FieldOfView
        {
            get { EnsureLoaded(); return s_FieldOfView; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(Mathf.Round(value), MIN_FOV, MAX_FOV);
                if (Mathf.Approximately(s_FieldOfView, clamped)) return;
                s_FieldOfView = clamped;
                PlayerPrefs.SetFloat(KEY_FOV, clamped);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        // Stretch-res strength in whole percent, clamped to 0 - 100.
        public static float StretchRes
        {
            get { EnsureLoaded(); return s_StretchRes; }
            set
            {
                EnsureLoaded();
                float clamped = Mathf.Clamp(Mathf.Round(value), MIN_STRETCH, MAX_STRETCH);
                if (Mathf.Approximately(s_StretchRes, clamped)) return;
                s_StretchRes = clamped;
                PlayerPrefs.SetFloat(KEY_STRETCH, clamped);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        // Target camera aspect for the current display aspect and stretch percent.
        // Never widens the view: widescreen narrows toward 4:3 at full stretch,
        // and displays narrower than 4:3 stay at their native aspect.
        public static float AspectForStretch(float nativeAspect, float stretchPercent)
        {
            if (nativeAspect <= 0f) return nativeAspect;
            float t = Mathf.Clamp01(stretchPercent / MAX_STRETCH);
            float target = Mathf.Lerp(nativeAspect, STRETCH_MIN_ASPECT, t);
            return target < nativeAspect ? target : nativeAspect;
        }

        // 0..1 volume levels; UI shows them as 0..100%.
        public static float MasterVolume
        {
            get { EnsureLoaded(); return s_MasterVolume; }
            set { SetVolume(ref s_MasterVolume, value, KEY_MASTER); }
        }

        public static float AmbienceVolume
        {
            get { EnsureLoaded(); return s_AmbienceVolume; }
            set { SetVolume(ref s_AmbienceVolume, value, KEY_AMBIENCE); }
        }

        public static float ScooterVolume
        {
            get { EnsureLoaded(); return s_ScooterVolume; }
            set { SetVolume(ref s_ScooterVolume, value, KEY_SCOOTER); }
        }

        // Pause-menu UPDATE LOG panel visibility; hidden state survives restarts.
        public static bool UpdateLogVisible
        {
            get { EnsureLoaded(); return s_UpdateLogVisible; }
            set
            {
                EnsureLoaded();
                if (s_UpdateLogVisible == value) return;
                s_UpdateLogVisible = value;
                PlayerPrefs.SetInt(KEY_UPDATE_LOG, value ? 1 : 0);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static float SfxVolume
        {
            get { EnsureLoaded(); return s_SfxVolume; }
            set { SetVolume(ref s_SfxVolume, value, KEY_SFX); }
        }

        public static NpcCarMode NpcCars
        {
            get { EnsureLoaded(); return s_NpcCarMode; }
            set
            {
                EnsureLoaded();
                if (s_NpcCarMode == value) return;
                s_NpcCarMode = value;
                PlayerPrefs.SetInt(KEY_NPC_CARS, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool NpcCarCollisions
        {
            get { EnsureLoaded(); return s_NpcCarCollisions; }
            set
            {
                EnsureLoaded();
                if (s_NpcCarCollisions == value) return;
                s_NpcCarCollisions = value;
                PlayerPrefs.SetInt(KEY_NPC_COLLISIONS, value ? 1 : 0);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static int NpcCarCount(NpcCarMode mode)
        {
            switch (mode)
            {
                case NpcCarMode.PERFORMANCE: return NPC_CARS_PERFORMANCE;
                case NpcCarMode.NORMAL: return NPC_CARS_NORMAL;
                case NpcCarMode.BUSY: return NPC_CARS_BUSY;
                default: return NPC_CARS_OFF;
            }
        }

        public static string NpcCarModeLabel(NpcCarMode mode)
        {
            switch (mode)
            {
                case NpcCarMode.OFF: return "OFF";
                case NpcCarMode.PERFORMANCE: return "PERFORMANCE";
                case NpcCarMode.NORMAL: return "NORMAL";
                case NpcCarMode.BUSY: return "BUSY";
                default: return "OFF";
            }
        }

        // Re-reads every persisted value from PlayerPrefs and broadcasts Changed so
        // the menu, lighting, rider and audio apply what was saved last session.
        public static void ReloadFromStorage()
        {
            s_Loaded = false;
            EnsureLoaded();
            Changed?.Invoke();
        }

        static void SetDrive(ref float field, float value, string key)
        {
            EnsureLoaded();
            float clamped = Mathf.Clamp(Mathf.Round(value), MIN_DRIVE, MAX_DRIVE);
            if (Mathf.Approximately(field, clamped)) return;
            field = clamped;
            PlayerPrefs.SetFloat(key, clamped);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        static void SetVolume(ref float field, float value, string key)
        {
            EnsureLoaded();
            float clamped = Mathf.Clamp01(Mathf.Round(Mathf.Clamp01(value) * 100f) / 100f);
            if (Mathf.Approximately(field, clamped)) return;
            field = clamped;
            PlayerPrefs.SetFloat(key, clamped);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        static void EnsureLoaded()
        {
            if (s_Loaded) return;
            s_Loaded = true;
            s_Theme = (TimeTheme)Mathf.Clamp(PlayerPrefs.GetInt(KEY_THEME, (int)TimeTheme.DAY), 0, (int)TimeTheme.NIGHT);
            s_MaxSpeed = Mathf.Clamp(PlayerPrefs.GetFloat(KEY_SPEED, DEFAULT_SPEED_KMH), MIN_SPEED_KMH, MAX_SPEED_KMH);
            s_Acceleration = Mathf.Clamp(PlayerPrefs.GetFloat(KEY_ACCEL, DEFAULT_DRIVE), MIN_DRIVE, MAX_DRIVE);
            s_Braking = Mathf.Clamp(PlayerPrefs.GetFloat(KEY_BRAKE, DEFAULT_DRIVE), MIN_DRIVE, MAX_DRIVE);
            // One-time migration: saves from before the default moved to 40 still
            // hold the old untouched 70/70 stock values; move them to the new default.
            if (PlayerPrefs.GetInt(KEY_DRIVE_VERSION, 1) < DRIVE_VERSION)
            {
                if (Mathf.Approximately(s_Acceleration, LEGACY_DEFAULT_DRIVE)) s_Acceleration = DEFAULT_DRIVE;
                if (Mathf.Approximately(s_Braking, LEGACY_DEFAULT_DRIVE)) s_Braking = DEFAULT_DRIVE;
                PlayerPrefs.SetFloat(KEY_ACCEL, s_Acceleration);
                PlayerPrefs.SetFloat(KEY_BRAKE, s_Braking);
                PlayerPrefs.SetInt(KEY_DRIVE_VERSION, DRIVE_VERSION);
                PlayerPrefs.Save();
            }
            s_PoliceMode = (PoliceMode)Mathf.Clamp(PlayerPrefs.GetInt(KEY_POLICE, (int)PoliceMode.EASY), 0, (int)PoliceMode.HARD);
            s_PlayerHeight = Mathf.Clamp(PlayerPrefs.GetFloat(KEY_HEIGHT, DEFAULT_HEIGHT_M), MIN_HEIGHT_M, MAX_HEIGHT_M);
            s_FieldOfView = Mathf.Clamp(Mathf.Round(PlayerPrefs.GetFloat(KEY_FOV, DEFAULT_FOV)), MIN_FOV, MAX_FOV);
            s_StretchRes = Mathf.Clamp(Mathf.Round(PlayerPrefs.GetFloat(KEY_STRETCH, DEFAULT_STRETCH)), MIN_STRETCH, MAX_STRETCH);
            s_MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_MASTER, DEFAULT_MASTER_VOLUME));
            s_AmbienceVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_AMBIENCE, DEFAULT_AMBIENCE_VOLUME));
            s_ScooterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_SCOOTER, DEFAULT_SCOOTER_VOLUME));
            s_SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KEY_SFX, DEFAULT_SFX_VOLUME));
            s_UpdateLogVisible = PlayerPrefs.GetInt(KEY_UPDATE_LOG, 1) != 0;
            s_NpcCarMode = (NpcCarMode)Mathf.Clamp(PlayerPrefs.GetInt(KEY_NPC_CARS, (int)DEFAULT_NPC_CARS), 0, (int)NpcCarMode.BUSY);
            s_NpcCarCollisions = PlayerPrefs.GetInt(KEY_NPC_COLLISIONS, 1) != 0;
        }

        public static void ResetAll()
        {
            Theme = TimeTheme.DAY;
            MaxSpeedKmh = DEFAULT_SPEED_KMH;
            AccelerationSetting = DEFAULT_DRIVE;
            BrakingSetting = DEFAULT_DRIVE;
            PoliceMode = PoliceMode.EASY;
            PlayerHeight = DEFAULT_HEIGHT_M;
            FieldOfView = DEFAULT_FOV;
            StretchRes = DEFAULT_STRETCH;
            MasterVolume = DEFAULT_MASTER_VOLUME;
            AmbienceVolume = DEFAULT_AMBIENCE_VOLUME;
            ScooterVolume = DEFAULT_SCOOTER_VOLUME;
            SfxVolume = DEFAULT_SFX_VOLUME;
            UpdateLogVisible = true;
            NpcCars = DEFAULT_NPC_CARS;
            NpcCarCollisions = true;
        }
    }
}
