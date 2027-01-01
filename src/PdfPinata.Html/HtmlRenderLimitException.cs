namespace PdfPinata.Html;

/// <summary>
/// The HTML passed one of the limits of <see cref="HtmlRenderOptions"/>, so it was not rendered. The
/// document has the pages it had before.
/// </summary>
public sealed class HtmlRenderLimitException : InvalidOperationException
{
    internal HtmlRenderLimitException(string limit, string message)
        : base(message) => Limit = limit;

    /// <summary>The name of the option that sets the limit, such as <c>PageLimit</c>.</summary>
    public string Limit { get; }
}
