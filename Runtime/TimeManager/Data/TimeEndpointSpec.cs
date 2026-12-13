namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Describes a single endpoint in the TimeManager fallback chain.
    /// </summary>
    public readonly struct TimeEndpointSpec
    {
        public string Label { get; }
        public string Url { get; }
        public ETimeSource Source { get; }
        public bool IsTraceEndpoint { get; }
        public bool IsPrimaryWorker { get; }

        public TimeEndpointSpec(
            string label,
            string url,
            ETimeSource source,
            bool isTraceEndpoint,
            bool isPrimaryWorker)
        {
            Label = label ?? string.Empty;
            Url = url ?? string.Empty;
            Source = source;
            IsTraceEndpoint = isTraceEndpoint;
            IsPrimaryWorker = isPrimaryWorker;
        }
    }
}
