namespace Uia.Xpath;

/// <summary>
/// Indicates an invalid XPath expression or a locator that selects non-element items.
/// </summary>
public sealed class InvalidSelectorException : FormatException
{
    #region *** Constructors ***

    /// <summary>
    /// Reports the failure with a general message when no further detail is known.
    /// </summary>
    public InvalidSelectorException() : this("The XPath locator is invalid.")
    {
    }

    /// <summary>
    /// Reports the failure without an underlying error.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    public InvalidSelectorException(string message) : base(message)
    {
    }

    /// <summary>
    /// Reports the failure and keeps the original error for diagnosis.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    /// <param name="innerException">The underlying failure, when available.</param>
    public InvalidSelectorException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
