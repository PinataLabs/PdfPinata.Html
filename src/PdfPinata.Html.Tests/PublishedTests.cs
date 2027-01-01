using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using PdfPinata.Html.Tests.Support;
using TUnit.Core;

namespace PdfPinata.Html.Tests;

/// <summary>What the package shows to the people who install it.</summary>
public class PublishedTests
{
    [Test]
    public async Task The_example_makes_the_invoice()
    {
        var folder = Directory.CreateTempSubdirectory("pdfpinata-html-example-");
        try
        {
            var fonts = folder.CreateSubdirectory("fonts");
            foreach (var font in new[] { "LiberationSans-Regular.ttf", "LiberationSans-Bold.ttf" })
                File.WriteAllBytes(Path.Combine(fonts.FullName, font), TestFonts.Read(font));

            var output = await RunAsync("Invoice.dll", folder.FullName);
            var pdf = File.ReadAllBytes(Path.Combine(folder.FullName, "invoice.pdf"));

            output.Should().Contain("Pages: 1. Missing fonts: 0.");
            Pdfium.Text(pdf).Should().ContainSingle().Which.Should().ContainAll(
                "Invoice INV-1001", "Nuts & bolts", "772.26", "2,894.98", "733.45", "4,400.69", "Page 1 of 1");
            PdfFonts.In(pdf).Should().Equal("Liberation Sans", "Liberation Sans,Bold");
            Ghostscript.Render(pdf, 72).Should().ContainSingle().Which.BoundsOf((0x12, 0x5c, 0x8c)).Should().NotBeNull("the head of the table is this colour");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Test]
    public void The_readme_shows_the_example()
    {
        Published("README.md").Should().Contain($"```csharp\n{Published("Program.cs")}```");
    }

    [Test]
    public void Every_link_of_what_is_packed_is_absolute()
    {
        // nuget.org shows these files, and a relative link leads nowhere there.
        foreach (var file in new[] { "README.md", "THIRD-PARTY-NOTICES.md" })
            Regex.Matches(Published(file), @"\]\(([^)]*)\)").Select(link => link.Groups[1].Value)
                .Should().NotBeEmpty().And.OnlyContain(address => address.StartsWith("https://"), file);
    }

    [Test]
    public void The_notices_name_each_package_that_a_program_gets()
    {
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PdfPinata.Html.Tests.deps.json")));
        var packages = file.RootElement.GetProperty("targets").EnumerateObject().First().Value;
        var found = new HashSet<string>();
        void Follow(string package)
        {
            if (found.Add(package) && packages.GetProperty(package).TryGetProperty("dependencies", out var dependencies))
                foreach (var dependency in dependencies.EnumerateObject())
                    Follow($"{dependency.Name}/{dependency.Value}");
        }
        Follow(packages.EnumerateObject().Single(package => package.Name.StartsWith("PdfPinata.Html/")).Name);

        var named = Regex.Matches(Published("THIRD-PARTY-NOTICES.md"), @"^\| ([\w.]+) \| ([\d.]+) \|", RegexOptions.Multiline)
            .Select(row => $"{row.Groups[1].Value}/{row.Groups[2].Value}");
        named.Should().BeEquivalentTo(found.Where(package => !package.StartsWith("PdfPinata")));
    }

    private static string Published(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Published", file)).ReplaceLineEndings("\n");

    private static async Task<string> RunAsync(string program, string folder)
    {
        using var process = Process.Start(new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, program)])
        {
            WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        process.ExitCode.Should().Be(0, await errors);
        return output;
    }
}
