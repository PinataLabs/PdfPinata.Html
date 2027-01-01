namespace PdfPinata.Html.BrowserComparison;

/// <summary>Something the person who runs the comparison can put right. Its message is shown with no stack trace.</summary>
internal sealed class UsageException(string message) : Exception(message);
