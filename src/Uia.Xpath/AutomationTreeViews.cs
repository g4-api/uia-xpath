namespace Uia.Xpath
{
    /// <summary>
    /// Names the supported UI Automation tree views.
    /// </summary>
    public static class AutomationTreeViews
    {
        #region *** Constants    ***

        /// <summary>
        /// Uses native searches and raw parent navigation as in UiaDriverServer.
        /// </summary>
        public const string DriverDefault = nameof(DriverDefault);

        /// <summary>
        /// Includes every UIA node exposed by the provider.
        /// </summary>
        public const string Raw = nameof(Raw);

        /// <summary>
        /// Uses the UIA control walker.
        /// </summary>
        public const string Control = nameof(Control);

        /// <summary>
        /// Uses the UIA content walker.
        /// </summary>
        public const string Content = nameof(Content);

        #endregion
    }
}
