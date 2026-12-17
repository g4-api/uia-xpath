namespace Uia.Xpath
{
    /// <summary>
    /// Reports work observed by the resolver without storing the element tree.
    /// </summary>
    public sealed class XPathDiagnostics
    {
        #region *** Properties   ***

        /// <summary>
        /// Identifies the execution path actually used.
        /// </summary>
        public string Strategy { get; internal set; } = "Full";

        /// <summary>
        /// Explains the planning decision.
        /// </summary>
        public string Reason { get; internal set; } = string.Empty;

        /// <summary>
        /// Counts projected nodes or native candidates returned to managed code. Provider internals are opaque.
        /// </summary>
        public long VisitedNodes { get; internal set; } = 0;

        /// <summary>
        /// Counts requested properties, including cached values. Text pattern probes are separate.
        /// </summary>
        public long PropertyReads { get; internal set; } = 0;

        /// <summary>
        /// Indicates reuse of a compiled plan.
        /// </summary>
        public bool CacheHit { get; internal set; } = false;

        /// <summary>
        /// Includes plan lookup, cache synchronization and compilation on a cache miss.
        /// </summary>
        public TimeSpan Compilation { get; internal set; } = TimeSpan.Zero;

        /// <summary>
        /// Measures native condition construction and candidate discovery before managed filtering.
        /// </summary>
        public TimeSpan NativeSearch { get; internal set; } = TimeSpan.Zero;

        /// <summary>
        /// Measures provider reads and XML construction, accumulated across hybrid candidates.
        /// </summary>
        public TimeSpan Projection { get; internal set; } = TimeSpan.Zero;

        /// <summary>
        /// Measures XPath evaluation against projected data. Pure native searches leave this at zero.
        /// </summary>
        public TimeSpan Evaluation { get; internal set; } = TimeSpan.Zero;

        /// <summary>
        /// Measures the whole resolver invocation, including setup and failed or cancelled attempts.
        /// </summary>
        public TimeSpan Total { get; internal set; } = TimeSpan.Zero;

        #endregion
    }
}
