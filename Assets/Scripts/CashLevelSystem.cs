using System;
using UnityEngine;

namespace CassPrototype
{
    public enum SfxCue
    {
        WHEELIE_START = 0,
        TRICK = 1,
        LOOP_OUT = 2,
        LEVEL_UP = 3,
        CRASH = 4
    }

    // Cash, level and XP economy for CASS'S PROTOTYPE.
    // Money is paid per second from speed alone (no wheelie = x1):
    //   $0.50/s at 10 km/h rising linearly to $3.00/s at 100 km/h, flat above,
    //   nothing below 10 km/h. Wheelies multiply that rate by the live multiplier
    //   (base 2.0x - one-hander 2.2x - no-hander 2.5x); the multiplier charges
    //   while a wheelie / trick is held and cools when the front wheel is down.
    // Feet swap is stance only: it never adds heat, trick weight or a cap.
    // Progress saves to PlayerPrefs and syncs to the player's PlayFab account.
    [DisallowMultipleComponent]
    public class CashLevelSystem : MonoBehaviour
    {
        public const float XP_GROWTH = 1.35f;
        public const float BASE_XP = 100f;
        public const float DEFAULT_MULTIPLIER_CAP = 2.0f;
        public const float ONE_HANDER_MULTIPLIER_CAP = 2.2f;
        public const float NO_HANDER_MULTIPLIER_CAP = 2.5f;
        public const float MAX_MULTIPLIER = NO_HANDER_MULTIPLIER_CAP;
        public const float HEAT_DECAY = 0.55f;
        public const float WHEELIE_BASE_RATE = 0.55f;
        public const float LOOPOUT_HEAT_PENALTY = 0.35f;
        public const float CRASH_HEAT_PENALTY = 0.5f;
        public const float PAY_MIN_KMH = GameSettings.PAY_MIN_KMH;
        public const float PAY_MAX_KMH = GameSettings.PAY_MAX_KMH;
        public const float PAY_AT_MIN_KMH = GameSettings.PAY_AT_MIN_KMH;
        public const float PAY_AT_MAX_KMH = GameSettings.PAY_AT_MAX_KMH;
        public const float XP_PER_DOLLAR = GameSettings.XP_PER_DOLLAR;

        [Header("TRICK INSTANT BONUS")]
        public float trickCashBonus = 25f;
        public float trickXpBonus = 15f;

        [Header("SAVE")]
        public bool persist = true;
        public string keyPrefix = "cass.";

        [Header("CLOUD SYNC (PlayFab)")]
        public CassNetwork network;
        public float cloudSaveInterval = 5f;

        public ScooterController scooter;

        public int Cash { get; private set; }
        public float PendingCash => pendingCash;
        public int Level { get; private set; } = 1;
        public float Xp { get; private set; }
        public float Heat { get; private set; }
        public float MultiplierCap { get; private set; } = DEFAULT_MULTIPLIER_CAP;
        public float Multiplier => Mathf.Min(MultiplierCap, 1f + Heat);
        public float XpForNextLevel => XpNeeded(Level);
        // Bar fills 0..1 from 1x to the active cap (2.0x / 2.2x / 2.5x).
        public float Heat01 => Mathf.Clamp01(Heat / Mathf.Max(0.01f, MultiplierCap - 1f));

        // Cloud sync readouts (used by the play-mode smoke test).
        public bool CloudSynced => cloudSynced;
        public int CloudAppliedCount { get; private set; }
        public int CloudPushRequested { get; private set; }
        public int CloudPushCount { get; private set; }

        // label, colour
        public event Action<string, Color> Popup;
        // audio cues for GameAudio (wheelie start, trick, loop-out, level-up, crash)
        public event Action<SfxCue> Cue;

        float pendingCash;
        float saveTimer;
        float cloudSaveTimer;
        bool wheelieAnnounced;
        bool dirty;
        bool cloudDirty;
        bool cloudSynced;
        bool networkSubscribed;
        bool cloudEventsSubscribed;

        void Awake()
        {
            Load();
            Quests.BindWallet(this);
        }

        void Start()
        {
            ResolveNetwork();
        }

        void OnEnable()
        {
            ResolveNetwork();
        }

        void OnDisable()
        {
            Save();
            PushFinal();
        }

        void OnDestroy()
        {
            UnsubscribeNetwork();
            Quests.UnbindWallet(this);
        }

        void OnApplicationQuit()
        {
            Save();
            PushFinal();
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            Save();
            PushFinal();
        }

        void ResolveNetwork()
        {
            if (network == null) network = FindFirstObjectByType<CassNetwork>();
            if (network == null || networkSubscribed) return;
            network.CloudProgressReceived += OnCloudProgressReceived;
            network.CloudProgressEmpty += OnCloudProgressEmpty;
            network.CloudSaveCompleted += OnCloudSaveCompleted;
            network.CloudCashBalanceReceived += OnCloudCashBalanceReceived;
            network.CashGrantReceived += OnCashGrantReceived;
            networkSubscribed = true;
            if (!cloudEventsSubscribed)
            {
                cloudEventsSubscribed = true;
                Cosmetics.Changed += OnCloudDataChanged;
                Quests.Changed += OnCloudDataChanged;
            }
        }

        // Cosmetic and quest changes mark the cloud save dirty; the normal throttled
        // push (TickIdle/TickRide) uploads the new CSV / quest blob.
        void OnCloudDataChanged()
        {
            cloudDirty = true;
        }

        void UnsubscribeNetwork()
        {
            if (network == null || !networkSubscribed) return;
            network.CloudProgressReceived -= OnCloudProgressReceived;
            network.CloudProgressEmpty -= OnCloudProgressEmpty;
            network.CloudSaveCompleted -= OnCloudSaveCompleted;
            network.CloudCashBalanceReceived -= OnCloudCashBalanceReceived;
            network.CashGrantReceived -= OnCashGrantReceived;
            networkSubscribed = false;
            if (cloudEventsSubscribed)
            {
                cloudEventsSubscribed = false;
                Cosmetics.Changed -= OnCloudDataChanged;
                Quests.Changed -= OnCloudDataChanged;
            }
        }

        // PlayFab currency grants (AddUserVirtualCurrency from Game Manager or a
        // server call) land on the next login. The mirror holds the balance this
        // device last pushed, so only the difference is folded into the wallet.
        void OnCloudCashBalanceReceived(int balance)
        {
            int mirror = PlayerPrefs.GetInt(CassNetwork.CashMirrorPrefKey, 0);
            int delta = balance - mirror;
            PlayerPrefs.SetInt(CassNetwork.CashMirrorPrefKey, Mathf.Max(0, balance));
            PlayerPrefs.Save();
            if (delta == 0) return;

            if (delta > 0)
            {
                Cash += delta;
                Popup?.Invoke("PLAYFAB GRANT  +$" + delta.ToString("N0"), new Color(1f, 0.9f, 0.35f, 1f));
            }
            else
            {
                int lost = Mathf.Min(Cash, -delta);
                Cash = Mathf.Max(0, Cash + delta);
                Popup?.Invoke("PLAYFAB CASH  -$" + lost.ToString("N0"), new Color(1f, 0.62f, 0.32f, 1f));
            }
            dirty = true;
            cloudDirty = true;
            SaveLocalOnly();
            PushCloud();
        }

        // Admin cash grant written as PlayFab User Data (grantcash). CassNetwork
        // consumes the key once and fires the amount; the wallet adds it and saves.
        void OnCashGrantReceived(int amount)
        {
            if (amount <= 0) return;
            Cash += amount;
            dirty = true;
            cloudDirty = true;
            cloudSaveTimer = 0f;
            SaveLocalOnly();
            Popup?.Invoke("PLAYFAB GRANT  +$" + amount.ToString("N0"), new Color(1f, 0.9f, 0.35f, 1f));
            PushCloud();
        }

        void OnCloudProgressReceived(int level, float xp, int cash)
        {
            ApplyCloudProgress(level, xp, cash);
        }

        void OnCloudSaveCompleted(bool success)
        {
            if (!success) cloudDirty = true;
        }

        public static float XpNeeded(int level)
        {
            int l = Mathf.Max(1, level);
            return Mathf.Round((float)(BASE_XP * Math.Pow(XP_GROWTH, l - 1)));
        }

        // Multiplier ceiling for the active arm trick. Feet swap is deliberately
        // absent from this mapping: it is a stance change, not a multiplier trick.
        public static float CapForArms(ArmPose pose)
        {
            switch (pose)
            {
                case ArmPose.ONE_HANDER: return ONE_HANDER_MULTIPLIER_CAP;
                case ArmPose.NO_HANDER: return NO_HANDER_MULTIPLIER_CAP;
                default: return DEFAULT_MULTIPLIER_CAP;
            }
        }

        // Called by ScooterController whenever the arm trick changes.
        public void SetMultiplierCap(float cap)
        {
            float clamped = Mathf.Clamp(cap, 1f, MAX_MULTIPLIER);
            MultiplierCap = clamped;
            float maxHeat = clamped - 1f;
            if (Heat > maxHeat) Heat = Mathf.Max(0f, maxHeat);
        }

        // Base payout from speed alone (no wheelie = x1). $0.50/s at 10 km/h rising
        // linearly to $3.00/s at 100 km/h, flat above 100, nothing below 10 km/h.
        public static float CashPerSecondAt(float speedKmh)
        {
            float kmh = Mathf.Abs(speedKmh);
            if (kmh < PAY_MIN_KMH) return 0f;
            if (kmh >= PAY_MAX_KMH) return PAY_AT_MAX_KMH;
            float t = (kmh - PAY_MIN_KMH) / (PAY_MAX_KMH - PAY_MIN_KMH);
            return Mathf.Lerp(PAY_AT_MIN_KMH, PAY_AT_MAX_KMH, t);
        }

        // Live payout rate: speed base times the current wheelie multiplier.
        public float CurrentCashPerSecond(float speedKmh)
        {
            return CashPerSecondAt(speedKmh) * Multiplier;
        }

        // Called every frame by ScooterController while the player is mounted.
        public void TickRide(float dt, float speedMps, float maxSpeedMps, float wheelieDeg, bool scoringWheelie, float trickWeight)
        {
            if (dt <= 0f) return;

            float maxHeat = MultiplierCap - 1f;
            if (Heat > maxHeat) Heat = Mathf.Max(0f, maxHeat);

            if (!scoringWheelie)
            {
                Heat = Mathf.MoveTowards(Heat, 0f, HEAT_DECAY * dt);
                wheelieAnnounced = false;
            }

            if (scoringWheelie)
            {
                bool inSweet = wheelieDeg >= 18f && wheelieDeg <= 48f;
                float sweet = inSweet ? 1f : 0.45f;
                float angFactor = 1f + 0.35f * Mathf.Clamp01(wheelieDeg / 45f);
                float trickFactor = 1f + 0.9f * trickWeight;
                float rate = WHEELIE_BASE_RATE * sweet * angFactor * trickFactor;
                Heat = Mathf.Min(maxHeat, Heat + rate * dt);
            }

            // Speed pays a base rate per second; a wheelie multiplies it by the live multiplier.
            float kmh = Mathf.Abs(speedMps) * 3.6f;
            float cash = CashPerSecondAt(kmh) * Multiplier * dt;
            float xp = cash * XP_PER_DOLLAR;
            Award(cash, xp);
            Quests.TickRide(dt, speedMps, scoringWheelie);
            TickSave(dt);
        }

        // Called when no one is riding: the multiplier cools back to 1x.
        public void TickIdle(float dt)
        {
            if (dt <= 0f) return;
            Heat = Mathf.MoveTowards(Heat, 0f, HEAT_DECAY * dt * 1.4f);
            wheelieAnnounced = false;
            Quests.TickRide(dt, 0f, false);
            TickSave(dt);
        }

        // Rider is down (crash slide or recovery): heat cools, no payout while down.
        public void TickCrash(float dt)
        {
            if (dt <= 0f) return;
            Heat = Mathf.MoveTowards(Heat, 0f, HEAT_DECAY * dt * 0.5f);
            wheelieAnnounced = false;
            Quests.TickRide(dt, 0f, false);
            TickSave(dt);
        }

        public void NotifyWheelieStart()
        {
            if (wheelieAnnounced) return;
            wheelieAnnounced = true;
            Quests.AddWheelieStart();
            Popup?.Invoke("WHEELIE!", new Color(1f, 0.72f, 0.25f, 1f));
            Cue?.Invoke(SfxCue.WHEELIE_START);
        }

        // Trick toggled ON while a wheelie is being held. weight: one-hander 1.0,
        // no-hander 1.6. Feet swap never calls this.
        public void NotifyTrickStarted(string label, float weight)
        {
            float w = Mathf.Max(0.1f, weight);
            float maxHeat = MultiplierCap - 1f;
            Heat = Mathf.Min(maxHeat, Heat + 0.35f * w);
            Quests.AddTrick();
            float mult = Multiplier;
            float cash = trickCashBonus * w * mult;
            float xp = trickXpBonus * w * mult;
            Award(cash, xp);
            Popup?.Invoke(label + "!", new Color(1f, 0.85f, 0.3f, 1f));
            Cue?.Invoke(SfxCue.TRICK);
        }

        // Wheelie went past the balance point and looped over.
        public void NotifyLoopOut()
        {
            Heat = Mathf.Max(0f, Heat * (1f - LOOPOUT_HEAT_PENALTY));
            float maxHeat = MultiplierCap - 1f;
            if (Heat > maxHeat) Heat = Mathf.Max(0f, maxHeat);
            wheelieAnnounced = false;
            Quests.EndWheelieStreak();
            Popup?.Invoke("LOOPED OUT! MULTIPLIER DOWN", new Color(1f, 0.32f, 0.25f, 1f));
            Cue?.Invoke(SfxCue.LOOP_OUT);
        }

        // Hard wall impact: rider goes down, multiplier takes the bigger hit.
        public void NotifyCrash()
        {
            Heat = Mathf.Max(0f, Heat * (1f - CRASH_HEAT_PENALTY));
            float maxHeat = MultiplierCap - 1f;
            if (Heat > maxHeat) Heat = Mathf.Max(0f, maxHeat);
            wheelieAnnounced = false;
            Quests.EndWheelieStreak();
            Popup?.Invoke("CRASHED! MULTIPLIER DOWN", new Color(1f, 0.32f, 0.25f, 1f));
            Cue?.Invoke(SfxCue.CRASH);
        }

        // Police are on the downed rider: the get-back-on countdown started.
        public void NotifyGetBackOn(float seconds)
        {
            Popup?.Invoke("GET BACK ON!  " + Mathf.Max(0f, seconds).ToString("0.0") + "s", new Color(1f, 0.84f, 0.25f, 1f));
        }

        // Caught by the police after the get-back-on window ran out: lose the penalty.
        // Cash never goes below zero; the multiplier and pending fractions are cleared.
        public int NotifyCaught(int penalty)
        {
            int owed = Mathf.Max(0, penalty);
            int lost = Mathf.Min(owed, Cash);
            Cash -= lost;
            pendingCash = 0f;
            Heat = 0f;
            wheelieAnnounced = false;
            MarkDirty();
            SaveLocalOnly();
            PushCloud();
            Popup?.Invoke("CAUGHT!  -$" + lost, new Color(1f, 0.3f, 0.25f, 1f));
            Cue?.Invoke(SfxCue.CRASH);
            return lost;
        }

        // Spends cash on a store part. Returns false (and changes nothing) when the
        // rider cannot cover the price, so a failed purchase never half-applies.
        public bool TrySpend(int amount)
        {
            int cost = Mathf.Max(0, amount);
            if (cost == 0) return true;
            if (Cash < cost) return false;
            Cash -= cost;
            pendingCash = 0f;
            MarkDirty();
            SaveLocalOnly();
            PushCloud();
            Popup?.Invoke("-$" + cost.ToString("N0"), new Color(1f, 0.62f, 0.32f, 1f));
            Cue?.Invoke(SfxCue.CRASH);
            return true;
        }

        public void AddCash(int amount)
        {
            int gain = Mathf.Max(0, amount);
            if (gain == 0) return;
            Cash += gain;
            MarkDirty();
            SaveLocalOnly();
            PushCloud();
            Popup?.Invoke("+$" + gain.ToString("N0"), new Color(1f, 0.9f, 0.35f, 1f));
        }

        // Quest reward: jump whole levels (each level still pays its usual bonus).
        public void GrantLevels(int count)
        {
            int n = Mathf.Max(0, count);
            if (n == 0) return;
            int bonus = 0;
            for (int i = 0; i < n; i++)
            {
                Level++;
                bonus += 50 * Level;
            }
            Cash += bonus;
            MarkDirty();
            SaveLocalOnly();
            PushCloud();
            Popup?.Invoke("LEVEL UP!  LEVEL " + Level + "  +$" + bonus, new Color(1f, 0.9f, 0.35f, 1f));
            Cue?.Invoke(SfxCue.LEVEL_UP);
        }

        // Quest reward: flat XP grant that can spill over into levels.
        public void GrantXp(float amount)
        {
            if (amount <= 0f) return;
            Xp += amount;
            bool levelled = false;
            int guard = 0;
            while (Xp >= XpForNextLevel && guard++ < 256)
            {
                Xp -= XpForNextLevel;
                Level++;
                levelled = true;
                Cash += 50 * Level;
            }
            MarkDirty();
            SaveLocalOnly();
            PushCloud();
            if (levelled)
            {
                Popup?.Invoke("LEVEL UP!  LEVEL " + Level, new Color(1f, 0.9f, 0.35f, 1f));
                Cue?.Invoke(SfxCue.LEVEL_UP);
            }
        }

        public void AnnounceQuest(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            Popup?.Invoke(line, new Color(1f, 0.72f, 0.3f, 1f));
        }

        void Award(float cash, float xp)
        {
            if (cash > 0f || xp > 0f) Quests.AddEarned(cash, xp);
            if (cash > 0f)
            {
                pendingCash += cash;
                int whole = Mathf.FloorToInt(pendingCash);
                if (whole > 0)
                {
                    pendingCash -= whole;
                    Cash += whole;
                    MarkDirty();
                }
            }

            if (xp > 0f)
            {
                Xp += xp;
                MarkDirty();
                bool levelled = false;
                while (Xp >= XpForNextLevel)
                {
                    float need = XpForNextLevel;
                    Xp -= need;
                    Level++;
                    levelled = true;
                    int bonus = 50 * Level;
                    Cash += bonus;
                    Popup?.Invoke("LEVEL UP!  LEVEL " + Level + "  +$" + bonus, new Color(1f, 0.9f, 0.35f, 1f));
                    Cue?.Invoke(SfxCue.LEVEL_UP);
                }
                if (levelled) PushCloud();
            }
        }

        void MarkDirty()
        {
            dirty = true;
            cloudDirty = true;
        }

        void TickSave(float dt)
        {
            if (!persist) return;
            if (dirty)
            {
                saveTimer += dt;
                if (saveTimer >= 1f)
                {
                    saveTimer = 0f;
                    SaveLocalOnly();
                }
            }
            if (cloudDirty)
            {
                cloudSaveTimer += dt;
                if (cloudSaveTimer >= Mathf.Max(1f, cloudSaveInterval))
                {
                    cloudSaveTimer = 0f;
                    PushCloud();
                }
            }
        }

        public void Save()
        {
            if (!persist) return;
            SaveLocalOnly();
        }

        void SaveLocalOnly()
        {
            dirty = false;
            saveTimer = 0f;
            if (!persist) return;
            PlayerPrefs.SetInt(keyPrefix + "cash", Cash);
            PlayerPrefs.SetInt(keyPrefix + "level", Level);
            PlayerPrefs.SetFloat(keyPrefix + "xp", Xp);
            PlayerPrefs.Save();
        }

        public void Load()
        {
            cloudSaveTimer = 0f;
            cloudDirty = false;
            cloudSynced = false;
            if (!persist)
            {
                Level = 1;
                Cash = 0;
                Xp = 0f;
                Heat = 0f;
                return;
            }

            Level = Mathf.Max(1, PlayerPrefs.GetInt(keyPrefix + "level", 1));
            Cash = Mathf.Max(0, PlayerPrefs.GetInt(keyPrefix + "cash", 0));
            Xp = Mathf.Max(0f, PlayerPrefs.GetFloat(keyPrefix + "xp", 0f));
            Heat = 0f;

            // Clean up any legacy/overgrown XP so the bar always starts inside its level.
            int guard = 0;
            while (Xp >= XpForNextLevel && guard++ < 256)
            {
                Xp -= XpForNextLevel;
                Level++;
            }
        }

        // ---------------- PlayFab progress sync ----------------

        // Called when the PlayFab account has no progress record yet.
        public void OnCloudProgressEmpty()
        {
            cloudSynced = true;
            cloudDirty = true;
            cloudSaveTimer = 0f;
            PushCloud();
        }

        // Merges the account's cloud progress with the local save. Cloud wins only when
        // it is genuinely ahead (higher level, then higher XP, then more cash); otherwise
        // the local save is kept and pushed up so the account catches up.
        // Returns true when the cloud values replaced the local progress.
        public bool ApplyCloudProgress(int cloudLevel, float cloudXp, int cloudCash)
        {
            cloudSynced = true;
            cloudSaveTimer = 0f;

            int level = Mathf.Max(1, cloudLevel);
            float xp = cloudXp;
            if (float.IsNaN(xp) || float.IsInfinity(xp) || xp < 0f) xp = 0f;
            int guard = 0;
            while (xp >= XpNeeded(level) && guard++ < 256)
            {
                xp -= XpNeeded(level);
                level++;
            }
            int cash = Mathf.Max(0, cloudCash);

            bool cloudAhead = level > Level ||
                (level == Level && (xp > Xp + 0.01f || (Mathf.Abs(xp - Xp) <= 0.01f && cash > Cash)));

            if (cloudAhead)
            {
                Level = level;
                Xp = xp;
                Cash = cash;
                Heat = 0f;
                pendingCash = 0f;
                wheelieAnnounced = false;
                cloudDirty = false;
                CloudAppliedCount++;
                SaveLocalOnly();
                if (network != null) network.SyncCash(Cash);
                Popup?.Invoke("CLOUD PROGRESS LOADED", new Color(0.45f, 0.8f, 1f, 1f));
                return true;
            }

            // Local is ahead or equal: keep it and make sure the account gets the latest values.
            cloudDirty = true;
            PushCloud();
            return false;
        }

        // Pushes the latest progress to PlayFab when logged in. Returns true when queued.
        public bool PushCloud()
        {
            if (network == null) ResolveNetwork();
            if (network == null || !persist || !network.IsPlayFabLoggedIn) return false;
            cloudSaveTimer = 0f;
            CloudPushRequested++;
            bool queued = network.SaveProgress(Cash, Level, Xp);
            // The CASH virtual-currency balance is kept level with the save as a delta,
            // so the PlayFab economy shows the same wallet the HUD does.
            network.SyncCash(Cash);
            if (queued)
            {
                CloudPushCount++;
                cloudDirty = false;
            }
            return queued;
        }

        void PushFinal()
        {
            if (!persist || !cloudSynced || !cloudDirty) return;
            if (network == null) ResolveNetwork();
            if (network == null || !network.IsPlayFabLoggedIn) return;
            CloudPushRequested++;
            if (network.SaveProgress(Cash, Level, Xp)) CloudPushCount++;
            network.SyncCash(Cash);
        }

        public void ResetProgress()
        {
            Cash = 0;
            Level = 1;
            Xp = 0f;
            Heat = 0f;
            pendingCash = 0f;
            wheelieAnnounced = false;
            dirty = true;
            cloudDirty = true;
            cloudSaveTimer = 0f;
            SaveLocalOnly();
            PushCloud();
        }
    }
}
