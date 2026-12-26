using System;
using System.Collections.Generic;

namespace Ale.VnFramework
{
    /// <summary>对话历史里一句台词配的一条语音。重听时按这些值原样再放一次。</summary>
    public readonly struct FVnBacklogVoice
    {
        /// <summary>音频 Key。</summary>
        public readonly string Key;
        /// <summary>音量。</summary>
        public readonly float Volume;
        /// <summary>音调。</summary>
        public readonly float Pitch;
        /// <summary>剧本给它配的延迟（秒）。没配时为 0。</summary>
        public readonly float Delay;

        public FVnBacklogVoice(string key, float volume, float pitch, float delay = 0f)
        {
            Key = key;
            Volume = volume;
            Pitch = pitch;
            Delay = Math.Max(0f, delay);
        }
    }

    /// <summary>
    /// 对话历史里的一句。存的是<b>显示时</b>的文本：已按当时的语言取好、变量已代入，
    /// 保留颜色与表情等富文本，去掉了只给打字机用的停顿符号。
    /// 中途换语言时旧条目不会跟着变，需要重新取文本的宿主可按 ID 自行查剧情库。
    /// </summary>
    public sealed class VnBacklogEntry
    {
        /// <summary>所属会话 ID。</summary>
        public readonly int ConversationId;
        /// <summary>对话节点 ID。</summary>
        public readonly int EntryId;
        /// <summary>说话人的显示名。旁白可能为空。</summary>
        public readonly string Speaker;
        /// <summary>台词。</summary>
        public readonly string Text;
        /// <summary>是否为玩家在选项菜单里选中的那一句。</summary>
        public readonly bool IsChoice;
        /// <summary>这一句配的语音。没有时为空列表，不会是 null。</summary>
        public readonly IReadOnlyList<FVnBacklogVoice> Voices;

        public VnBacklogEntry(int conversationId, int entryId, string speaker, string text, bool isChoice,
            IReadOnlyList<FVnBacklogVoice> voices)
        {
            ConversationId = conversationId;
            EntryId = entryId;
            Speaker = speaker;
            Text = text;
            IsChoice = isChoice;
            Voices = voices ?? Array.Empty<FVnBacklogVoice>();
        }
    }

    /// <summary>
    /// 对话历史（Backlog）：玩家看过的台词，从旧到新。由 <see cref="VnStoryManager"/> 逐句记录，
    /// 经 <see cref="VnStoryManager.Backlog"/> 取得；显示交给宿主界面。
    ///
    /// <para>连播与前后几段剧情之间保留；读档、开新游戏（<c>LoadSaveData</c> / <c>ResetAll</c>）
    /// 与 <c>AbortVnStory</c> 时清空。<b>不写进存档</b>。</para>
    /// </summary>
    public sealed class VnBacklog
    {
        private readonly List<VnBacklogEntry> _entries = new List<VnBacklogEntry>();
        private int _capacity;

        public VnBacklog(int capacity) => _capacity = Math.Max(1, capacity);

        /// <summary>全部条目，从旧到新。</summary>
        public IReadOnlyList<VnBacklogEntry> Entries => _entries;

        /// <summary>最多保留多少句，满了丢最旧的。改小时当场裁掉多出来的。</summary>
        public int Capacity
        {
            get => _capacity;
            set
            {
                _capacity = Math.Max(1, value);
                Trim();
            }
        }

        /// <summary>追加一句。</summary>
        public void Add(VnBacklogEntry entry)
        {
            if (entry == null) return;
            _entries.Add(entry);
            Trim();
        }

        /// <summary>清空。</summary>
        public void Clear() => _entries.Clear();

        private void Trim()
        {
            if (_entries.Count > _capacity) _entries.RemoveRange(0, _entries.Count - _capacity);
        }
    }
}
