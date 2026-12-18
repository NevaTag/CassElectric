using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CassPrototype
{
    public enum QuestMetric
    {
        WheelieSeconds = 0,
        WheelieCount = 1,
        Tricks = 2,
        DistanceMeters = 3,
        CashEarned = 4,
        TopSpeedMps = 5,
        XpEarned = 6
    }

    public sealed class QuestDef
    {
        public readonly string id;
        public readonly string title;
        public readonly QuestMetric metric;
        public readonly bool allTime;
        public readonly float target;          // dailies / weeklies
        public readonly int rewardCash;
        public readonly int rewardLevels;
        public readonly float rewardXp;
        public readonly float[] levels;        // all-time: 5 goals
        public readonly int[] levelCash;       // all-time: cash per level
        public readonly string unlockCosmetic; // all-time: granted when level 5 lands

        public QuestDef(string id, string title, QuestMetric metric, float target,
            int rewardCash, int rewardLevels)
        {
            this.id = id;
            this.title = title;
            this.metric = metric;
            this.allTime = false;
            this.target = Mathf.Max(0.01f, target);
            this.rewardCash = Mathf.Max(0, rewardCash);
            this.rewardLevels = Mathf.Max(0, rewardLevels);
            this.rewardXp = 0f;
        }

        public QuestDef(string id, string title, QuestMetric metric, float[] levels, int[] levelCash,
            string unlockCosmetic)
        {
            this.id = id;
            this.title = title;
            this.metric = metric;
            this.allTime = true;
            this.target = 0f;
            this.rewardCash = 0;
            this.rewardLevels = 0;
            this.rewardXp = 0f;
            this.levels = levels;
            this.levelCash = levelCash;
            this.unlockCosmetic = unlockCosmetic ?? "";
        }

        public string RewardLabel
        {
            get
            {
                if (allTime) return "";
                if (rewardLevels > 0)
                    return "+" + rewardLevels + (rewardLevels == 1 ? " LEVEL" : " LEVELS");
                return "+$" + rewardCash.ToString("N0", CultureInfo.InvariantCulture);
            }
        }
    }

    public struct QuestCard
    {
        public QuestDef def;
        public float progress;
        public float target;
        public bool done;
    }

    public struct AllTimeCard
    {
        public QuestDef def;
        public int level;        // completed levels 0..5
        public float current;    // lifetime metric
        public float target;     // next level goal (0 when maxed)
        public bool maxed;
    }

    [Serializable]
    public class QuestState
    {
        public int dayIndex = -1;
        public int weekIndex = -1;
        public string[] dailyIds = new string[0];
        public float[] dailyProgress = new float[0];
        public bool[] dailyDone = new bool[0];
        public string weeklyId = "";
        public float weeklyProgress;
        public bool weeklyDone;
        public int[] allLevels = new int[0];
        public float wheelieSeconds;
        public float wheelieCount;
        public float tricks;
        public float distanceMeters;
        public float cashEarned;
        public float topSpeedMps;
        public float xpEarned;
        public float longestWheelie;
    }

    // Daily (3 active, re-rolled every 24 h), weekly (1 active, re-rolled every 7 days)
    // and all-time (5 levels each) quests. Completion grants cash, levels or XP straight
    // to the wallet; two all-time quests hand over the IRON LEGS / ROAD KING tags.
    // Progress persists locally and rides to PlayFab user data (key "quests").
    public static class Quests
    {
        public const string StateKey = "cass.q.state";
        public const string CloudStateKey = "quests";
        public const int DailySlots = 3;
        public const int AllTimeLevels = 5;

        public static event Action Changed;

        static readonly QuestDef[] dailyPool =
        {
            new QuestDef("d_wheelie30", "WHEELIE FOR 30 SECONDS", QuestMetric.WheelieSeconds, 30f, 150, 0),
            new QuestDef("d_tricks10", "LAND 10 TRICKS", QuestMetric.Tricks, 10f, 200, 0),
            new QuestDef("d_dist3", "RIDE 3 KM", QuestMetric.DistanceMeters, 3000f, 250, 0),
            new QuestDef("d_cash500", "EARN $500", QuestMetric.CashEarned, 500f, 300, 0),
            new QuestDef("d_speed72", "HIT 72 KM/H", QuestMetric.TopSpeedMps, 20f, 200, 0),
            new QuestDef("d_wheelie90", "WHEELIE FOR 90 SECONDS", QuestMetric.WheelieSeconds, 90f, 0, 1),
            new QuestDef("d_tricks25", "LAND 25 TRICKS", QuestMetric.Tricks, 25f, 400, 0),
            new QuestDef("d_dist8", "RIDE 8 KM", QuestMetric.DistanceMeters, 8000f, 0, 1),
            new QuestDef("d_xp600", "EARN 600 XP", QuestMetric.XpEarned, 600f, 400, 0),
            new QuestDef("d_speed90", "HIT 90 KM/H", QuestMetric.TopSpeedMps, 25f, 350, 0),
            new QuestDef("d_cash2000", "EARN $2,000", QuestMetric.CashEarned, 2000f, 0, 1),
            new QuestDef("d_wheelie180", "WHEELIE FOR 180 SECONDS", QuestMetric.WheelieSeconds, 180f, 600, 0)
        };

        static readonly QuestDef[] weeklyPool =
        {
            new QuestDef("w_dist50", "RIDE 50 KM THIS WEEK", QuestMetric.DistanceMeters, 50000f, 5000, 0),
            new QuestDef("w_wheelie600", "WHEELIE FOR 10 MINUTES THIS WEEK", QuestMetric.WheelieSeconds, 600f, 0, 2),
            new QuestDef("w_tricks150", "LAND 150 TRICKS THIS WEEK", QuestMetric.Tricks, 150f, 5000, 0),
            new QuestDef("w_cash25000", "EARN $25,000 THIS WEEK", QuestMetric.CashEarned, 25000f, 0, 3),
            new QuestDef("w_speed108", "HIT 108 KM/H THIS WEEK", QuestMetric.TopSpeedMps, 30f, 4500, 0),
            new QuestDef("w_xp5000", "EARN 5,000 XP THIS WEEK", QuestMetric.XpEarned, 5000f, 0, 5)
        };

        // One entry per all-time quest: 5 escalating levels, cash at every level.
        static readonly QuestDef[] allTimeDefs =
        {
            new QuestDef("at_wheelies", "WHEELIES", QuestMetric.WheelieSeconds,
                new[] { 10f, 60f, 180f, 600f, 1800f },
                new[] { 100, 300, 750, 2000, 5000 }, Cosmetics.IdIronLegs),
            new QuestDef("at_distance", "DISTANCE", QuestMetric.DistanceMeters,
                new[] { 1000f, 5000f, 20000f, 50000f, 100000f },
                new[] { 100, 300, 750, 2000, 5000 }, Cosmetics.IdRoadKing),
            new QuestDef("at_speed", "SPEED DEMON", QuestMetric.TopSpeedMps,
                new[] { 14f, 18f, 22f, 26f, 30f },
                new[] { 100, 250, 600, 1500, 4000 }, ""),
            new QuestDef("at_tricks", "TRICKSTER", QuestMetric.Tricks,
                new[] { 5f, 25f, 100f, 400f, 1000f },
                new[] { 100, 300, 750, 2000, 5000 }, ""),
            new QuestDef("at_cash", "CASH KING", QuestMetric.CashEarned,
                new[] { 1000f, 10000f, 50000f, 250000f, 1000000f },
                new[] { 100, 500, 2000, 8000, 25000 }, "")
        };

        static QuestState state;
        static bool loaded;
        static CashLevelSystem wallet;
        static float currentWheelie;
        static bool wheelieLegendThisRun;
        static bool dirty;
        static float saveTimer;

        public static void BindWallet(CashLevelSystem w)
        {
            wallet = w;
        }

        public static void UnbindWallet(CashLevelSystem w)
        {
            if (wallet == w) wallet = null;
        }

        public static QuestDef[] DailyPool { get { return dailyPool; } }
        public static QuestDef[] WeeklyPool { get { return weeklyPool; } }
        public static QuestDef[] AllTimeDefs { get { return allTimeDefs; } }

        static int DayIndex()
        {
            return (int)(DateTime.UtcNow.Date - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalDays;
        }

        static int WeekIndex(int day)
        {
            return day / 7;
        }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            state = new QuestState();
            string json = PlayerPrefs.GetString(StateKey, "");
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    QuestState parsed = JsonUtility.FromJson<QuestState>(json);
                    if (parsed != null) state = parsed;
                }
                catch (Exception)
                {
                    state = new QuestState();
                }
            }
            if (state.allLevels == null || state.allLevels.Length != allTimeDefs.Length)
            {
                int[] fresh = new int[allTimeDefs.Length];
                if (state.allLevels != null)
                    for (int i = 0; i < fresh.Length && i < state.allLevels.Length; i++) fresh[i] = Mathf.Clamp(state.allLevels[i], 0, AllTimeLevels);
                state.allLevels = fresh;
            }

            int today = DayIndex();
            int week = WeekIndex(today);
            if (state.dayIndex != today) RollDaily(today);
            if (state.weekIndex != week) RollWeekly(week);
            SaveNow();
        }

        static void RollDaily(int day)
        {
            state.dayIndex = day;
            List<QuestDef> picks = PickDistinct(dailyPool, DailySlots, day * 7919 + 17);
            state.dailyIds = new string[picks.Count];
            state.dailyProgress = new float[picks.Count];
            state.dailyDone = new bool[picks.Count];
            for (int i = 0; i < picks.Count; i++) state.dailyIds[i] = picks[i].id;
            dirty = true;
        }

        static void RollWeekly(int week)
        {
            state.weekIndex = week;
            List<QuestDef> picks = PickDistinct(weeklyPool, 1, week * 104729 + 31);
            state.weeklyId = picks.Count > 0 ? picks[0].id : "";
            state.weeklyProgress = 0f;
            state.weeklyDone = false;
            dirty = true;
        }

        // Deterministic LCG so the 3 daily picks are identical on every device for the day.
        static List<QuestDef> PickDistinct(QuestDef[] pool, int count, int seed)
        {
            List<QuestDef> copy = new List<QuestDef>(pool);
            List<QuestDef> picks = new List<QuestDef>();
            uint s = (uint)seed | 1u;
            int take = Mathf.Min(count, copy.Count);
            for (int i = 0; i < take; i++)
            {
                s = s * 1664525u + 1013904223u;
                int index = (int)((s >> 8) % (uint)copy.Count);
                picks.Add(copy[index]);
                copy.RemoveAt(index);
            }
            return picks;
        }

        static QuestDef FindInPool(QuestDef[] pool, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < pool.Length; i++)
                if (pool[i].id == id) return pool[i];
            return null;
        }

        static bool IsMaxMetric(QuestMetric metric)
        {
            return metric == QuestMetric.TopSpeedMps;
        }

        static float LifetimeValue(QuestMetric metric)
        {
            switch (metric)
            {
                case QuestMetric.WheelieSeconds: return state.wheelieSeconds;
                case QuestMetric.WheelieCount: return state.wheelieCount;
                case QuestMetric.Tricks: return state.tricks;
                case QuestMetric.DistanceMeters: return state.distanceMeters;
                case QuestMetric.CashEarned: return state.cashEarned;
                case QuestMetric.TopSpeedMps: return state.topSpeedMps;
                case QuestMetric.XpEarned: return state.xpEarned;
                default: return 0f;
            }
        }

        static void Raise()
        {
            dirty = true;
            if (Changed != null) Changed();
        }

        static void SaveNow()
        {
            dirty = false;
            saveTimer = 0f;
            PlayerPrefs.SetString(StateKey, JsonUtility.ToJson(state));
            PlayerPrefs.Save();
        }

        public static void Tick(float dt)
        {
            EnsureLoaded();
            if (dirty)
            {
                saveTimer += dt;
                if (saveTimer >= 1f) SaveNow();
            }
        }

        // Drives distance, top speed and the live wheelie streak from the ride loop.
        public static void TickRide(float dt, float speedMps, bool wheelieActive)
        {
            EnsureLoaded();
            if (dt <= 0f) return;

            float speed = Mathf.Abs(speedMps);
            float distance = speed * dt;
            state.distanceMeters += distance;
            Advance(QuestMetric.DistanceMeters, distance, false, true);
            if (speed > state.topSpeedMps) state.topSpeedMps = speed;
            Advance(QuestMetric.TopSpeedMps, speed, true, true);

            if (wheelieActive)
            {
                currentWheelie += dt;
                state.wheelieSeconds += dt;
                Advance(QuestMetric.WheelieSeconds, dt, false, true);
                if (currentWheelie > state.longestWheelie) state.longestWheelie = currentWheelie;
                if (currentWheelie >= Cosmetics.WheelieLegendSeconds && !wheelieLegendThisRun)
                {
                    wheelieLegendThisRun = true;
                    Cosmetics.UnlockWheelieLegend();
                    Announce("WHEELIE LEGEND UNLOCKED!");
                }
                CheckAllTime(QuestMetric.WheelieSeconds);
            }
            else if (currentWheelie > 0f)
            {
                currentWheelie = 0f;
                wheelieLegendThisRun = false;
            }
            Tick(dt);
        }

        public static void EndWheelieStreak()
        {
            EnsureLoaded();
            currentWheelie = 0f;
            wheelieLegendThisRun = false;
        }

        public static void AddWheelieStart()
        {
            EnsureLoaded();
            state.wheelieCount += 1f;
            Advance(QuestMetric.WheelieCount, 1f, false, true);
            CheckAllTime(QuestMetric.WheelieCount);
        }

        public static void AddTrick()
        {
            EnsureLoaded();
            state.tricks += 1f;
            Advance(QuestMetric.Tricks, 1f, false, true);
            CheckAllTime(QuestMetric.Tricks);
        }

        public static void AddEarned(float cash, float xp)
        {
            EnsureLoaded();
            if (cash > 0f)
            {
                state.cashEarned += cash;
                Advance(QuestMetric.CashEarned, cash, false, true);
            }
            if (xp > 0f)
            {
                state.xpEarned += xp;
                Advance(QuestMetric.XpEarned, xp, false, true);
            }
            CheckAllTime(QuestMetric.CashEarned);
            CheckAllTime(QuestMetric.XpEarned);
        }

        // Adds delta to every active daily/weekly quest using that metric. when
        // advanceLifetime is false the lifetime counter was already bumped by the caller.
        static void Advance(QuestMetric metric, float delta, bool maxOnly = false, bool alreadyCounted = false)
        {
            if (delta <= 0f) return;
            bool changed = false;
            bool max = maxOnly || IsMaxMetric(metric);

            for (int i = 0; i < state.dailyIds.Length; i++)
            {
                if (state.dailyDone[i]) continue;
                QuestDef def = FindInPool(dailyPool, state.dailyIds[i]);
                if (def == null || def.metric != metric) continue;
                state.dailyProgress[i] = max ? Mathf.Max(state.dailyProgress[i], delta) : state.dailyProgress[i] + delta;
                if (state.dailyProgress[i] >= def.target)
                {
                    state.dailyDone[i] = true;
                    GrantReward(def.rewardCash, def.rewardLevels, def.rewardXp);
                    Announce("DAILY DONE: " + def.title + "  " + def.RewardLabel);
                }
                changed = true;
            }

            QuestDef weekly = FindInPool(weeklyPool, state.weeklyId);
            if (weekly != null && weekly.metric == metric && !state.weeklyDone)
            {
                state.weeklyProgress = max ? Mathf.Max(state.weeklyProgress, delta) : state.weeklyProgress + delta;
                if (state.weeklyProgress >= weekly.target)
                {
                    state.weeklyDone = true;
                    GrantReward(weekly.rewardCash, weekly.rewardLevels, weekly.rewardXp);
                    Announce("WEEKLY DONE: " + weekly.title + "  " + weekly.RewardLabel);
                }
                changed = true;
            }

            if (alreadyCounted)
            {
                CheckAllTime(metric);
                changed = true;
            }
            if (changed)
            {
                Raise();
            }
        }

        static void CheckAllTime(QuestMetric metric)
        {
            for (int i = 0; i < allTimeDefs.Length; i++)
            {
                QuestDef def = allTimeDefs[i];
                if (def.metric != metric) continue;
                if (state.allLevels == null || state.allLevels.Length != allTimeDefs.Length)
                {
                    int[] fixedLevels = new int[allTimeDefs.Length];
                    if (state.allLevels != null)
                        for (int k = 0; k < fixedLevels.Length && k < state.allLevels.Length; k++)
                            fixedLevels[k] = Mathf.Clamp(state.allLevels[k], 0, AllTimeLevels);
                    state.allLevels = fixedLevels;
                }
                float value = LifetimeValue(metric);
                while (state.allLevels[i] < AllTimeLevels && value >= def.levels[state.allLevels[i]])
                {
                    int lvl = state.allLevels[i];
                    int cash = def.levelCash != null && lvl < def.levelCash.Length ? def.levelCash[lvl] : 0;
                    state.allLevels[i] = lvl + 1;
                    GrantReward(cash, 0, 0f);
                    Announce(def.title + " LEVEL " + (lvl + 1) + " COMPLETE" + (cash > 0 ? "  +$" + cash.ToString("N0", CultureInfo.InvariantCulture) : ""));
                    if (state.allLevels[i] >= AllTimeLevels && !string.IsNullOrEmpty(def.unlockCosmetic))
                    {
                        if (Cosmetics.Grant(def.unlockCosmetic))
                            Announce("TAG UNLOCKED: " + Cosmetics.Find(def.unlockCosmetic).name);
                    }
                    Raise();
                }
            }
        }

        static void GrantReward(int cash, int levels, float xp)
        {
            if (wallet == null)
            {
                CashLevelSystem found = UnityEngine.Object.FindFirstObjectByType<CashLevelSystem>();
                if (found != null) wallet = found;
            }
            if (wallet == null) return;
            if (cash > 0) wallet.AddCash(cash);
            if (levels > 0) wallet.GrantLevels(levels);
            if (xp > 0f) wallet.GrantXp(xp);
        }

        static void Announce(string line)
        {
            Debug.Log("[CASS] QUEST " + line);
            CashLevelSystem w = wallet;
            if (w != null) w.AnnounceQuest(line);
        }

        // ---- read side (used by QuestsUI) ----

        public static QuestCard[] GetDailyCards()
        {
            EnsureLoaded();
            int n = state.dailyIds != null ? state.dailyIds.Length : 0;
            List<QuestCard> list = new List<QuestCard>();
            for (int i = 0; i < n; i++)
            {
                QuestDef def = FindInPool(dailyPool, state.dailyIds[i]);
                if (def == null) continue;
                list.Add(new QuestCard
                {
                    def = def,
                    progress = Mathf.Clamp(state.dailyProgress[i], 0f, def.target),
                    target = def.target,
                    done = state.dailyDone[i]
                });
            }
            return list.ToArray();
        }

        public static QuestCard GetWeeklyCard()
        {
            EnsureLoaded();
            QuestDef def = FindInPool(weeklyPool, state.weeklyId);
            if (def == null) return new QuestCard();
            return new QuestCard
            {
                def = def,
                progress = Mathf.Clamp(state.weeklyProgress, 0f, def.target),
                target = def.target,
                done = state.weeklyDone
            };
        }

        public static AllTimeCard[] GetAllTimeCards()
        {
            EnsureLoaded();
            AllTimeCard[] cards = new AllTimeCard[allTimeDefs.Length];
            for (int i = 0; i < allTimeDefs.Length; i++)
            {
                QuestDef def = allTimeDefs[i];
                int raw = i < state.allLevels.Length ? state.allLevels[i] : 0;
                int lvl = Mathf.Clamp(raw, 0, AllTimeLevels);
                float current = LifetimeValue(def.metric);
                bool maxed = lvl >= AllTimeLevels;
                cards[i] = new AllTimeCard
                {
                    def = def,
                    level = lvl,
                    current = current,
                    target = maxed ? 0f : def.levels[lvl],
                    maxed = maxed
                };
            }
            return cards;
        }

        public static float LongestWheelie { get { EnsureLoaded(); return state.longestWheelie; } }
        public static float CurrentWheelieStreak { get { return currentWheelie; } }
        public static float Lifetime(QuestMetric metric) { EnsureLoaded(); return LifetimeValue(metric); }

        // Progress as "x / y" text for the card. Units are metric-specific.
        public static string ProgressText(QuestMetric metric, float progress, float target)
        {
            switch (metric)
            {
                case QuestMetric.WheelieSeconds:
                    return Mathf.FloorToInt(progress) + " / " + Mathf.FloorToInt(target) + " S";
                case QuestMetric.Tricks:
                    return Mathf.FloorToInt(progress) + " / " + Mathf.FloorToInt(target) + " TRICKS";
                case QuestMetric.WheelieCount:
                    return Mathf.FloorToInt(progress) + " / " + Mathf.FloorToInt(target) + " WHEELIES";
                case QuestMetric.DistanceMeters:
                    return (progress / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " / " +
                           (target / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + " KM";
                case QuestMetric.CashEarned:
                    return "$" + Mathf.FloorToInt(progress).ToString("N0", CultureInfo.InvariantCulture) + " / $" +
                           Mathf.FloorToInt(target).ToString("N0", CultureInfo.InvariantCulture);
                case QuestMetric.TopSpeedMps:
                    return Mathf.FloorToInt(progress * 3.6f) + " / " + Mathf.FloorToInt(target * 3.6f) + " KM/H";
                case QuestMetric.XpEarned:
                    return Mathf.FloorToInt(progress).ToString("N0", CultureInfo.InvariantCulture) + " / " +
                           Mathf.FloorToInt(target).ToString("N0", CultureInfo.InvariantCulture) + " XP";
                default:
                    return progress.ToString("0", CultureInfo.InvariantCulture) + " / " + target.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        // ---- persistence / cloud ----

        public static string ExportStateJson()
        {
            EnsureLoaded();
            return JsonUtility.ToJson(state);
        }

        // Adopts a PlayFab copy only when it is ahead of the local state, so a stale
        // cloud blob never rolls back progress. Within the same day/week the larger
        // progress wins so finishing a quest on one device shows up on the other.
        public static bool ImportStateJson(string json)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(json)) return false;
            QuestState cloud;
            try
            {
                cloud = JsonUtility.FromJson<QuestState>(json);
            }
            catch (Exception)
            {
                return false;
            }
            if (cloud == null) return false;

            bool changed = false;
            // Lifetime counters: take the larger of each.
            if (cloud.wheelieSeconds > state.wheelieSeconds) { state.wheelieSeconds = cloud.wheelieSeconds; changed = true; }
            if (cloud.wheelieCount > state.wheelieCount) { state.wheelieCount = cloud.wheelieCount; changed = true; }
            if (cloud.tricks > state.tricks) { state.tricks = cloud.tricks; changed = true; }
            if (cloud.distanceMeters > state.distanceMeters) { state.distanceMeters = cloud.distanceMeters; changed = true; }
            if (cloud.cashEarned > state.cashEarned) { state.cashEarned = cloud.cashEarned; changed = true; }
            if (cloud.topSpeedMps > state.topSpeedMps) { state.topSpeedMps = cloud.topSpeedMps; changed = true; }
            if (cloud.xpEarned > state.xpEarned) { state.xpEarned = cloud.xpEarned; changed = true; }
            if (cloud.longestWheelie > state.longestWheelie) { state.longestWheelie = cloud.longestWheelie; changed = true; }

            // All-time levels: per-quest max.
            if (cloud.allLevels != null)
            {
                for (int i = 0; i < state.allLevels.Length && i < cloud.allLevels.Length; i++)
                {
                    if (cloud.allLevels[i] > state.allLevels[i])
                    {
                        state.allLevels[i] = Mathf.Clamp(cloud.allLevels[i], 0, AllTimeLevels);
                        changed = true;
                    }
                }
            }

            // Daily: only merge within the same 24 h day.
            if (cloud.dayIndex == state.dayIndex && cloud.dailyIds != null)
            {
                for (int i = 0; i < state.dailyIds.Length; i++)
                {
                    int ci = Array.IndexOf(cloud.dailyIds, state.dailyIds[i]);
                    if (ci < 0 || cloud.dailyProgress == null || ci >= cloud.dailyProgress.Length) continue;
                    if (cloud.dailyProgress[ci] > state.dailyProgress[i])
                    {
                        state.dailyProgress[i] = cloud.dailyProgress[ci];
                        changed = true;
                    }
                    if (cloud.dailyDone != null && ci < cloud.dailyDone.Length && cloud.dailyDone[ci] && !state.dailyDone[i])
                    {
                        state.dailyDone[i] = true;
                        changed = true;
                    }
                }
            }

            // Weekly: only merge within the same week bucket.
            if (cloud.weekIndex == state.weekIndex && cloud.weeklyId == state.weeklyId)
            {
                if (cloud.weeklyProgress > state.weeklyProgress)
                {
                    state.weeklyProgress = cloud.weeklyProgress;
                    changed = true;
                }
                if (cloud.weeklyDone && !state.weeklyDone)
                {
                    state.weeklyDone = true;
                    changed = true;
                }
            }

            if (changed)
            {
                SaveNow();
                if (Changed != null) Changed();
            }
            return changed;
        }

        public static void ClearAll()
        {
            loaded = true;
            state = new QuestState();
            state.allLevels = new int[allTimeDefs.Length];
            currentWheelie = 0f;
            wheelieLegendThisRun = false;
            PlayerPrefs.DeleteKey(StateKey);
            PlayerPrefs.Save();
            int today = DayIndex();
            RollDaily(today);
            RollWeekly(WeekIndex(today));
            SaveNow();
            if (Changed != null) Changed();
        }

        // Smoke helper: force the clock buckets so rollover is testable without waiting.
        public static void DebugForceDay(int dayIndex, int weekIndex)
        {
            EnsureLoaded();
            if (state.dayIndex != dayIndex) RollDaily(dayIndex);
            if (state.weekIndex != weekIndex) RollWeekly(weekIndex);
            SaveNow();
            if (Changed != null) Changed();
        }
    }
}
