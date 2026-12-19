namespace Uia.Xpath
{
    /// <summary>
    /// Indicates that a single-element lookup completed with no matching control.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    public sealed class NoSuchElementException(string message)
        : InvalidOperationException(message)
    {
    }
}
