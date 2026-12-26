using System.Collections.Generic;
using Ale.VnFramework.Editor.StoryCheck;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

namespace Ale.VnFramework.Editor.AddressableSupport
{
    /// <summary>让剧本检查按地址找得到可寻址资源，含文件夹条目里的每一个。</summary>
    [InitializeOnLoad]
    internal static class VnStoryCheckAddressables
    {
        static VnStoryCheckAddressables()
        {
            // 宿主先换成了自己的就不覆盖
            if (VnStoryChecker.CollectAddresses == null) VnStoryChecker.CollectAddresses = Collect;
        }

        private static Dictionary<string, string> Collect()
        {
            var result = new Dictionary<string, string>();
            if (!AddressableAssetSettingsDefaultObject.SettingsExists) return result;
            var entries = new List<AddressableAssetEntry>();
            AddressableAssetSettingsDefaultObject.Settings.GetAllAssets(entries, false);
            foreach (var entry in entries) result[entry.address] = entry.AssetPath;
            return result;
        }
    }
}
