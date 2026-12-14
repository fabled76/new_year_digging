using UnityEngine;
using UnityEngine.EventSystems;

namespace Snowball
{
    // Plays a quiet menu note when the pointer moves onto a control.
    // Only handles PointerEnter, so scrolling and dragging still reach the scroll view and sliders.
    internal sealed class UiHoverNote : MonoBehaviour, IPointerEnterHandler
    {
        public void OnPointerEnter(PointerEventData eventData) => GameAudio.PlayUi(true);
    }
}
