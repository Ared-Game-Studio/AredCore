namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Synchronization lifecycle state of TimeManager.
    /// </summary>
    public enum ETimeSyncState
    {
        /// <summary>No successful network synchronization has completed yet.</summary>
        Unsynced = 0,

        /// <summary>A network synchronization request is currently in flight.</summary>
        Syncing = 1,

        /// <summary>UTC time is anchored to a verified network timestamp and advancing monotonically.</summary>
        Synced = 2,

        /// <summary>A previous anchor was invalidated (e.g. OS deep-sleep or device clock drift during background pause) and requires re-sync.</summary>
        Stale = 3,

        /// <summary>The most recent synchronization attempt failed across all configured endpoints.</summary>
        Failed = 4,
    }
}
