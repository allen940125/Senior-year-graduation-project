using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.UI
{
    public class SettingsButtonHoverVisual : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        [SerializeField] private GameObject cursorObject;
        [SerializeField] private Image targetImage;
        [SerializeField] private Sprite normalSprite;
        [SerializeField] private Sprite selectedSprite;

        private bool _isHovered;
        private bool _isSelected;

        private void Awake()
        {
            if (targetImage == null)
            {
                targetImage = GetComponent<Image>();
            }
        }

        private void OnEnable()
        {
            _isHovered = false;
            _isSelected = false;
            RefreshVisual();
        }

        private void OnDisable()
        {
            _isHovered = false;
            _isSelected = false;
            RefreshVisual();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _isHovered = true;
            RefreshVisual();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isHovered = false;
            RefreshVisual();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _isSelected = true;
            RefreshVisual();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _isSelected = false;
            RefreshVisual();
        }

        private void RefreshVisual()
        {
            bool active = _isHovered || _isSelected;

            if (cursorObject != null)
            {
                cursorObject.SetActive(active);
            }

            if (targetImage != null)
            {
                Sprite desired = active ? selectedSprite : normalSprite;
                if (desired != null)
                {
                    targetImage.sprite = desired;
                }
            }
        }
    }
}
