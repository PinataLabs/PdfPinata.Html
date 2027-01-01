using System.Text;

namespace PdfPinata.Html.Tests.Support;

/// <summary>Every way HTML can name something outside itself.</summary>
internal static class References
{
    private static readonly (string Kind, string Extension, Func<string, string> Html, bool IsLoaded)[] All =
    [
        ("img", "png", address => $"<img src='{address}'>", true),
        ("img of SVG", "svg", address => $"<img src='{address}'>", true),
        ("srcset", "png", address => $"<img srcset='{address} 2x'>", true),
        ("picture", "png", address => $"<picture><source srcset='{address}'><img></picture>", true),
        ("input", "png", address => $"<input type=image src='{address}'>", false),
        ("object", "png", address => $"<object data='{address}' type='image/png'></object>", true),
        ("embed", "png", address => $"<embed src='{address}' type='image/png'>", true),
        ("video poster", "png", address => $"<video poster='{address}' width=50 height=50></video>", true),
        ("video", "mp4", address => $"<video src='{address}' autoplay width=50 height=50></video>", false),
        ("audio", "mp3", address => $"<audio src='{address}' autoplay controls></audio>", false),
        ("iframe", "html", address => $"<iframe src='{address}' width=100 height=100></iframe>", true),
        ("iframe in an iframe", "png", address => $"<iframe srcdoc=\"<img src='{address}'>\" width=100 height=100></iframe>", true),
        ("link to a style sheet", "css", address => $"<link rel=stylesheet href='{address}'>", true),
        ("link to an icon", "png", address => $"<link rel=icon href='{address}'><link rel=preload as=image href='{address}'><link rel=prefetch href='{address}'>", false),
        ("script", "js", address => $"<script src='{address}'></script>", false),
        ("meta refresh", "html", address => $"<meta http-equiv=refresh content='0;url={address}'>", false),
        ("@import", "css", address => $"<style>@import url('{address}');</style>", true),
        ("@import in an @import", "css", address => $"<style>@import url(\"data:text/css,@import '{address}';\");</style>", true),
        ("@font-face", "ttf", address => $"<style>@font-face {{ font-family: Linked; src: url('{address}') }} p {{ font-family: Linked }}</style>", true),
        ("local()", "ttf", address => $"<style>@font-face {{ font-family: Linked; src: local('{address}') }} p {{ font-family: Linked }}</style>", false),
        ("background", "png", address => $"<div style=\"background: url('{address}') 0 0 / 100% 100%; height: 50px\"></div>", true),
        ("background attribute", "png", address => $"<table background='{address}'><tr><td>x</table>", true),
        ("image-set()", "png", address => $"<div style=\"background: image-set('{address}' 1x) 0 0 / 100% 100%; height: 50px\"></div>", true),
        ("border-image", "png", address => $"<div style=\"border: 10px solid; border-image: url('{address}') 1\">x</div>", true),
        ("mask", "png", address => $"<div style=\"mask-image: url('{address}'); mask-size: 100% 100%; background: #000; height: 50px\"></div>", true),
        ("list", "png", address => $"<ul><li style=\"list-style-image: url('{address}')\">x</ul>", true),
        ("cursor", "png", address => $"<p style=\"cursor: url('{address}'), auto\">x</p>", false),
        ("content", "png", address => $"<style>p::before {{ content: url('{address}') }}</style>", true),
        ("page header", "png", address => $"<style>@page {{ @top-left {{ content: url('{address}') }} }}</style>", true),
        ("shape-outside", "png", address => $"<div style=\"float: left; width: 50px; height: 50px; shape-outside: url('{address}')\"></div>", true),
        ("filter", "svg", address => $"<div style=\"filter: url('{address}#a')\">x</div>", false),
        ("SVG image", "png", address => $"<svg width=50 height=50><image href='{address}' width=50 height=50 /></svg>", true),
        ("SVG image by xlink", "png", address => $"<svg width=50 height=50><image xlink:href='{address}' width=50 height=50 /></svg>", true),
        ("SVG use", "svg", address => $"<svg width=50 height=50><use href='{address}#a' /></svg>", false),
        ("SVG feImage", "png", address => $"<svg width=50 height=50><filter id=f><feImage href='{address}' /></filter><rect width=50 height=50 filter='url(#f)' /></svg>", true),
        ("image in an SVG image", "png", address => SvgImage($"<image href='{address}' width='50' height='50'/>"), false),
        ("style sheet of an SVG image", "css", address => SvgImage($"<style>@import url('{address}');</style><rect width='50' height='50'/>"), false),
        ("external entity of an SVG image", "svg", address => ImageOf($"<!DOCTYPE svg [<!ENTITY a SYSTEM '{address}'>]><svg xmlns='http://www.w3.org/2000/svg'><text>&a;</text></svg>"), false),
        ("external DTD of an SVG image", "dtd", address => ImageOf($"<!DOCTYPE svg SYSTEM '{address}'><svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'/>"), false),
    ];

    /// <summary>
    /// Each kind of reference, to a file in a folder. The ones that are not loaded are those the
    /// engine has no use for when it makes pages, or that a browser does not load, so not even a
    /// loader is asked for them.
    /// </summary>
    public static IEnumerable<(string Kind, string Address, string Html, bool IsLoaded)> To(Uri folder) =>
        from reference in All
        let address = new Uri(folder, "resource." + reference.Extension).AbsoluteUri
        select (reference.Kind, address, reference.Html(address) + "<p>text</p>", reference.IsLoaded);

    public static string SvgImage(string content) => ImageOf($"<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'>{content}</svg>");

    private static string ImageOf(string svg) => $"<img src=\"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))}\">";
}
