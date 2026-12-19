namespace Uia.Xpath
{
    /// <summary>
    /// Indicates an invalid XPath expression or a locator that selects non-element items.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    /// <param name="innerException">The underlying failure, when available.</param>
    public sealed class InvalidSelectorException(string message, Exception? innerException)
        : FormatException(message, innerException)
    {
    }
}
