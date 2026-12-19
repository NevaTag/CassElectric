using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CassPrototype
{
    // Store sections, in the order the STORE panel lays them out.
    public enum UpgradeSection
    {
        CONTROLLER = 0,
        BATTERY = 1,
        MOTOR = 2,
        BRAKES = 3
    }

    public enum PurchaseResult
    {
        BOUGHT = 0,
        ALREADY_OWNED = 1,
        TOO_EXPENSIVE = 2,
        UNKNOWN_ITEM = 3
    }

    // One purchasable scooter part. Buffs are percentages that stack additively on
    // top of whatever the rider dialled in on the pause-menu sliders, so the store
    // is a layer above GameSettings rather than a replacement for it.
    public sealed class UpgradeItem
    {
        public readonly string id;
        public readonly UpgradeSection section;
        public readonly string name;
        public readonly string detail;
        public readonly int unitPrice;
        public readonly int units;
        public readonly float accelPct;
        public readonly float speedPct;
        public readonly float brakePct;

        public UpgradeItem(string id, UpgradeSection section, string name, string detail,
            int unitPrice, int units, float accelPct, float speedPct, float brakePct)
        {
            this.id = id;
            this.section = section;
            this.name = name;
            this.detail = detail;
            this.unitPrice = unitPrice;
            this.units = Mathf.Max(1, units);
            this.accelPct = accelPct;
            this.speedPct = speedPct;
            this.brakePct = brakePct;
        }

        // VESC ships as a pair, so the ticket price is per-unit x units.
        public int Price { get { return unitPrice * units; } }

        public string PriceLabel { get { return "$" + Price.ToString("N0", CultureInfo.InvariantCulture); } }

        public string EffectLabel
        {
            get
            {
                string s = "";
                if (accelPct > 0f) s += "+" + accelPct.ToString("0.#", CultureInfo.InvariantCulture) + "% ACCEL";
                if (speedPct > 0f)
                {
                    if (s.Length > 0) s += "   ";
                    s += "+" + speedPct.ToString("0.#", CultureInfo.InvariantCulture) + "% SPEED";
                }
                if (brakePct > 0f)
                {
                    if (s.Length > 0) s += "   ";
                    s += "+" + brakePct.ToString("0.#", CultureInfo.InvariantCulture) + "% BRAKING";
                }
                return s;
            }
        }
    }

    // Owned parts, the fitted build and the buff totals that build feeds into
    // GameSettings. One model per section; motors and controllers can be fitted
    // as a pair, and a motor pair drives the front-wheel hub visual.
    //
    // Purchases persist in PlayerPrefs and ride up to PlayFab user data with the
    // rest of the progress save, so a reinstall keeps both the parts and the build.
    public static class ScooterUpgrades
    {
        public const string KeyPrefix = "cass.store.";
        public const string OwnedCsvKey = "cass.store.owned";
        public const string EquippedCsvKey = "cass.store.equipped";
        public const string EquipKeyPrefix = "cass.store.equip.";

        public const int MaxPairCount = 2;
        const int SectionCount = 4;

        // Prices: cheapest part $3,000, best part $15,000, higher tiers climb fast.
        public static readonly UpgradeItem[] Catalogue =
        {
            new UpgradeItem("ctrl_g4ultra", UpgradeSection.CONTROLLER, "G4 ULTRA CONTROLLER",
                "STOCK FIT - SMOOTHER THROTTLE", 3000, 1, 4f, 5f, 0f),
            new UpgradeItem("ctrl_vesc", UpgradeSection.CONTROLLER, "VESC CONTROLLER",
                "SOLD AS A PAIR - ONE PER MOTOR", 4200, 2, 15f, 10f, 0f),

            new UpgradeItem("batt_72v", UpgradeSection.BATTERY, "72V BATTERY",
                "MORE HEADROOM FOR THE STOCK MOTOR", 5500, 1, 20f, 20f, 0f),
            new UpgradeItem("batt_84v", UpgradeSection.BATTERY, "84V BATTERY",
                "HIGH VOLTAGE - RUNS COOLER AT SPEED", 9800, 1, 30f, 30f, 0f),

            new UpgradeItem("motor_g4max", UpgradeSection.MOTOR, "G4 MAX MOTORS",
                "3KW EACH - DIRECT FIT", 6200, 1, 15f, 15f, 0f),
            new UpgradeItem("motor_thunder3", UpgradeSection.MOTOR, "THUNDER 3 MOTORS",
                "5KW EACH - WANTS THE VESC PAIR", 11500, 1, 20f, 20f, 0f),
            new UpgradeItem("motor_spindtend", UpgradeSection.MOTOR, "SPINDTEND MOTORS",
                "10KW EACH - RACE BUILD ONLY", 15000, 1, 40f, 45f, 0f),

            new UpgradeItem("brake_magura", UpgradeSection.BRAKES, "MAGURA BRAKES",
                "4-PISTON HYDRAULIC - SHORTER STOPS", 3400, 1, 0f, 0f, 20f)
        };

        public static event Action Changed;

        static readonly HashSet<string> owned = new HashSet<string>();
        static readonly string[] equippedId = new string[SectionCount];
        static readonly int[] equippedUnits = new int[SectionCount];
        static bool loaded;
        static float cachedAccel = -1f, cachedSpeed = -1f, cachedBrake = -1f;

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            owned.Clear();
            Array.Clear(equippedId, 0, equippedId.Length);
            Array.Clear(equippedUnits, 0, equippedUnits.Length);

            // The CSV key is the authoritative list; the per-item ints are the legacy
            // shape kept in sync so either read path gives the same answer.
            string csv = PlayerPrefs.GetString(OwnedCsvKey, "");
            if (!string.IsNullOrEmpty(csv))
            {
                string[] parts = csv.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string id = parts[i] != null ? parts[i].Trim() : "";
                    if (id.Length == 0 || Find(id) == null) continue;
                    owned.Add(id);
                }
            }

            for (int i = 0; i < Catalogue.Length; i++)
            {
                UpgradeItem item = Catalogue[i];
                if (PlayerPrefs.GetInt(KeyPrefix + item.id, 0) == 1) owned.Add(item.id);
            }

            // A save from before fitted builds existed has owned parts but no
            // equipped key. Fit the best owned model per section once, then keep
            // the player's choices from then on.
            bool hasEquippedSave = PlayerPrefs.HasKey(EquippedCsvKey);
            if (hasEquippedSave) ParseEquippedCsv(PlayerPrefs.GetString(EquippedCsvKey, ""));
            EnsureEquippedValid(!hasEquippedSave);
            if (!hasEquippedSave) SaveEquipped();
            RebuildCache();
        }

        static void RebuildCache()
        {
            float a = 0f, s = 0f, b = 0f;
            for (int i = 0; i < Catalogue.Length; i++)
            {
                UpgradeItem item = Catalogue[i];
                int units = EquippedUnits(item);
                if (units <= 0) continue;
                a += item.accelPct * units;
                s += item.speedPct * units;
                b += item.brakePct * units;
            }
            cachedAccel = a / 100f;
            cachedSpeed = s / 100f;
            cachedBrake = b / 100f;
        }

        static int SectionIndex(UpgradeSection section)
        {
            int i = (int)section;
            return i >= 0 && i < SectionCount ? i : -1;
        }

        static int EquippedUnits(UpgradeItem item)
        {
            int idx = SectionIndex(item.section);
            if (idx < 0) return 0;
            if (equippedId[idx] != item.id) return 0;
            return Mathf.Clamp(equippedUnits[idx], 1, IsPairable(item.section) ? MaxPairCount : 1);
        }

        static bool IsPairable(UpgradeSection section)
        {
            return section == UpgradeSection.CONTROLLER || section == UpgradeSection.MOTOR;
        }

        static int DefaultUnits(UpgradeItem item)
        {
            return IsPairable(item.section) ? Mathf.Clamp(item.units, 1, MaxPairCount) : 1;
        }

        // Fits a model in its section, replacing whatever was there. Does not fire
        // Changed; callers decide when a single notification covers the whole edit.
        static bool FitInternal(UpgradeItem item)
        {
            int idx = SectionIndex(item.section);
            if (idx < 0) return false;
            int units = DefaultUnits(item);
            bool changed = equippedId[idx] != item.id || equippedUnits[idx] != units;
            equippedId[idx] = item.id;
            equippedUnits[idx] = units;
            return changed;
        }

        static void EnsureEquippedValid(bool fillEmptySections)
        {
            for (int i = 0; i < SectionCount; i++)
            {
                if (string.IsNullOrEmpty(equippedId[i])) continue;
                UpgradeItem item = Find(equippedId[i]);
                if (item == null || (int)item.section != i || !owned.Contains(item.id))
                {
                    equippedId[i] = null;
                    equippedUnits[i] = 0;
                }
            }

            if (!fillEmptySections) return;

            // Owned parts but nothing fitted: pick the best owned model per section.
            for (int i = 0; i < SectionCount; i++)
            {
                if (!string.IsNullOrEmpty(equippedId[i])) continue;
                UpgradeItem best = null;
                for (int c = 0; c < Catalogue.Length; c++)
                {
                    UpgradeItem item = Catalogue[c];
                    if ((int)item.section != i || !owned.Contains(item.id)) continue;
                    if (best == null || item.Price > best.Price) best = item;
                }
                if (best != null) FitInternal(best);
            }
        }

        static void ParseEquippedCsv(string csv)
        {
            Array.Clear(equippedId, 0, equippedId.Length);
            Array.Clear(equippedUnits, 0, equippedUnits.Length);
            if (string.IsNullOrEmpty(csv)) return;

            string[] entries = csv.Split(',');
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i] != null ? entries[i].Trim() : "";
                if (entry.Length == 0) continue;
                int split = entry.LastIndexOf(':');
                string id = split > 0 ? entry.Substring(0, split).Trim() : entry;
                int units = 1;
                if (split > 0)
                {
                    int.TryParse(entry.Substring(split + 1).Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out units);
                }
                UpgradeItem item = Find(id);
                if (item == null) continue;
                int idx = SectionIndex(item.section);
                if (idx < 0) continue;
                equippedId[idx] = item.id;
                equippedUnits[idx] = Mathf.Clamp(units, 1, IsPairable(item.section) ? MaxPairCount : 1);
            }
        }

        static void SaveEquipped()
        {
            PlayerPrefs.SetString(EquippedCsvKey, ExportEquippedCsv());
            for (int i = 0; i < SectionCount; i++)
            {
                string key = EquipKeyPrefix + ((UpgradeSection)i).ToString();
                if (string.IsNullOrEmpty(equippedId[i])) PlayerPrefs.DeleteKey(key);
                else PlayerPrefs.SetString(key, equippedId[i] + ":" + equippedUnits[i].ToString(CultureInfo.InvariantCulture));
            }
            PlayerPrefs.Save();
        }

        public static UpgradeItem Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Catalogue.Length; i++)
                if (Catalogue[i].id == id) return Catalogue[i];
            return null;
        }

        public static bool IsOwned(string id)
        {
            EnsureLoaded();
            return !string.IsNullOrEmpty(id) && owned.Contains(id);
        }

        public static bool IsEquipped(string id)
        {
            EnsureLoaded();
            UpgradeItem item = Find(id);
            if (item == null) return false;
            int idx = SectionIndex(item.section);
            return idx >= 0 && equippedId[idx] == id;
        }

        public static string EquippedId(UpgradeSection section)
        {
            EnsureLoaded();
            int idx = SectionIndex(section);
            return idx >= 0 ? equippedId[idx] : null;
        }

        public static int EquippedCount(UpgradeSection section)
        {
            EnsureLoaded();
            int idx = SectionIndex(section);
            if (idx < 0 || string.IsNullOrEmpty(equippedId[idx])) return 0;
            return Mathf.Clamp(equippedUnits[idx], 1, IsPairable(section) ? MaxPairCount : 1);
        }

        public static int EquippedSlotCount
        {
            get
            {
                EnsureLoaded();
                int n = 0;
                for (int i = 0; i < SectionCount; i++)
                    if (!string.IsNullOrEmpty(equippedId[i])) n++;
                return n;
            }
        }

        public static bool IsPairable(string id)
        {
            UpgradeItem item = Find(id);
            return item != null && IsPairable(item.section);
        }

        // Reads a published build CSV ("id:units,...") without mutating local
        // state. Used to decide whether a remote proxy shows the front hub motor.
        public static bool CsvHasPair(string csv, UpgradeSection section)
        {
            if (string.IsNullOrEmpty(csv) || !IsPairable(section)) return false;
            string[] entries = csv.Split(',');
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i] != null ? entries[i].Trim() : "";
                if (entry.Length == 0) continue;
                int split = entry.LastIndexOf(':');
                string id = split > 0 ? entry.Substring(0, split).Trim() : entry;
                int units = 1;
                if (split > 0)
                {
                    int.TryParse(entry.Substring(split + 1).Trim(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out units);
                }
                UpgradeItem item = Find(id);
                if (item == null || item.section != section) continue;
                return units >= MaxPairCount;
            }
            return false;
        }

        // Fits an owned model. Motors/controllers default to the unit count the
        // catalogue sells (VESC ships as a pair); batteries/brakes fit one.
        public static bool Equip(string id)
        {
            EnsureLoaded();
            UpgradeItem item = Find(id);
            if (item == null || !owned.Contains(id)) return false;
            bool changed = FitInternal(item);
            if (!changed) return false;
            SaveEquipped();
            RebuildCache();
            Changed?.Invoke();
            return true;
        }

        public static bool Unequip(UpgradeSection section)
        {
            EnsureLoaded();
            int idx = SectionIndex(section);
            if (idx < 0 || string.IsNullOrEmpty(equippedId[idx])) return false;
            equippedId[idx] = null;
            equippedUnits[idx] = 0;
            SaveEquipped();
            RebuildCache();
            Changed?.Invoke();
            return true;
        }

        // Pair toggle used by the store: one unit -> two, two -> one.
        public static bool SetEquippedCount(string id, int count)
        {
            EnsureLoaded();
            UpgradeItem item = Find(id);
            if (item == null || !owned.Contains(id)) return false;
            int idx = SectionIndex(item.section);
            if (idx < 0) return false;
            if (!IsPairable(item.section)) count = 1;
            count = Mathf.Clamp(count, 1, IsPairable(item.section) ? MaxPairCount : 1);
            bool changed = equippedId[idx] != id || equippedUnits[idx] != count;
            equippedId[idx] = id;
            equippedUnits[idx] = count;
            if (!changed) return false;
            SaveEquipped();
            RebuildCache();
            Changed?.Invoke();
            return true;
        }

        public static bool TogglePair(string id)
        {
            EnsureLoaded();
            UpgradeItem item = Find(id);
            if (item == null || !owned.Contains(id) || !IsPairable(item.section)) return false;
            if (!IsEquipped(id)) return Equip(id);
            return SetEquippedCount(id, EquippedCount(item.section) >= MaxPairCount ? 1 : MaxPairCount);
        }

        public static int OwnedCount
        {
            get { EnsureLoaded(); return owned.Count; }
        }

        // Stacked buffs from the fitted build as fractions: 0.15 == +15%.
        public static float AccelerationBonus { get { EnsureLoaded(); return cachedAccel; } }
        public static float SpeedBonus { get { EnsureLoaded(); return cachedSpeed; } }
        public static float BrakeBonus { get { EnsureLoaded(); return cachedBrake; } }

        public static int TotalSpent
        {
            get
            {
                EnsureLoaded();
                int total = 0;
                for (int i = 0; i < Catalogue.Length; i++)
                    if (owned.Contains(Catalogue[i].id)) total += Catalogue[i].Price;
                return total;
            }
        }

        public static string SectionLabel(UpgradeSection section)
        {
            switch (section)
            {
                case UpgradeSection.CONTROLLER: return "CONTROLLER";
                case UpgradeSection.BATTERY: return "BATTERY";
                case UpgradeSection.MOTOR: return "MOTOR";
                case UpgradeSection.BRAKES: return "BRAKES";
                default: return "PARTS";
            }
        }

        public static int CountInSection(UpgradeSection section)
        {
            int n = 0;
            for (int i = 0; i < Catalogue.Length; i++)
                if (Catalogue[i].section == section) n++;
            return n;
        }

        // Buys one part. The wallet is only charged when the item is unowned and the
        // rider can afford it, so a double click can never take two payments.
        public static PurchaseResult Buy(string id, CashLevelSystem wallet, out string message)
        {
            EnsureLoaded();
            UpgradeItem item = Find(id);
            if (item == null)
            {
                message = "UNKNOWN PART";
                return PurchaseResult.UNKNOWN_ITEM;
            }
            if (owned.Contains(id))
            {
                message = item.name + " ALREADY OWNED";
                return PurchaseResult.ALREADY_OWNED;
            }
            if (wallet == null)
            {
                message = "NO WALLET - PROGRESS NOT LOADED";
                return PurchaseResult.TOO_EXPENSIVE;
            }
            if (!wallet.TrySpend(item.Price))
            {
                int missing = item.Price - wallet.Cash;
                message = "NEED $" + Mathf.Max(0, missing).ToString("N0", CultureInfo.InvariantCulture) + " MORE";
                return PurchaseResult.TOO_EXPENSIVE;
            }

            Grant(id);
            message = item.name + " FITTED";
            return PurchaseResult.BOUGHT;
        }

        // Grants a part without charging (cloud restore, owner grant, smoke tests).
        // A granted part is fitted immediately, replacing the section's old model.
        public static bool Grant(string id)
        {
            EnsureLoaded();
            UpgradeItem item = Find(id);
            if (item == null) return false;
            bool added = owned.Add(id);
            PlayerPrefs.SetInt(KeyPrefix + id, 1);
            PlayerPrefs.SetString(OwnedCsvKey, ExportOwnedCsv());
            FitInternal(item);
            SaveEquipped();
            RebuildCache();
            if (added) Changed?.Invoke();
            return added;
        }

        public static void ClearAll()
        {
            EnsureLoaded();
            for (int i = 0; i < Catalogue.Length; i++)
                PlayerPrefs.DeleteKey(KeyPrefix + Catalogue[i].id);
            PlayerPrefs.DeleteKey(OwnedCsvKey);
            PlayerPrefs.DeleteKey(EquippedCsvKey);
            for (int i = 0; i < SectionCount; i++)
                PlayerPrefs.DeleteKey(EquipKeyPrefix + ((UpgradeSection)i).ToString());
            PlayerPrefs.Save();
            owned.Clear();
            Array.Clear(equippedId, 0, equippedId.Length);
            Array.Clear(equippedUnits, 0, equippedUnits.Length);
            RebuildCache();
            Changed?.Invoke();
        }

        public static string ExportOwnedCsv()
        {
            EnsureLoaded();
            List<string> ids = new List<string>();
            for (int i = 0; i < Catalogue.Length; i++)
                if (owned.Contains(Catalogue[i].id)) ids.Add(Catalogue[i].id);
            return string.Join(",", ids.ToArray());
        }

        // Fitted build as "id:units,id:units" in catalogue section order.
        public static string ExportEquippedCsv()
        {
            EnsureLoaded();
            List<string> entries = new List<string>();
            for (int i = 0; i < SectionCount; i++)
            {
                if (string.IsNullOrEmpty(equippedId[i])) continue;
                entries.Add(equippedId[i] + ":" + equippedUnits[i].ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(",", entries.ToArray());
        }

        // Restores an owned list from PlayFab. Unknown ids are ignored so an older
        // client cannot crash on a part id it does not know about.
        public static bool ImportOwnedCsv(string csv)
        {
            EnsureLoaded();
            if (csv == null) return false;
            bool hadEquippedSave = PlayerPrefs.HasKey(EquippedCsvKey);
            bool changed = false;
            string[] parts = csv.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i] != null ? parts[i].Trim() : "";
                if (id.Length == 0 || Find(id) == null) continue;
                if (owned.Add(id)) changed = true;
            }
            if (!changed) return false;
            PlayerPrefs.SetString(OwnedCsvKey, ExportOwnedCsv());
            for (int i = 0; i < Catalogue.Length; i++)
                if (owned.Contains(Catalogue[i].id)) PlayerPrefs.SetInt(KeyPrefix + Catalogue[i].id, 1);
            EnsureEquippedValid(!hadEquippedSave);
            SaveEquipped();
            PlayerPrefs.Save();
            RebuildCache();
            Changed?.Invoke();
            return true;
        }

        // Restores the fitted build from PlayFab. Only owned parts can be fitted;
        // anything else is dropped so a stale cloud row cannot fake a build.
        public static bool ImportEquippedCsv(string csv)
        {
            EnsureLoaded();
            if (csv == null) return false;
            string before = ExportEquippedCsv();
            ParseEquippedCsv(csv);
            EnsureEquippedValid(false);
            if (before == ExportEquippedCsv()) return false;
            SaveEquipped();
            RebuildCache();
            Changed?.Invoke();
            return true;
        }
    }
}
