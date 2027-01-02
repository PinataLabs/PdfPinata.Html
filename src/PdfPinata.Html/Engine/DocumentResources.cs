using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using PeachBrackets;
using PeachDrawing.Core;

namespace PdfPinata.Html.Engine;

/// <summary>What the HTML may load, as the options of a renderer say.</summary>
internal sealed record ResourceRules(HtmlResourceLoader? Loader, Uri? BaseAddress, long ImagePixelLimit, long TotalImagePixelLimit);

/// <summary>
/// Everything one document loads and decodes. Nothing else in the package reads a resource, and
/// what the engine's own loader and its process-wide cache could give is never asked for.
/// </summary>
internal sealed class DocumentResources(ResourceRules rules, NestingGuard nesting, RenderRun run)
{
    // Resolves the relative references of HTML that has no base, so that they are seen and can be reported.
    private static readonly Uri NoBase = new("pdfpinata-html://no-base/");

    // As many bytes as PdfPinata was measured to take for one, at 4 bytes to a pixel.
    public const int PixelsForAPlacing = 256;

    // A reader paints all that a pattern covers, and steps through its tiles, as the engine does.
    public const int PixelsForAPattern = 1536, PatternPointsForAPixel = 16, PatternTilesForAPixel = 4;

    private readonly Dictionary<string, Task<HtmlResource>> _answers = [];
    private readonly Dictionary<string, HashSet<string>> _addressesByHash = [];
    private readonly Dictionary<string, PdfImage?> _imageByHash = [];
    // Each address once, in the order they came.
    private readonly OrderedDictionary<string, bool> _refused = [];
    private readonly OrderedDictionary<string, bool> _missing = [];
    private ExceptionDispatchInfo? _failure;
    private long _pixels;
    private long _picturePixels;

    /// <summary>Is given the text of each style sheet, SVG image and frame that is loaded, and whether it is a style sheet. Of what is inside them, see <see cref="EmbeddedTexts"/>.</summary>
    public Action<string, bool>? TextLoaded { get; set; }

    /// <summary>The pages of frames and the SVG images inside the HTML and what was loaded, until they are read.</summary>
    public List<string> EmbeddedTexts => nesting.EmbeddedTexts;

    public Uri BaseAddress => rules.BaseAddress ?? NoBase;

    /// <summary>
    /// The most pixels for a picture of an effect, which is drawn at a lower resolution to fit. The
    /// engine makes the pictures inside a picture, each no larger, without asking. So the total is
    /// shared out among as many as it could hold at once.
    /// </summary>
    public long LargestPicture => Math.Max(1, Math.Min(rules.ImagePixelLimit, rules.TotalImagePixelLimit / nesting.LevelsOfPictures));

    public IReadOnlyList<string> Refused => _refused.Keys;

    public IReadOnlyList<string> Missing => _missing.Keys;

    /// <summary>Throws what ended the call. The engine goes on without a frame, or an image in an SVG, whatever its loading threw.</summary>
    public void ThrowIfFailed()
    {
        run.ThrowIfStopped();
        _failure?.Throw();
    }

    /// <summary>Keeps what ends the call, for where the engine goes on whatever it is thrown.</summary>
    /// <returns>The same exception, to throw.</returns>
    public Exception Failed(Exception e)
    {
        _failure = ExceptionDispatchInfo.Capture(e);
        return e;
    }

    public async ValueTask<RNetworkResponse?> LoadAsync(Uri address)
    {
        ThrowIfFailed();
        try
        {
            return address.Scheme == "data" ? FromData(address) : await FromLoaderAsync(address).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            _failure = ExceptionDispatchInfo.Capture(e);
            throw;
        }
    }

    /// <exception cref="InvalidOperationException">It is not an image. The engine leaves it out.</exception>
    public PdfImage DecodeImage(Stream stream)
    {
        ThrowIfFailed();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        var file = copy.ToArray();
        var hash = HashOf(file);
        var image = TryDecodeImage(file, hash);
        if (image is null)
        {
            if (!_addressesByHash.TryGetValue(hash, out var addresses))
                addresses = ["an image in an SVG drawing"];
            foreach (var address in addresses)
                Note(_missing, address);
            // Noted by now. Many addresses can have the same content.
            addresses.Clear();
        }
        return image ?? throw new InvalidOperationException("The data is not an image that can be decoded.");
    }

    /// <returns>The image, or null where the file is not one that can be decoded.</returns>
    public PdfImage? TryDecodeImage(byte[] file)
    {
        ThrowIfFailed();
        return TryDecodeImage(file, HashOf(file));
    }

    private PdfImage? TryDecodeImage(byte[] file, string hash)
    {
        if (!_imageByHash.TryGetValue(hash, out var image))
        {
            try
            {
                _imageByHash[hash] = image = Decode(file);
            }
            catch (HtmlRenderLimitException e)
            {
                _failure = ExceptionDispatchInfo.Capture(e);
                throw;
            }
        }
        return image;
    }

    private RNetworkResponse? FromData(Uri address)
    {
        if (DataUri.TryDecode(address.AbsoluteUri, out var type, out var content)
            && Response(address, content, type) is { } response)
            return response;
        Note(_missing, address.AbsoluteUri);
        return null;
    }

    private async ValueTask<RNetworkResponse?> FromLoaderAsync(Uri address)
    {
        var name = address.AbsoluteUri;
        var hasNoBase = address.Scheme == NoBase.Scheme;
        if (!_answers.TryGetValue(name, out var asked))
        {
            _answers[name] = asked = rules.Loader is null ? Task.FromResult(HtmlResource.Refused)
                : hasNoBase ? Task.FromResult(HtmlResource.Missing)
                : rules.Loader(address, run.Token).AsTask();
        }
        var answer = await run.ResultOfAsync(asked).ConfigureAwait(false);

        if (answer.Content is { } content && Response(address, content, answer.ContentType ?? Path.GetExtension(address.AbsolutePath)) is { } response)
            return response;
        Note(ReferenceEquals(answer, HtmlResource.Refused) ? _refused : _missing, hasNoBase ? address.PathAndQuery.TrimStart('/') : name);
        return null;
    }

    /// <returns>Null where it is an SVG image that cannot be read, or a style sheet that is no text and that a frame could show.</returns>
    private RNetworkResponse? Response(Uri address, byte[] content, string? type)
    {
        var name = address.AbsoluteUri;
        // Whatever it is said to be, the engine can take it for an image.
        content = ColourProfile.RemovedFrom(content);
        var isStyleSheet = Is("css");
        // The engine also takes whatever has an address that ends in .svg as an SVG image.
        var isSvg = Is("svg") || name.Split('?', '#')[0].EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
        if (isStyleSheet)
            nesting.CheckStyleSheet(Text());
        if (isSvg && !nesting.CheckSvg(content))
            return null;
        if (isSvg)
            content = SvgImage.WithoutReferences(content, nesting.IsDocument(address));
        // A frame reads a style sheet in the same way as a link to it does.
        if (isStyleSheet && nesting.LoadsFrames)
        {
            var text = Text();
            if (FramePage.IsBinary(text))
                return null;
            if (nesting.CheckHtml(text, address) is var checkedHtml && !ReferenceEquals(checkedHtml, text))
                content = Encoding.UTF8.GetBytes(checkedHtml);
        }
        if (isStyleSheet || isSvg)
            TextLoaded?.Invoke(Text(), isStyleSheet);

        var hash = HashOf(content);
        if (!_addressesByHash.TryGetValue(hash, out var addresses))
            _addressesByHash[hash] = addresses = [];
        addresses.Add(name);
        return new RNetworkResponse(isStyleSheet ? new MemoryStream(content, writable: false) : new ResourceStream(content, () => NoteFailure(Page)),
            // It asks only about these two types, and fails on a type it cannot parse, so it is given no other.
            new Dictionary<string, string[]> { ["Content-Type"] = [isStyleSheet ? "text/css" : isSvg ? "image/svg+xml" : "application/octet-stream"] });

        byte[] Page()
        {
            if (isSvg || FramePage.IsImage(content))
                return Checked(isSvg ? FramePage.ForSvg(address, content) : FramePage.ForImage(address));
            if (Text() is var text && FramePage.IsText(type, text))
                // The engine cannot draw a frame with no HTML at all.
                return Checked(text.Length == 0 ? FramePage.Empty : text);
            Note(_missing, name);
            return Checked(FramePage.Empty);
        }

        byte[] Checked(string html)
        {
            var checkedHtml = nesting.CheckHtml(html, address);
            TextLoaded?.Invoke(checkedHtml, false);
            return Encoding.UTF8.GetBytes(checkedHtml);
        }

        bool Is(string part) => type?.Contains(part, StringComparison.OrdinalIgnoreCase) == true;

        // As the engine reads a style sheet and the page of a frame: in UTF-8, or in what a byte order mark says.
        string Text()
        {
            using var reader = new StreamReader(new MemoryStream(content));
            return reader.ReadToEnd();
        }
    }

    /// <summary>Does some work, and keeps what it throws as what ended the call.</summary>
    public T NoteFailure<T>(Func<T> work)
    {
        try
        {
            return work();
        }
        catch (Exception e)
        {
            _failure = ExceptionDispatchInfo.Capture(e);
            throw;
        }
    }

    private PdfImage? Decode(byte[] file)
    {
        try
        {
            // The engine decodes what an SVG drawing carries without asking for it first.
            file = ColourProfile.RemovedFrom(file);
            var header = PeachImage.Image.Identify(new MemoryStream(file));
            Count(header.Width, header.Height);
            var image = PdfImage.Decode(new MemoryStream(file), header.Orientation);
            // A file can hold a larger image than its header says.
            if (image.Width * image.Height > (double)header.Width * header.Height)
                Count((int)image.Width, (int)image.Height);
            return image;
        }
        catch (Exception e) when (e is not (HtmlRenderLimitException or OutOfMemoryException))
        {
            return null;
        }
    }

    private void Count(int width, int height)
    {
        var pixels = (long)width * height;
        if (pixels > rules.ImagePixelLimit)
            throw new HtmlRenderLimitException(nameof(HtmlRenderOptions.ImagePixelLimit),
                $"The HTML cannot be rendered. An image of {width} by {height} pixels passes the ImagePixelLimit of {rules.ImagePixelLimit}.");
        _pixels += pixels;
        CheckTotal();
    }

    /// <summary>Starts to count the pictures of effects afresh, because the pages are drawn twice.</summary>
    public void StartDrawing() => _picturePixels = 0;

    /// <summary>Counts a picture of an effect, or what it takes to place an image or a tile once more.</summary>
    public void CountPicture(long pixels)
    {
        ThrowIfFailed();
        _picturePixels += pixels;
        try
        {
            CheckTotal();
        }
        catch (HtmlRenderLimitException e)
        {
            _failure = ExceptionDispatchInfo.Capture(e);
            throw;
        }
    }

    private void CheckTotal()
    {
        if (_pixels + _picturePixels > rules.TotalImagePixelLimit)
            throw new HtmlRenderLimitException(nameof(HtmlRenderOptions.TotalImagePixelLimit),
                $"The HTML cannot be rendered. Its images, and the pictures its effects are drawn as, together pass the TotalImagePixelLimit of {rules.TotalImagePixelLimit} pixels.");
    }

    private static string HashOf(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    private static void Note(OrderedDictionary<string, bool> list, string address)
    {
        const int longest = 200;
        if (address.Length > longest)
            address = address[..longest] + "...";
        list.TryAdd(address, true);
    }
}
