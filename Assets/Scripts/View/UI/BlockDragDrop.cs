using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ZBD.Sim;

namespace ZBD.View.UI
{
    /// <summary>
    /// 블록(= 실제 UI 버튼)을 매크로 슬롯으로 끌어다 놓는 드래그 소스.
    /// 드래그 중 반투명 고스트가 포인터를 따라다닌다. 탭(클릭)은 버튼 동작 그대로다.
    /// </summary>
    public sealed class BlockDragSource : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public SimCommandType Block;

        /// <summary>고스트에 표시할 텍스트. 비우면 원본 버튼의 라벨을 그대로 쓴다.</summary>
        public string GhostLabel;

        /// <summary>현재 드래그 중인 블록 (드롭 슬롯이 읽음).</summary>
        public static SimCommandType? Dragging { get; private set; }

        RectTransform _ghost;
        Canvas _canvas;

        public void OnBeginDrag(PointerEventData eventData)
        {
            Dragging = Block;
            _canvas = GetComponentInParent<Canvas>();

            // 원본 버튼을 복제한 반투명 고스트
            var source = GetComponent<Image>();
            var go = new GameObject("DragGhost", typeof(RectTransform), typeof(Image));
            _ghost = (RectTransform)go.transform;
            _ghost.SetParent(_canvas.transform, false);
            _ghost.sizeDelta = ((RectTransform)transform).rect.size;

            var img = go.GetComponent<Image>();
            img.color = new Color(source.color.r, source.color.g, source.color.b, 0.55f);
            img.raycastTarget = false; // 드롭 레이캐스트를 가리지 않도록

            var label = GetComponentInChildren<Text>();
            string ghostText = !string.IsNullOrEmpty(GhostLabel) ? GhostLabel
                : label != null ? label.text : null;
            if (ghostText != null)
            {
                var ghostLabel = UiFactory.Label(_ghost, "Label", ghostText,
                    label != null ? label.fontSize : 30,
                    TextAnchor.MiddleCenter, label != null ? label.color : UiFactory.TextMain,
                    Vector2.zero, Vector2.one);
                ghostLabel.raycastTarget = false;
            }

            MoveGhost(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            MoveGhost(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            Dragging = null;
            if (_ghost != null) Destroy(_ghost.gameObject);
        }

        void MoveGhost(PointerEventData eventData)
        {
            if (_ghost == null) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)_canvas.transform, eventData.position,
                _canvas.worldCamera, out Vector2 local);
            _ghost.anchoredPosition = local;
        }
    }

    /// <summary>매크로 슬롯 — 블록을 받아들이는 드롭 대상.</summary>
    public sealed class BlockDropSlot : MonoBehaviour, IDropHandler
    {
        public int Index;
        public Action<int, SimCommandType> OnDropBlock;

        public void OnDrop(PointerEventData eventData)
        {
            if (BlockDragSource.Dragging is SimCommandType block)
            {
                OnDropBlock?.Invoke(Index, block);
            }
        }
    }
}
