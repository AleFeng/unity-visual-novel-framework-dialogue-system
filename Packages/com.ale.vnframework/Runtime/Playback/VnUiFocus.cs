using UnityEngine;
using UnityEngine.EventSystems;

namespace Ale.VnFramework
{
    /// <summary>键盘与手柄的焦点：留住、记下与还原。</summary>
    internal static class VnUiFocus
    {
        /// <summary>
        /// 让 <paramref name="target"/> 继续占着焦点。焦点丢了、或被对话界面自己抢走时拿回来；
        /// 被别的界面（宿主的菜单等）拿走时不动，返回 <c>false</c>。
        /// </summary>
        public static bool TryKeep(GameObject target)
        {
            var eventSystem = EventSystem.current;
            if (!eventSystem) return false;
            var selected = eventSystem.currentSelectedGameObject;
            if (selected == target) return true;

            if (selected && !selected.transform.IsChildOf(target.transform))
            {
                var manager = VnStoryManager.Instance;
                var canvas = manager ? manager.UiCanvas : null;
                if (!canvas || !selected.transform.IsChildOf(canvas.transform)) return false;
            }
            if (!eventSystem.alreadySelecting) eventSystem.SetSelectedGameObject(target);
            return true;
        }

        /// <summary>把焦点交给 <paramref name="target"/>，返回原来占着焦点的物体。</summary>
        public static GameObject Take(GameObject target)
        {
            var eventSystem = EventSystem.current;
            if (!eventSystem) return null;
            var previous = eventSystem.currentSelectedGameObject;
            if (!eventSystem.alreadySelecting) eventSystem.SetSelectedGameObject(target);
            return previous;
        }

        /// <summary><paramref name="target"/> 还占着焦点的话，还给 <paramref name="previous"/>。</summary>
        public static void GiveBack(GameObject target, GameObject previous)
        {
            var eventSystem = EventSystem.current;
            if (!eventSystem || eventSystem.alreadySelecting || eventSystem.currentSelectedGameObject != target) return;
            eventSystem.SetSelectedGameObject(previous && previous.activeInHierarchy ? previous : null);
        }
    }
}
