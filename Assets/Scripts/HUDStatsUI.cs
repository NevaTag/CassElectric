using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // Drives the cash / multiplier / level / XP widgets and the centre popup text.
    public class HUDStatsUI : MonoBehaviour
    {
        public CashLevelSystem economy;

        [Header("TEXT")]
        public Text cashText;
        public Text multiplierText;
        public Text levelText;
        public Text xpText;
        public Text popupText;

        [Header("BARS")]
        public Image multiplierBar;
        public Image xpBar;

        [Header("POPUP")]
        public float popupDuration = 1.7f;
        public float popupRise = 26f;

        int lastCash = int.MinValue;
        int lastLevel = int.MinValue;
        int lastXpShown = int.MinValue;
        int lastXpNeed = int.MinValue;
        float lastMult = -1f;

        float popupTimer;
        Color popupColor = Color.white;
        Vector2 popupBasePos;
        bool popupBaseCaptured;

        bool subscribed;

        void OnEnable()
        {
            TrySubscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void Start()
        {
            if (economy == null) economy = FindFirstObjectByType<CashLevelSystem>();
            TrySubscribe();
            if (popupText != null)
            {
                popupBasePos = ((RectTransform)popupText.transform).anchoredPosition;
                popupBaseCaptured = true;
                SetPopupAlpha(0f);
            }
        }

        void OnDestroy()
        {
            Unsubscribe();
        }

        void TrySubscribe()
        {
            if (subscribed || !isActiveAndEnabled || economy == null) return;
            economy.Popup += ShowPopup;
            subscribed = true;
        }

        void Unsubscribe()
        {
            if (!subscribed || economy == null) return;
            economy.Popup -= ShowPopup;
            subscribed = false;
        }

        void Update()
        {
            if (economy != null)
            {
                if (economy.Cash != lastCash)
                {
                    lastCash = economy.Cash;
                    if (cashText != null) cashText.text = "$" + economy.Cash.ToString("N0");
                }

                float mult = economy.Multiplier;
                if (Mathf.Abs(mult - lastMult) >= 0.005f)
                {
                    lastMult = mult;
                    if (multiplierText != null)
                    {
                        multiplierText.text = "x" + mult.ToString("0.0");
                        multiplierText.color = Color.Lerp(new Color(1f, 0.92f, 0.55f, 1f), new Color(1f, 0.35f, 0.12f, 1f),
                            Mathf.InverseLerp(1f, CashLevelSystem.MAX_MULTIPLIER, mult));
                    }
                }

                if (economy.Level != lastLevel)
                {
                    lastLevel = economy.Level;
                    if (levelText != null) levelText.text = economy.Level.ToString();
                }

                int xpNow = Mathf.FloorToInt(economy.Xp);
                int xpNeed = Mathf.RoundToInt(economy.XpForNextLevel);
                if (xpNow != lastXpShown || xpNeed != lastXpNeed)
                {
                    lastXpShown = xpNow;
                    lastXpNeed = xpNeed;
                    if (xpText != null) xpText.text = "XP  " + xpNow + " / " + xpNeed;
                }

                if (multiplierBar != null) multiplierBar.fillAmount = economy.Heat01;
                if (xpBar != null) xpBar.fillAmount = Mathf.Clamp01(economy.Xp / Mathf.Max(1f, economy.XpForNextLevel));
            }

            if (popupText != null && popupTimer > 0f)
            {
                popupTimer -= Time.unscaledDeltaTime;
                float a = Mathf.Clamp01(popupTimer / 0.45f);
                SetPopupAlpha(popupTimer > 0f ? a : 0f);
                if (popupBaseCaptured)
                {
                    RectTransform rt = (RectTransform)popupText.transform;
                    float shown = Mathf.Clamp01(1f - popupTimer / popupDuration);
                    rt.anchoredPosition = popupBasePos + new Vector2(0f, popupRise * shown);
                }
            }
        }

        public void ShowPopup(string message, Color color)
        {
            if (popupText == null)
            {
                Debug.Log("[CASS] " + message);
                return;
            }
            popupText.text = message;
            popupColor = color;
            popupTimer = popupDuration;
            SetPopupAlpha(1f);
            if (!popupBaseCaptured)
            {
                popupBasePos = ((RectTransform)popupText.transform).anchoredPosition;
                popupBaseCaptured = true;
            }
        }

        void SetPopupAlpha(float a)
        {
            if (popupText == null) return;
            Color c = popupColor;
            c.a = a;
            popupText.color = c;
        }
    }
}
