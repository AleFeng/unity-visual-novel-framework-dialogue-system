using PixelCrushers;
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

        /// <summary>
        /// 键盘、手柄现在能不能操作 <paramref name="target"/>。对话界面里的东西与鼠标一致：界面收起、暂停或黑幕转场时按不到；
        /// 放在宿主自己界面里的不限制。
        /// </summary>
        public static bool CanOperate(Transform target)
        {
            var manager = VnStoryManager.Instance;
            var canvas = manager ? manager.UiCanvas : null;
            if (!canvas || !target.IsChildOf(canvas.transform)) return true;
            return manager.IsStoryUiReady && !manager.IsPaused;
        }

        /// <summary>
        /// 焦点是不是被 Dialogue System 自己抢走的：它只在键盘、手柄模式下抢，抢给继续按钮（换句时继续按钮关掉，焦点就空了）。
        /// 其余的（选项、输入框、宿主的界面、鼠标点击）都是该让出去的。
        /// </summary>
        public static bool IsTakenByDialogueSystem(GameObject selected)
        {
            if (!InputDeviceManager.autoFocus) return false;
            var manager = VnStoryManager.Instance;
            return !selected || (manager && manager.IsContinueButton(selected));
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
