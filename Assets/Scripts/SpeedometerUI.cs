using UnityEngine;
using UnityEngine.UI;

namespace CassPrototype
{
    // HUD speedometer: big number + KM/H unit + fill bar + max-speed label.
    // Reads ScooterController.CurrentKmh every frame.
    public class SpeedometerUI : MonoBehaviour
    {
        public ScooterController scooter;
        public Text speedValueText;
        public Text speedUnitText;
        public Text maxSpeedText;
        public Image speedBar;
        public float smooth = 12f;

        float shown;
        int lastInt = -1;
        int lastMax = -1;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float kmh = scooter != null ? scooter.CurrentKmh : 0f;
            shown = Mathf.Lerp(shown, kmh, 1f - Mathf.Exp(-smooth * dt));

            int value = Mathf.RoundToInt(shown);
            if (speedValueText != null && value != lastInt)
            {
                lastInt = value;
                speedValueText.text = value.ToString();
            }

            if (speedBar != null)
            {
                float max = Mathf.Max(1f, GameSettings.EffectiveMaxSpeedKmh);
                speedBar.fillAmount = Mathf.Clamp01(shown / max);
            }

            if (maxSpeedText != null)
            {
                int max = Mathf.RoundToInt(GameSettings.EffectiveMaxSpeedKmh);
                if (max != lastMax)
                {
                    lastMax = max;
                    maxSpeedText.text = "MAX " + max + " KM/H";
                }
            }

            if (speedUnitText != null && speedUnitText.text != "KM/H")
                speedUnitText.text = "KM/H";
        }
    }
}
