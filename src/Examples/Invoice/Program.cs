using System.Globalization;
using System.Net;
using PdfPinata.Html;
using PdfPinata.Pdf;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
(string Item, int Quantity, decimal Price)[] lines = [("Nuts & bolts", 6, 128.71m), ("Installation", 11, 263.18m)];
var net = lines.Sum(line => line.Quantity * line.Price);
var vat = decimal.Round(net * 0.2m, 2);
var rows = string.Concat(lines.Select(line =>
    $"<tr><td>{WebUtility.HtmlEncode(line.Item)}</td><td>{line.Quantity}</td><td>{line.Price:N2}</td><td>{line.Quantity * line.Price:N2}</td></tr>"));

var html = $$"""
    <!DOCTYPE html>
    <html lang="en">
    <head>
    <style>
      @page { size: A4; margin: 20mm; @bottom-right { content: 'Page ' counter(page) ' of ' counter(pages); } }
      body { font: 10pt/1.4 'Liberation Sans'; }
      .top { display: flex; justify-content: space-between; margin-bottom: 20pt; }
      table { width: 100%; border-collapse: collapse; }
      th { background: #125c8c; color: #fff; }
      th, td { padding: 5pt; border-bottom: 0.5pt solid #ccc; text-align: right; }
      th:first-child, td:first-child { text-align: left; }
      .total { font-weight: bold; }
    </style>
    </head>
    <body>
      <div class="top">
        <div><b>Northwind Fixtures Ltd</b><br>1 Example Street</div>
        <div><h1>Invoice INV-1001</h1>Due 4 February 2027</div>
      </div>
      <table>
        <thead><tr><th>Item</th><th>Quantity</th><th>Price</th><th>Amount</th></tr></thead>
        <tbody>
          {{rows}}
          <tr><td colspan="3">VAT 20%</td><td>{{vat:N2}}</td></tr>
          <tr class="total"><td colspan="3">Total £</td><td>{{net + vat:N2}}</td></tr>
        </tbody>
      </table>
    </body>
    </html>
    """;

var options = new HtmlRenderOptions();
options.Fonts.Add(File.ReadAllBytes("fonts/LiberationSans-Regular.ttf"));
options.Fonts.Add(File.ReadAllBytes("fonts/LiberationSans-Bold.ttf"));
var renderer = new HtmlDocumentRenderer(options);

var document = new PdfDocument();
var result = await renderer.RenderAsync(html, document);
document.Save("invoice.pdf");
Console.WriteLine($"Pages: {result.PageCount}. Missing fonts: {result.MissingFontFamilies.Count}.");
