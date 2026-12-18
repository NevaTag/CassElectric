using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace CassPrototype
{
    public enum CosmeticSection
    {
        TAGS = 0,
        HATS = 1,
        SKIN = 2
    }

    public enum CosmeticBuyResult
    {
        BOUGHT = 0,
        ALREADY_OWNED = 1,
        TOO_EXPENSIVE = 2,
        UNKNOWN_ITEM = 3,
        NOT_FOR_SALE = 4
    }

    // One cosmetic. PlayFab item id == id, so GrantItemsToUser(ItemIds: [id]) or a
    // user-data "cosmetics" CSV entry unlocks the same row.
    public sealed class CosmeticItem
    {
        public readonly string id;
        public readonly CosmeticSection section;
        public readonly string name;
        public readonly string detail;
        public readonly int price;
        public readonly bool forSale;
        public readonly string tagText;      // text worn above the head (empty = not a tag)
        public readonly Color colorA;
        public readonly Color colorB;
        public readonly Color colorC;
        public readonly Color skinColor;     // used by SKIN items
        public readonly bool isColourWheel;

        public CosmeticItem(string id, CosmeticSection section, string name, string detail,
            int price, bool forSale, string tagText, Color colorA, Color colorB, Color colorC,
            Color skinColor, bool isColourWheel = false)
        {
            this.id = id;
            this.section = section;
            this.name = name;
            this.detail = detail;
            this.price = Mathf.Max(0, price);
            this.forSale = forSale;
            this.tagText = tagText ?? "";
            this.colorA = colorA;
            this.colorB = colorB;
            this.colorC = colorC;
            this.skinColor = skinColor;
            this.isColourWheel = isColourWheel;
        }

        public string PriceLabel
        {
            get { return forSale ? "$" + price.ToString("N0", CultureInfo.InvariantCulture) : ""; }
        }
    }

    // Cosmetic catalogue: TAGS / HATS / SKIN. Ownership and equipment are local in
    // PlayerPrefs and ride to PlayFab user data (owned CSV + equipped blob) and
    // PlayFab inventory (item ids == cosmetic ids).
    public static class Cosmetics
    {
        public const string OwnedCsvKey = "cass.cos.owned";
        public const string EquippedTagKey = "cass.cos.tag";
        public const string EquippedHatKey = "cass.cos.hat";
        public const string EquippedSkinKey = "cass.cos.skin";
        public const string WheelHueKey = "cass.cos.hue";
        public const string ItemPrefPrefix = "cass.cos.item.";

        public const string IdOwnerTag = "tag_owner";
        public const string IdWheelieLegend = "tag_wheelie";
        public const string IdIronLegs = "tag_ironlegs";
        public const string IdRoadKing = "tag_roadking";
        public const string IdMtbHelmet = "hat_mtb";
        public const string IdColourWheel = "skin_colourwheel";

        public const float WheelieLegendSeconds = 150f;
        public const int SkinPrice = 100;
        public const int ColourWheelPrice = 1500;
        public const int HelmetPrice = 150;

        public static event Action Changed;

        static readonly CosmeticItem[] catalogue =
        {
            // ---- TAGS ----
            new CosmeticItem(IdOwnerTag, CosmeticSection.TAGS, "OWNER TAG",
                "SHOWS OWNER ABOVE YOUR HEAD", 0, false, "OWNER",
                new Color(0.15f, 0.45f, 1f), new Color(0.55f, 0.82f, 1f), new Color(1f, 1f, 1f), Color.white),
            new CosmeticItem(IdWheelieLegend, CosmeticSection.TAGS, "WHEELIE LEGEND",
                "HOLD ONE WHEELIE FOR 150 SECONDS", 0, false, "WHEELIE LEGEND",
                new Color(1f, 0.16f, 0.10f), new Color(1f, 0.62f, 0.55f), new Color(1f, 1f, 1f), Color.white),
            new CosmeticItem(IdIronLegs, CosmeticSection.TAGS, "IRON LEGS",
                "FINISH THE WHEELIES ALL-TIME QUEST", 0, false, "IRON LEGS",
                new Color(1f, 0.48f, 0.10f), new Color(1f, 0.84f, 0.25f), new Color(1f, 0.96f, 0.75f), Color.white),
            new CosmeticItem(IdRoadKing, CosmeticSection.TAGS, "ROAD KING",
                "FINISH THE DISTANCE ALL-TIME QUEST", 0, false, "ROAD KING",
                new Color(0.16f, 0.85f, 0.35f), new Color(0.45f, 0.95f, 0.65f), new Color(0.8f, 1f, 0.9f), Color.white),

            // ---- HATS ----
            new CosmeticItem(IdMtbHelmet, CosmeticSection.HATS, "MTB HELMET",
                "FULL-FACE MOUNTAIN BIKE SHELL", HelmetPrice, true, "",
                Color.white, Color.white, Color.white, Color.white),

            // ---- SKIN ($100 each) ----
            new CosmeticItem("skin_red", CosmeticSection.SKIN, "RED", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.88f, 0.21f, 0.17f)),
            new CosmeticItem("skin_blue", CosmeticSection.SKIN, "BLUE", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.17f, 0.42f, 0.88f)),
            new CosmeticItem("skin_green", CosmeticSection.SKIN, "GREEN", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.18f, 0.75f, 0.29f)),
            new CosmeticItem("skin_purple", CosmeticSection.SKIN, "PURPLE", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.56f, 0.25f, 0.88f)),
            new CosmeticItem("skin_pink", CosmeticSection.SKIN, "PINK", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.92f, 0.35f, 0.65f)),
            new CosmeticItem("skin_cyan", CosmeticSection.SKIN, "CYAN", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.17f, 0.84f, 0.88f)),
            new CosmeticItem("skin_gold", CosmeticSection.SKIN, "GOLD", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.92f, 0.71f, 0.14f)),
            new CosmeticItem("skin_black", CosmeticSection.SKIN, "BLACK", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.10f, 0.10f, 0.13f)),
            new CosmeticItem("skin_white", CosmeticSection.SKIN, "WHITE", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(0.93f, 0.93f, 0.93f)),
            new CosmeticItem("skin_orange", CosmeticSection.SKIN, "ORANGE", "SINGLE COLOUR SKIN", SkinPrice, true, "",
                Color.white, Color.white, Color.white, new Color(1f, 0.48f, 0.08f)),
            new CosmeticItem(IdColourWheel, CosmeticSection.SKIN, "COLOUR WHEEL",
                "UNLOCKS ANY COLOUR ON THE HUE SLIDER", ColourWheelPrice, true, "",
                Color.white, Color.white, Color.white, Color.white, true),
        };

        static readonly HashSet<string> owned = new HashSet<string>();
        static bool loaded;

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            owned.Clear();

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
            for (int i = 0; i < catalogue.Length; i++)
            {
                if (PlayerPrefs.GetInt(ItemPrefPrefix + catalogue[i].id, 0) == 1)
                    owned.Add(catalogue[i].id);
            }
            SanitizeEquipped();
        }

        // Clears an equipped id the player does not own (e.g. save wiped locally).
        static void SanitizeEquipped()
        {
            if (!IsOwnedInternal(PlayerPrefs.GetString(EquippedTagKey, ""))) PlayerPrefs.SetString(EquippedTagKey, "");
            if (!IsOwnedInternal(PlayerPrefs.GetString(EquippedHatKey, ""))) PlayerPrefs.SetString(EquippedHatKey, "");
            if (!IsOwnedInternal(PlayerPrefs.GetString(EquippedSkinKey, ""))) PlayerPrefs.SetString(EquippedSkinKey, "");
        }

        static bool IsOwnedInternal(string id)
        {
            return !string.IsNullOrEmpty(id) && owned.Contains(id);
        }

        public static int Count { get { return catalogue.Length; } }
        public static CosmeticItem At(int index) { return catalogue[Mathf.Clamp(index, 0, catalogue.Length - 1)]; }

        public static CosmeticItem Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < catalogue.Length; i++)
                if (catalogue[i].id == id) return catalogue[i];
            return null;
        }

        public static CosmeticItem[] ItemsInSection(CosmeticSection section)
        {
            List<CosmeticItem> list = new List<CosmeticItem>();
            for (int i = 0; i < catalogue.Length; i++)
                if (catalogue[i].section == section) list.Add(catalogue[i]);
            return list.ToArray();
        }

        public static bool IsOwned(string id)
        {
            EnsureLoaded();
            return IsOwnedInternal(id);
        }

        public static int OwnedCount
        {
            get
            {
                EnsureLoaded();
                int n = 0;
                for (int i = 0; i < catalogue.Length; i++)
                    if (owned.Contains(catalogue[i].id)) n++;
                return n;
            }
        }

        public static string SectionLabel(CosmeticSection section)
        {
            switch (section)
            {
                case CosmeticSection.TAGS: return "TAGS";
                case CosmeticSection.HATS: return "HATS";
                case CosmeticSection.SKIN: return "SKIN";
                default: return "COSMETICS";
            }
        }

        // ---- ownership ----

        public static bool Grant(string id)
        {
            EnsureLoaded();
            if (Find(id) == null) return false;
            bool added = owned.Add(id);
            PlayerPrefs.SetInt(ItemPrefPrefix + id, 1);
            PlayerPrefs.SetString(OwnedCsvKey, ExportOwnedCsv());
            PlayerPrefs.Save();
            if (added)
            {
                Debug.Log("[CASS] Cosmetic unlocked: " + id);
                Changed?.Invoke();
            }
            return added;
        }

        public static CosmeticBuyResult Buy(string id, CashLevelSystem wallet, out string message)
        {
            EnsureLoaded();
            CosmeticItem item = Find(id);
            if (item == null)
            {
                message = "UNKNOWN COSMETIC";
                return CosmeticBuyResult.UNKNOWN_ITEM;
            }
            if (!item.forSale)
            {
                message = item.name + " IS NOT FOR SALE";
                return CosmeticBuyResult.NOT_FOR_SALE;
            }
            if (IsOwnedInternal(id))
            {
                message = item.name + " ALREADY OWNED";
                return CosmeticBuyResult.ALREADY_OWNED;
            }
            if (wallet == null)
            {
                message = "NO WALLET - PROGRESS NOT LOADED";
                return CosmeticBuyResult.TOO_EXPENSIVE;
            }
            if (!wallet.TrySpend(item.price))
            {
                int missing = item.price - wallet.Cash;
                message = "NEED $" + Mathf.Max(0, missing).ToString("N0", CultureInfo.InvariantCulture) + " MORE";
                return CosmeticBuyResult.TOO_EXPENSIVE;
            }
            Grant(id);
            message = item.name + " UNLOCKED";
            return CosmeticBuyResult.BOUGHT;
        }

        public static string ExportOwnedCsv()
        {
            EnsureLoaded();
            List<string> ids = new List<string>();
            for (int i = 0; i < catalogue.Length; i++)
                if (owned.Contains(catalogue[i].id)) ids.Add(catalogue[i].id);
            return string.Join(",", ids.ToArray());
        }

        public static bool ImportOwnedCsv(string csv)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(csv)) return false;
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
            for (int i = 0; i < catalogue.Length; i++)
                if (owned.Contains(catalogue[i].id)) PlayerPrefs.SetInt(ItemPrefPrefix + catalogue[i].id, 1);
            PlayerPrefs.Save();
            Changed?.Invoke();
            return true;
        }

        public static void ClearAll()
        {
            EnsureLoaded();
            owned.Clear();
            for (int i = 0; i < catalogue.Length; i++)
                PlayerPrefs.DeleteKey(ItemPrefPrefix + catalogue[i].id);
            PlayerPrefs.DeleteKey(OwnedCsvKey);
            PlayerPrefs.DeleteKey(EquippedTagKey);
            PlayerPrefs.DeleteKey(EquippedHatKey);
            PlayerPrefs.DeleteKey(EquippedSkinKey);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static string ExportEquipped()
        {
            EnsureLoaded();
            return PlayerPrefs.GetString(EquippedTagKey, "") + "|" +
                   PlayerPrefs.GetString(EquippedHatKey, "") + "|" +
                   PlayerPrefs.GetString(EquippedSkinKey, "") + "|" +
                   WheelHue.ToString("0.###", CultureInfo.InvariantCulture);
        }

        // Merges the worn set from PlayFab. Only items owned on this device apply.
        public static bool ImportEquipped(string blob)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(blob)) return false;
            string[] parts = blob.Split('|');
            if (parts.Length < 4) return false;
            bool changed = false;
            string tag = parts[0] != null ? parts[0].Trim() : "";
            string hat = parts[1] != null ? parts[1].Trim() : "";
            string skin = parts[2] != null ? parts[2].Trim() : "";
            float hue;
            if (float.TryParse(parts[3].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out hue) &&
                !float.IsNaN(hue) && !float.IsInfinity(hue) &&
                Mathf.Abs(Mathf.Repeat(hue, 1f) - WheelHue) > 0.001f)
            {
                PlayerPrefs.SetFloat(WheelHueKey, Mathf.Repeat(hue, 1f));
                changed = true;
            }
            if (IsOwnedInternal(tag) && GetEquipped(CosmeticSection.TAGS) != tag)
            {
                PlayerPrefs.SetString(EquippedTagKey, tag);
                changed = true;
            }
            if (IsOwnedInternal(hat) && GetEquipped(CosmeticSection.HATS) != hat)
            {
                PlayerPrefs.SetString(EquippedHatKey, hat);
                changed = true;
            }
            if (IsOwnedInternal(skin) && GetEquipped(CosmeticSection.SKIN) != skin)
            {
                PlayerPrefs.SetString(EquippedSkinKey, skin);
                changed = true;
            }
            if (changed)
            {
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
            return changed;
        }

        // ---- equip ----

        public static string GetEquipped(CosmeticSection section)
        {
            EnsureLoaded();
            switch (section)
            {
                case CosmeticSection.TAGS: return PlayerPrefs.GetString(EquippedTagKey, "");
                case CosmeticSection.HATS: return PlayerPrefs.GetString(EquippedHatKey, "");
                default: return PlayerPrefs.GetString(EquippedSkinKey, "");
            }
        }

        public static bool IsEquipped(string id)
        {
            CosmeticItem item = Find(id);
            if (item == null) return false;
            return GetEquipped(item.section) == id;
        }

        // Equipping an id requires ownership. An empty/null id unequips the slot.
        public static bool Equip(string id)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(id))
            {
                PlayerPrefs.SetString(EquippedTagKey, "");
                PlayerPrefs.SetString(EquippedHatKey, "");
                PlayerPrefs.SetString(EquippedSkinKey, "");
                PlayerPrefs.Save();
                Changed?.Invoke();
                return true;
            }
            CosmeticItem item = Find(id);
            if (item == null || !IsOwnedInternal(id)) return false;
            SetEquippedKey(item.section, id);
            PlayerPrefs.Save();
            Changed?.Invoke();
            return true;
        }

        public static bool Unequip(CosmeticSection section)
        {
            EnsureLoaded();
            SetEquippedKey(section, "");
            PlayerPrefs.Save();
            Changed?.Invoke();
            return true;
        }

        static void SetEquippedKey(CosmeticSection section, string id)
        {
            switch (section)
            {
                case CosmeticSection.TAGS: PlayerPrefs.SetString(EquippedTagKey, id ?? ""); break;
                case CosmeticSection.HATS: PlayerPrefs.SetString(EquippedHatKey, id ?? ""); break;
                default: PlayerPrefs.SetString(EquippedSkinKey, id ?? ""); break;
            }
        }

        // Toggle helper used by the cosmetics panel: equip if owned & not worn, else unequip.
        public static bool ToggleEquip(string id)
        {
            if (Find(id) == null) return false;
            if (IsEquipped(id)) return Unequip(Find(id).section);
            return Equip(id);
        }

        public static float WheelHue
        {
            get { return Mathf.Repeat(PlayerPrefs.GetFloat(WheelHueKey, 0.58f), 1f); }
            set
            {
                PlayerPrefs.SetFloat(WheelHueKey, Mathf.Repeat(value, 1f));
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool HasActiveSkin
        {
            get
            {
                EnsureLoaded();
                string id = GetEquipped(CosmeticSection.SKIN);
                return !string.IsNullOrEmpty(id) && IsOwnedInternal(id);
            }
        }

        // Colour the player model should wear. Returns white when no skin is equipped.
        public static Color ActiveSkinColor
        {
            get
            {
                EnsureLoaded();
                string id = GetEquipped(CosmeticSection.SKIN);
                CosmeticItem item = Find(id);
                if (item == null || item.section != CosmeticSection.SKIN || !IsOwnedInternal(id)) return Color.white;
                if (item.isColourWheel) return Color.HSVToRGB(WheelHue, 0.78f, 0.95f);
                return item.skinColor;
            }
        }

        // ---- worn tag ----

        public static string ActiveTagId
        {
            get
            {
                EnsureLoaded();
                string id = GetEquipped(CosmeticSection.TAGS);
                CosmeticItem item = Find(id);
                return item != null && item.section == CosmeticSection.TAGS && IsOwnedInternal(id) ? id : "";
            }
        }

        public static string ActiveTagText
        {
            get
            {
                string id = ActiveTagId;
                return string.IsNullOrEmpty(id) ? "" : Find(id).tagText;
            }
        }

        public static bool TryGetTagGradient(string id, out Color a, out Color b, out Color c)
        {
            CosmeticItem item = Find(id);
            if (item == null)
            {
                a = b = c = Color.white;
                return false;
            }
            a = item.colorA;
            b = item.colorB;
            c = item.colorC;
            return true;
        }

        public static string ActiveHatId
        {
            get
            {
                EnsureLoaded();
                string id = GetEquipped(CosmeticSection.HATS);
                CosmeticItem item = Find(id);
                return item != null && item.section == CosmeticSection.HATS && IsOwnedInternal(id) ? id : "";
            }
        }

        // Called by the quest tracker when a single continuous wheelie passes 150 s.
        public static bool UnlockWheelieLegend()
        {
            return Grant(IdWheelieLegend);
        }
    }
}
