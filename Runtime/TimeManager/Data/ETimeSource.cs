namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Identifies which network source produced the verified UTC timestamp.
    /// </summary>
    public enum ETimeSource
    {
        None = 0,
        PrimaryWorker = 1,
        CloudflareTrace = 2,
        CloudflareSecondaryTrace = 3,
        HttpDateHeader = 4,
    }
}
