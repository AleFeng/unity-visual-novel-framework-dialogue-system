namespace Ale.VnFramework
{
    /// <summary>
    /// <b>可选</b>的音频后端附加能力：暂停与恢复宿主自己的场景音乐。与 <see cref="IVnAudioPauseControl"/> 同一做法——
    /// 后端实现 <see cref="IVnAudioBackend"/> 之外<b>再</b>实现本接口即可，不实现不会报错。
    ///
    /// <para><b>谁需要它。</b>剧情的背景音乐各走各的通道，场景音乐还在放的话两首会叠在一起。
    /// <see cref="VnStoryManager"/> 在剧情第一次放出背景音乐时调 <see cref="PauseHostMusic"/>，
    /// 收场停妥（或 <c>AbortVnStory</c>、管理器被销毁）时调 <see cref="ResumeHostMusic"/>；连播的段与段之间不恢复。
    /// 剧情没有配背景音乐时两个都不会调。环境音不算。</para>
    ///
    /// <para>让剧情与场景共用一条音乐通道的宿主不要实现它：那种做法里剧情的音乐本来就会顶掉场景的。</para>
    /// </summary>
    public interface IVnAudioHostMusic
    {
        /// <summary>暂停场景音乐，停在当前位置。没有在放时应当安静地忽略。</summary>
        void PauseHostMusic();

        /// <summary>从暂停处继续场景音乐。没在暂停中时应当安静地忽略。</summary>
        void ResumeHostMusic();
    }
}
