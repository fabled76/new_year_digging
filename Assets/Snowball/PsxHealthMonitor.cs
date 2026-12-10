using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Snowball
{
    [DisallowMultipleComponent]
    internal sealed class PsxHealthMonitor : MonoBehaviour
    {
        private static readonly Color32 FineColor = new(70, 235, 119, 255);
        private static readonly Color32 CautionColor = new(255, 202, 76, 255);
        private static readonly Color32 DangerColor = new(255, 76, 64, 255);

        [SerializeField] private TMP_Text condition;
        [SerializeField] private TMP_Text count;
        [SerializeField] private Image[] traceTiles;
        [SerializeField] private Sprite fine;
        [SerializeField] private Sprite caution;
        [SerializeField] private Sprite danger;

        private float shift;
        private float cyclesPerSecond = .375f;

        internal void SetHealth(int current, int maximum)
        {
            int percent = current * 100 / maximum;
            if (percent <= 35)
                SetCondition(danger, current == 0 ? "DEAD" : "DANGER", DangerColor, current == 0 ? 0f : .875f);
            else if (percent <= 65)
                SetCondition(caution, "CAUTION", CautionColor, .5625f);
            else
                SetCondition(fine, "FINE", FineColor, .375f);

            count.SetText("{0}/{1}", current, maximum);
        }

        private void SetCondition(Sprite trace, string label, Color32 color, float speed)
        {
            condition.text = label;
            condition.color = color;
            cyclesPerSecond = speed;
            foreach (Image tile in traceTiles)
                tile.sprite = trace;
        }

        private void Update()
        {
            float width = traceTiles[0].rectTransform.rect.width;
            shift = Mathf.Repeat(shift + Time.unscaledDeltaTime * cyclesPerSecond, 1f);
            float scroll = Mathf.Floor(shift * width);
            for (int i = 0; i < traceTiles.Length; i++)
                traceTiles[i].rectTransform.anchoredPosition = new Vector2(i * width - scroll, 0f);
        }
    }
}
