using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using AwesomeAssertions;
using PdfPinata.Fonts;
using PdfPinata.Html.Tests.Support;
using PdfPinata.Pdf;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>
/// <see cref="GlobalFontSettings.FontResolver"/> belongs to the application, so the library neither
/// sets nor reads it. No test of this project may set it, or the first test here proves nothing.
/// </summary>
public class GlobalFontSettingsTests
{
    /// <summary>
    /// Reading the resolver while none is set throws. So a document that renders and saves, in a
    /// process that never set one, was made without a read of it.
    /// </summary>
    [Test]
    public async Task Rendering_neither_sets_nor_reads_the_global_font_resolver()
    {
        GlobalFontSettings.IsFontResolverSet.Should().BeFalse();
        FluentActions.Invoking(() => GlobalFontSettings.FontResolver).Should().Throw<InvalidOperationException>();

        var document = new PdfDocument();
        await Renderers.Renderer.RenderAsync(Renderers.Document("02-invoice-long"), document);
        Renderers.Save(document);

        GlobalFontSettings.IsFontResolverSet.Should().BeFalse();
    }

    /// <summary>The library's own code does not name the type, so it cannot read the resolver where one is set either.</summary>
    [Test]
    public void The_library_does_not_refer_to_the_global_font_settings()
    {
        TypesReferredToBy(typeof(HtmlDocumentRenderer).Assembly).Should().NotContain(nameof(GlobalFontSettings));
        TypesReferredToBy(typeof(GlobalFontSettingsTests).Assembly).Should().Contain(nameof(GlobalFontSettings), "this test refers to it, which shows the check can see a reference");
    }

    private static List<string> TypesReferredToBy(Assembly assembly)
    {
        using var file = File.OpenRead(assembly.Location);
        using var image = new PEReader(file);
        var metadata = image.GetMetadataReader();
        return metadata.TypeReferences.Select(type => metadata.GetString(metadata.GetTypeReference(type).Name)).ToList();
    }
}
