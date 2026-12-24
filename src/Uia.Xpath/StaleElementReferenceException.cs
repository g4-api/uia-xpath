namespace Uia.Xpath;

/// <summary>
/// Indicates that a previously located UI Automation control is no longer available.
/// </summary>
public sealed class StaleElementReferenceException : InvalidOperationException
{
    #region *** Constructors ***

    /// <summary>
    /// Reports the failure with a general message when no further detail is known.
    /// </summary>
    public StaleElementReferenceException() : this("The UI Automation element is no longer available.")
    {
    }

    /// <summary>
    /// Reports the failure without an underlying error.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    public StaleElementReferenceException(string message) : base(message)
    {
    }

    /// <summary>
    /// Reports the failure and keeps the original error for diagnosis.
    /// </summary>
    /// <param name="message">The reason the search failed.</param>
    /// <param name="innerException">The underlying failure.</param>
    public StaleElementReferenceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    #endregion
}
