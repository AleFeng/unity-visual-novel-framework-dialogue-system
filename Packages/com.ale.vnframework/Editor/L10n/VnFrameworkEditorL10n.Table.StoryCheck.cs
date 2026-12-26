using static Ale.Toolkit.Editor.ToolkitEditorL10n;

namespace Ale.VnFramework.Editor
{
    /// <summary>剧本检查窗口与检查结果的英 / 日译表。Key 必须与调用处的字符串逐字一致。</summary>
    internal static partial class VnFrameworkEditorL10NTables
    {
        static partial void RegisterStoryCheck()
        {
            Add("剧本检查",
                "Check Story",
                "シナリオチェック");
            Add("不用播放，就能查出写错的字段名、找不到的资源、认不出的参数、不存在的动画状态与音频 Key，以及断开的链接。只读，不改剧本。",
                "Finds misspelled fields, missing assets, unreadable values, unknown animation states and audio keys, and broken links without playing. Read-only.",
                "再生せずに、フィールド名の誤り、見つからないアセット、読めない値、存在しないアニメーション状態や音声 Key、切れたリンクを検出します。読み取り専用です。");
            Add("管理器",
                "Manager",
                "マネージャー");
            Add("剧情库",
                "Dialogue Database",
                "ダイアログデータベース");
            Add("忽略的字段",
                "Ignored Fields",
                "無視するフィールド");
            Add("自己加的字段名恰好与框架的很像时，写在这里就不再报。多个用逗号分开。",
                "Custom field names that merely resemble built-in ones. Separate with commas.",
                "独自フィールド名が標準のものと似ている場合に記入すると報告されません。カンマ区切り。");
            Add("检查",
                "Check",
                "チェック");
            Add("复制全部",
                "Copy All",
                "すべてコピー");
            Add("✓ 没有发现问题",
                "✓ No issues found",
                "✓ 問題は見つかりませんでした");
            Add("{0} 个问题，点一条跳到对应节点",
                "{0} issue(s). Click one to open its node",
                "{0} 件の問題。クリックで該当ノードを開きます");
            Add("只列出前 {0} 个，其余用「复制全部」查看",
                "Showing the first {0} only. Use \"Copy All\" for the rest",
                "先頭 {0} 件のみ表示。残りは「すべてコピー」で確認");
            Add("链接指向不存在的节点（会话 {0}，节点 {1}）",
                "Link points to a missing node (conversation {0}, entry {1})",
                "存在しないノードへのリンクです（会話 {0}、ノード {1}）");
            Add("没有任何链接指向这个节点，永远播不到",
                "Nothing links to this node, so it never plays",
                "どこからもリンクされていないため再生されません");
            Add("缺少音频 Key，这一条不会播放",
                "Missing audio key; nothing will play",
                "音声 Key がないため再生されません");
            Add("音频库里没有「{0}」",
                "\"{0}\" is not in any audio library",
                "「{0}」は音声ライブラリにありません");
            Add("管理器上没有这个字段标题，不会生效。是不是要写「{0}」？",
                "The manager has no such field title, so it is ignored. Did you mean \"{0}\"?",
                "マネージャーにないフィールド名のため無視されます。「{0}」の誤りでは？");
            Add("没有写资源名称",
                "Asset name is empty",
                "アセット名がありません");
            Add("找不到资源「{0}」",
                "Asset not found: \"{0}\"",
                "アセットが見つかりません：「{0}」");
            Add("最多写 {0} 段，写了 {1} 段，多出来的不生效",
                "At most {0} part(s) allowed, found {1}; the rest is ignored",
                "最大 {0} 項目ですが {1} 項目あります。余分は無視されます");
            Add("第 {0} 段「{1}」不是数字",
                "Part {0} \"{1}\" is not a number",
                "{0} 番目の「{1}」は数値ではありません");
            Add("预制体上没有动画状态「{0}」，有的是：{1}",
                "The prefab has no animation state \"{0}\". Available: {1}",
                "プレハブにアニメーション状態「{0}」がありません。使用可能：{1}");
            Add("变量「{0}」在脚本里要写成「{1}」，否则取不到",
                "In scripts, variable \"{0}\" must be written as \"{1}\"",
                "スクリプト内では変数「{0}」を「{1}」と書く必要があります");
            Add("用了剧情库里没有声明的变量「{0}」",
                "Uses variable \"{0}\", which the database does not declare",
                "データベースで宣言されていない変数「{0}」を使用しています");
        }
    }
}
