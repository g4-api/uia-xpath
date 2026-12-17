namespace Uia.Xpath
{
    /// <summary>
    /// Names the supported locator modes.
    /// </summary>
    public static class XPathModes
    {
        #region *** Constants    ***

        /// <summary>
        /// Preserves driver aliases and relative locator scope.
        /// </summary>
        public const string Compatibility = nameof(Compatibility);

        /// <summary>
        /// Uses standard XPath scope and case-sensitive names.
        /// </summary>
        public const string Strict = nameof(Strict);

        #endregion
    }
}
