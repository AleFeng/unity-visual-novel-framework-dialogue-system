namespace Ale.VnFramework
{
    /// <summary>一场剧情演出是怎么结束的。</summary>
    public enum EVnStoryEndReason
    {
        /// <summary>还没有结束过。</summary>
        None = 0,
        /// <summary>自然播完。</summary>
        Finished = 1,
        /// <summary>流到了会话围栏外面，被拦停。</summary>
        Fenced = 2,
        /// <summary>播到一半被停掉（<see cref="VnStoryManager.StopVnStory"/> 等）。</summary>
        Stopped = 3,
        /// <summary>被作废（<see cref="VnStoryManager.AbortVnStory"/>）。</summary>
        Aborted = 4,
    }
}
