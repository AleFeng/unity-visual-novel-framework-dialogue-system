using System.Collections.Generic;
using System.Linq;
using PixelCrushers.DialogueSystem;

namespace Ale.VnFramework
{
    /// <summary>
    /// 剧情回放开始前的快照：已读记录、剧情库里全部变量与对话历史。回放结束时由 <see cref="Restore"/> 写回，回放便不留痕迹。
    /// 剧本脚本改到这些以外的东西（任务状态、宿主自己的 Lua 函数）还原不了。
    /// </summary>
    internal sealed class VnStoryReplay
    {
        private readonly VnStoryManager _manager;
        private readonly Dictionary<string, object> _variables = new Dictionary<string, object>();
        private readonly VnBacklogEntry[] _backlog;

        /// <summary>回放前的已读记录。回放途中取存档用它。</summary>
        public readonly string ReadHistory;
        /// <summary>回放前随存档的变量，没有配置时为 null。回放途中取存档用它。</summary>
        public readonly List<VnStoryChoiceData> SavedVariables;

        public VnStoryReplay(VnStoryManager manager, List<VnStoryChoiceData> savedVariables)
        {
            _manager = manager;
            SavedVariables = savedVariables;
            ReadHistory = manager.ReadHistory.Encode();
            _backlog = manager.Backlog.Entries.ToArray();

            foreach (var variable in DialogueManager.masterDatabase.variables)
            {
                if (variable == null || string.IsNullOrEmpty(variable.Name)) continue;
                var value = DialogueLua.GetVariable(variable.Name);
                if (value.isNumber) _variables[variable.Name] = VnStoryManager.ReadNumber(value);
                else if (value.isBool) _variables[variable.Name] = value.asBool;
                else if (value.isString) _variables[variable.Name] = value.asString;
            }
        }

        public void Restore()
        {
            foreach (var pair in _variables) DialogueLua.SetVariable(pair.Key, pair.Value);
            _manager.ReadHistory.Load(ReadHistory, out _);
            _manager.Backlog.Clear();
            foreach (var entry in _backlog) _manager.Backlog.Add(entry);
        }
    }
}
