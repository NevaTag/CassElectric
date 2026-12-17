using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CassPrototype
{
    // Drives the loading scene: title, 0-100% bar, rotating tips, then loads the game scene.
    public class LoadingScreen : MonoBehaviour
    {
        public Text titleText;
        public Text tipText;
        public Text percentText;
        public Image fillBar;

        public string title = "CASS'S PROTOTYPE";
        public string gameScene = "SampleScene";
        public float duration = 7f;
        public float holdAtFull = 0.35f;

        public string[] tips =
        {
            "TIP: PRESS E NEXT TO THE SCOOTER TO RIDE IT.",
            "TIP: HOLD SHIFT + W TO LIFT THE FRONT WHEEL - RELEASE W TO SETTLE IT BACK.",
            "TIP: S WHILE WHEELIEING DROPS THE FRONT WHEEL FAST. TOO MUCH THROTTLE LOOPS YOU OUT.",
            "TIP: 1 = ONE-HANDER, 2 = NO-HANDER, 3 = SWAP FEET. TRICKS CHARGE THE CASH MULTIPLIER.",
            "TIP: WHEELIES AND TRICKS FILL THE MULTIPLIER AND PAY XP. EVERY LEVEL NEEDS MORE XP.",
            "TIP: ESC OPENS THE MENU - CHANGE THEME AND TOP SPEED IN SETTINGS."
        };

        IEnumerator Start()
        {
            if (titleText != null) titleText.text = title.ToUpperInvariant();
            if (fillBar != null)
            {
                fillBar.type = Image.Type.Filled;
                fillBar.fillMethod = Image.FillMethod.Horizontal;
                fillBar.fillAmount = 0f;
            }
            if (percentText != null) percentText.text = "0%";

            float elapsed = 0f;
            int lastTip = -1;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float p = Mathf.Clamp01(elapsed / duration);
                float eased = Mathf.Clamp01(p * 0.65f + (p * p * (3f - 2f * p)) * 0.35f);

                if (fillBar != null) fillBar.fillAmount = eased;
                if (percentText != null) percentText.text = Mathf.RoundToInt(eased * 100f) + "%";

                if (tips != null && tips.Length > 0)
                {
                    int idx = Mathf.FloorToInt(elapsed / 1.15f) % tips.Length;
                    if (idx != lastTip)
                    {
                        lastTip = idx;
                        if (tipText != null) tipText.text = tips[idx];
                    }
                }
                yield return null;
            }

            if (fillBar != null) fillBar.fillAmount = 1f;
            if (percentText != null) percentText.text = "100%";

            // Hold 100% briefly so the finished bar is readable before the scene swap.
            if (holdAtFull > 0f)
            {
                float hold = 0f;
                while (hold < holdAtFull)
                {
                    hold += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            AsyncOperation op = SceneManager.LoadSceneAsync(gameScene);
            while (op != null && !op.isDone) yield return null;
        }
    }
}
