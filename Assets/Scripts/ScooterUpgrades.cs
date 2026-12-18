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

    // Owned parts + the stacked buff totals they feed into GameSettings.
    // Purchases persist in PlayerPrefs and ride up to PlayFab user data with the
    // rest of the progress save, so a reinstall keeps the build.
    public static class ScooterUpgrades
    {
        public const string KeyPrefix = "cass.store.";
        public const string OwnedCsvKey = "cass.store.owned";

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
        static bool loaded;
        static float cachedAccel = -1f, cachedSpeed = -1f, cachedBrake = -1f;

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            owned.Clear();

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
            RebuildCache();
        }

        static void RebuildCache()
        {
            float a = 0f, s = 0f, b = 0f;
            for (int i = 0; i < Catalogue.Length; i++)
            {
                UpgradeItem item = Catalogue[i];
                if (!owned.Contains(item.id)) continue;
                a += item.accelPct;
                s += item.speedPct;
                b += item.brakePct;
            }
            cachedAccel = a / 100f;
            cachedSpeed = s / 100f;
            cachedBrake = b / 100f;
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

        public static int OwnedCount
        {
            get { EnsureLoaded(); return owned.Count; }
        }

        // Stacked buffs as fractions: 0.15 == +15%.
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
                message = item.name + " ALREADY FITTED";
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

        // Grants a part without charging (cloud restore, smoke tests).
        public static bool Grant(string id)
        {
            EnsureLoaded();
            if (Find(id) == null) return false;
            bool added = owned.Add(id);
            PlayerPrefs.SetInt(KeyPrefix + id, 1);
            PlayerPrefs.SetString(OwnedCsvKey, ExportOwnedCsv());
            PlayerPrefs.Save();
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
            PlayerPrefs.Save();
            owned.Clear();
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

        // Restores an owned list from PlayFab. Unknown ids are ignored so an older
        // client cannot crash on a part id it does not know about.
        public static bool ImportOwnedCsv(string csv)
        {
            EnsureLoaded();
            if (csv == null) return false;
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
            PlayerPrefs.Save();
            RebuildCache();
            Changed?.Invoke();
            return true;
        }
    }
}
