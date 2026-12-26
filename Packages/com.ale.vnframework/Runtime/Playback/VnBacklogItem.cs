using PixelCrushers;
using UnityEngine;
using UnityEngine.UI;

namespace Ale.VnFramework
{
    /// <summary>对话历史面板里的一条。挂在条目模板上，由 <see cref="VnBacklogPanel"/> 复制并填内容。</summary>
    public class VnBacklogItem : MonoBehaviour
    {
        [Tooltip("说话人。可空。没有说话人的台词（旁白）会把它藏起来。")]
        [SerializeField] private UITextField speakerText = new UITextField();
        [Tooltip("台词。")]
        [SerializeField] private UITextField bodyText = new UITextField();
        [Tooltip("玩家在选项里选中的那句才显示的物体。可空。")]
        [SerializeField] private GameObject choiceMark;
        [Tooltip("重听语音的按钮。可空。没有语音的台词会把它藏起来。")]
        [SerializeField] private Button voiceButton;
        [Tooltip("用键盘、手柄移到这一条时才显示的物体。可空。")]
        [SerializeField] private GameObject cursorMark;

        private VnBacklogPanel _panel;
        private VnBacklogEntry _entry;

        private void Awake()
        {
            if (voiceButton) voiceButton.onClick.AddListener(() => _panel.PlayVoices(_entry));
        }

        internal VnBacklogEntry Entry => _entry;

        internal void SetCursor(bool isHere)
        {
            if (cursorMark) cursorMark.SetActive(isHere);
        }

        /// <summary>填入一句的内容。</summary>
        public void Bind(VnBacklogPanel panel, VnBacklogEntry entry)
        {
            _panel = panel;
            _entry = entry;
            speakerText.text = entry.Speaker;
            speakerText.SetActive(!string.IsNullOrEmpty(entry.Speaker));
            bodyText.text = entry.Text;
            SetCursor(false);
            if (choiceMark) choiceMark.SetActive(entry.IsChoice);
            if (voiceButton) voiceButton.gameObject.SetActive(entry.Voices.Count > 0);
        }
    }
}
