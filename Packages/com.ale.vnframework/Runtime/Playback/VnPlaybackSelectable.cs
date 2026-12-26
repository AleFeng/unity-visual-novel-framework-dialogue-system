using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ale.VnFramework
{
    /// <summary>
    /// 让播放按钮能用键盘、手柄选中。与 <see cref="VnPlaybackButton"/> 挂在同一个物体上，走向在 Navigation 里配。
    ///
    /// <para>与普通 <see cref="Selectable"/> 的两点不同：</para>
    /// <list type="bullet">
    ///   <item>鼠标点击不会选中它，只用鼠标时看起来和没挂一样。</item>
    ///   <item>选中之后焦点一直留着，直到玩家自己移开。Dialogue System 每 0.2 秒、以及每句台词显示时都会把焦点抢回继续按钮，
    ///         不留住的话还没按下确认，焦点就跑了。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public class VnPlaybackSelectable : Selectable
    {
        private bool _isHolding;
        private bool _wasMenuOpen;

#if UNITY_EDITOR
        protected override void Reset()
        {
            base.Reset();
            targetGraphic = GetComponent<Graphic>();
            var block = ColorBlock.defaultColorBlock;
            block.highlightedColor = block.pressedColor = block.disabledColor = Color.white;
            block.selectedColor = new Color(1f, 0.8f, 0.25f);
            colors = block;
        }
#endif

        /// <summary>鼠标点击不抢焦点，也没有按下的变色。</summary>
        public override void OnPointerDown(PointerEventData eventData) { }

        /// <inheritdoc/>
        public override void OnMove(AxisEventData eventData)
        {
            _isHolding = false;   // 玩家自己移开
            base.OnMove(eventData);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _isHolding = false;
        }

        private void LateUpdate()
        {
            var eventSystem = EventSystem.current;
            var manager = VnStoryManager.Instance;
            if (!eventSystem || !manager) return;

            bool isMenuOpen = manager.Playback && manager.Playback.IsResponseMenuOpen;
            bool isMenuJustOpened = isMenuOpen && !_wasMenuOpen;
            _wasMenuOpen = isMenuOpen;

            var selected = eventSystem.currentSelectedGameObject;
            if (selected == gameObject && !isMenuJustOpened)
            {
                _isHolding = true;
                return;
            }
            if (!_isHolding) return;

            // 选项刚弹出来（该去选了）、鼠标点了别处、历史面板或宿主的菜单打开了：让出去
            if (isMenuJustOpened || !selected || manager.IsPaused || !VnUiFocus.TryKeep(gameObject)) _isHolding = false;
        }
    }
}
