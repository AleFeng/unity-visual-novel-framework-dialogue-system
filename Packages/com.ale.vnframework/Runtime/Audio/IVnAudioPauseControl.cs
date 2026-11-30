namespace Ale.VnFramework
{
    /// <summary>
    /// <b>可选</b>的音频后端附加能力：按 Key 暂停与继续。与 <see cref="IVnAudioPlaybackInfo"/> 同一做法——
    /// 后端实现 <see cref="IVnAudioBackend"/> 之外<b>再</b>实现本接口即可，不实现不会报错，既有实现不必改一行。
    ///
    /// <para><b>谁需要它。</b><see cref="VnStoryManager.Pause"/> 暂停剧情演出时，用它停住本行正在播的语音，
    /// <see cref="VnStoryManager.Resume"/> 时接着放。背景音乐、环境音与音效不经这里（暂停时照放）。
    /// 后端没实现时语音照放，并在首次需要时告警一次，其余照常暂停。</para>
    /// </summary>
    public interface IVnAudioPauseControl
    {
        /// <summary>
        /// 暂停该 Key 正在播放的音频，停在当前位置。
        /// <para>对没在播、不存在的 Key 应当安静地忽略，不要报错。</para>
        /// </summary>
        void Pause(EVnAudioCategory category, string audioKey);

        /// <summary>
        /// 从暂停处继续该 Key 的音频。
        /// <para>没在暂停中的 Key 应当安静地忽略。</para>
        /// </summary>
        void Resume(EVnAudioCategory category, string audioKey);
    }
}
