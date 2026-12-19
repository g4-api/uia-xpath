namespace Uia.Xpath
{
    /// <summary>
    /// Indicates that a previously located UI Automation control is no longer available.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    /// <param name="innerException">The underlying failure.</param>
    public sealed class StaleElementReferenceException(string message, Exception innerException)
        : InvalidOperationException(message, innerException)
    {
    }
}
