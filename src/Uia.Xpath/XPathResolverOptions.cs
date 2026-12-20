namespace Uia.Xpath
{
    /// <summary>
    /// Configures execution and resource limits for one resolver instance.
    /// </summary>
    public sealed class XPathResolverOptions
    {
        #region *** Properties   ***

        /// <summary>
        /// Controls legacy syntax independently of tree filtering.
        /// </summary>
        public string Mode { get; init; } = XPathModes.Compatibility;

        /// <summary>
        /// Selects the default navigation policy.
        /// </summary>
        public string TreeView { get; init; } = AutomationTreeViews.DriverDefault;

        /// <summary>
        /// Allows native candidate selection for proven expression shapes.
        /// </summary>
        public bool EnableOptimization { get; init; } = true;

        /// <summary>
        /// Enables collection of detailed timings and counters.
        /// </summary>
        public bool EnableDiagnostics { get; init; } = false;

        /// <summary>
        /// Sets a positive cooperative deadline. Blocking provider calls finish before the next check.
        /// </summary>
        public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Limits managed visits to a positive number of nodes. Native scans can examine more nodes internally.
        /// </summary>
        public int MaximumNodes { get; init; } = 50000;

        /// <summary>
        /// Sets the deepest permitted level from 1 to 1024. The projection root starts at zero.
        /// </summary>
        public int MaximumDepth { get; init; } = 256;

        /// <summary>
        /// Limits UTF-16 characters per text range or combined range collection. Oversize results fail the query.
        /// </summary>
        public int MaximumTextLength { get; init; } = 1_048_576;

        /// <summary>
        /// Bounds the number of entries in a pattern collection before conversion to JSON.
        /// </summary>
        public int MaximumPatternItems { get; init; } = 4096;

        /// <summary>
        /// Limits compiled plans per resolver. Zero disables reuse. Live results are never cached.
        /// </summary>
        public int CacheCapacity { get; init; } = 128;

        #endregion
    }
}
