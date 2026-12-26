using static Ale.Toolkit.Editor.ToolkitEditorL10n;

namespace Ale.VnFramework.Editor
{
    /// <summary>
    /// 条件函数登记资产生成器的英 / 日译表。
    ///
    /// <para>生成器在独立程序集 <c>Ale.VnFramework.Condition.Editor</c> 里，译表统一放在本程序集，理由同
    /// <c>Table.Sample</c>。跳过原因的原文在运行时的 <c>VnConditionNaming.TryPlan</c> 里，改那边要同步这里。</para>
    ///
    /// <para>函数在条件向导里的菜单路径（「Ale 条件/…」）<b>不翻译</b>：它写在登记资产里，
    /// 翻了会让资产随每个人的编辑器语言变化，在版本库里来回改。</para>
    /// </summary>
    internal static partial class VnFrameworkEditorL10NTables
    {
        static partial void RegisterCondition()
        {
            // ── 对话框 ────────────────────────────────────────────────────────
            Add("生成条件函数登记资产", "Generate Condition Function Asset", "条件関数登録アセットの生成");
            Add("将创建：\n{0}\n\n" +
                "Dialogue System 的条件向导只认工程内的 CustomLuaFunctionInfo 资产（它不读 Lua 环境），" +
                "有了这份资产，Toolkit 的判定器才会出现在节点的 Conditions ▸ Custom 下拉里。\n\n" +
                "创建之后，判定器增减时本资产会在脚本重编译后自动同步，无需再手动点。",
                "This will create:\n{0}\n\n" +
                "Dialogue System's condition wizard only looks at CustomLuaFunctionInfo assets in the project (it does not " +
                "read the Lua environment). With this asset, Toolkit evaluators appear in a node's Conditions ▸ Custom dropdown.\n\n" +
                "Once created, the asset is kept in sync automatically after each script recompile; there is no need to run this again.",
                "次のアセットを作成します：\n{0}\n\n" +
                "Dialogue System の条件ウィザードはプロジェクト内の CustomLuaFunctionInfo アセットだけを参照します（Lua 環境は読みません）。" +
                "このアセットがあると、Toolkit の判定器がノードの Conditions ▸ Custom ドロップダウンに表示されます。\n\n" +
                "作成後は、判定器の増減がスクリプトの再コンパイル後に自動で同期されるため、再度実行する必要はありません。");
            Add("创建", "Create", "作成");
            Add("自动同步条件函数登记资产失败，详见下一条异常日志。",
                "Failed to sync the condition function asset automatically. See the next exception log for details.",
                "条件関数登録アセットの自動同期に失敗しました。詳細は次の例外ログを参照してください。");

            // ── 报告 ──────────────────────────────────────────────────────────
            Add("已创建：登记了 {0} 个判定器 → {1}", "Created: {0} evaluator(s) registered → {1}", "作成しました：判定器 {0} 件を登録 → {1}");
            Add("无变化：登记了 {0} 个判定器 → {1}", "No changes: {0} evaluator(s) registered → {1}", "変更なし：判定器 {0} 件を登録 → {1}");
            Add("已更新：登记了 {0} 个判定器 → {1}", "Updated: {0} evaluator(s) registered → {1}", "更新しました：判定器 {0} 件を登録 → {1}");
            Add("跳过 {0} 个：", "Skipped {0}:", "{0} 件をスキップ：");
            Add("在节点的 Conditions 里点「...」打开向导 → 选 Custom → {0} 分组。",
                "In a node's Conditions, click \"...\" to open the wizard → choose Custom → the {0} group.",
                "ノードの Conditions で「...」をクリックしてウィザードを開く → Custom を選択 → {0} グループ。");
            Add("⚠️ 向导只在打开时扫一次资产，已经开着的话要关掉重开才看得到变化。",
                "⚠️ The wizard scans assets only when it opens. If it is already open, close and reopen it to see the changes.",
                "⚠️ ウィザードは開いた時に一度だけアセットを走査します。すでに開いている場合は、開き直すと変更が反映されます。");

            // ── 跳过原因 ──────────────────────────────────────────────────────
            Add("「{0}」{1}", "\"{0}\": {1}", "「{0}」：{1}");
            Add("「{0}」按 {1} 的排除前缀不登记", "\"{0}\" is excluded by a prefix in {1}", "「{0}」は {1} の除外プレフィックスにより登録しません");
            Add("「{0}」与「{1}」映射出同一个函数名 {2}", "\"{0}\" and \"{1}\" map to the same function name {2}", "「{0}」と「{1}」は同じ関数名 {2} になります");
            Add("判定器或其 Key 为空", "The evaluator or its key is empty", "判定器またはその Key が空です");
            Add("无法由 Key 生成合法的 Lua 函数名", "No valid Lua function name can be derived from the key", "Key から有効な Lua 関数名を生成できません");
            Add("有 {0} 个参数，超过上限 {1}", "Has {0} parameters, exceeding the limit of {1}", "パラメーターが {0} 個あり、上限の {1} を超えています");
        }
    }
}
