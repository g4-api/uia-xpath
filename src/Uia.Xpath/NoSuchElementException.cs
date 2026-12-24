namespace Uia.Xpath;

/// <summary>
/// Indicates that a single-element lookup completed with no matching control.
/// </summary>
public sealed class NoSuchElementException : InvalidOperationException
{
    #region *** Constructors ***

    /// <summary>
    /// Reports the failure with a general message when no further detail is known.
    /// </summary>
    public NoSuchElementException() : this("The XPath did not match any UI Automation element.")
    {
    }

    /// <summary>
    /// Reports the failure without an underlying error.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    public NoSuchElementException(string message) : base(message)
    {
    }

    /// <summary>
    /// Reports the failure and keeps the original error for diagnosis.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    /// <param name="innerException">The underlying failure, when available.</param>
    public NoSuchElementException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
