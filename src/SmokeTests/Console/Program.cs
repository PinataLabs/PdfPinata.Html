using PdfPinata.Html.SmokeTests;

File.WriteAllBytes(args[0], await SampleDocument.RenderAsync());
