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
    ///   <item>选中之后焦点一直留着，直到玩家自己移开、弹出选项或界面收起。Dialogue System 每 0.2 秒、以及每句台词显示时都会把焦点抢回继续按钮，
    ///         不留住的话还没按下确认，焦点就跑了。</item>
    /// </list>
    /// </summary>
    // 早于 EventSystem（-1000）：Dialogue System 在帧末把焦点抢走，要赶在按键派发之前拿回来，否则“确认”落在继续按钮上
    [DefaultExecutionOrder(-1100)]
    [DisallowMultipleComponent]
    public class VnPlaybackSelectable : Selectable
    {
        private bool _isHolding;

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

        private void Update() => HoldFocus();
        private void LateUpdate() => HoldFocus();   // 本帧 Update 里又被抢走的，赶在渲染之前拿回来，免得闪一下

        private void HoldFocus()
        {
            var eventSystem = EventSystem.current;
            if (!eventSystem || eventSystem.alreadySelecting) return;

            bool canOperate = VnUiFocus.CanOperate(transform);
            var selected = eventSystem.currentSelectedGameObject;
            if (selected == gameObject)
            {
                _isHolding = canOperate;
                // 界面收起或剧情暂停了还占着焦点的话，“确认”会在看不见的地方触发
                if (!canOperate) eventSystem.SetSelectedGameObject(null);
                return;
            }
            if (!_isHolding) return;

            _isHolding = canOperate && VnUiFocus.IsTakenByDialogueSystem(selected);
            if (_isHolding) eventSystem.SetSelectedGameObject(gameObject);
        }
    }
}
