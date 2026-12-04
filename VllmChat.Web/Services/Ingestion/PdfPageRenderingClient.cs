using Microsoft.Extensions.DocumentExtraction;
using Microsoft.Extensions.Documents;
using PDFtoImage;
using SkiaSharp;

namespace VllmChat.Web.Services.Ingestion;

// Extraction middleware for models that accept images but not PDF files, like vision-language
// models served by vLLM. It renders each PDF page to a PNG, sends the pages to the inner client
// one at a time, and combines the results into a single document. Other media types pass through.
#pragma warning disable CA1416 // PDFtoImage supports Windows, Linux, and macOS
internal sealed class PdfPageRenderingClient(DocumentExtractionClient innerClient, int dpi = 150)
    : DelegatingDocumentExtractionClient(innerClient)
{
    public override async Task<ExtractionDocument> ExtractAsync(Stream stream, string identifier, string mediaType,
        DocumentExtractionOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (mediaType != "application/pdf")
        {
            return await base.ExtractAsync(stream, identifier, mediaType, options, cancellationToken);
        }

        using var pdf = new MemoryStream();
        await stream.CopyToAsync(pdf, cancellationToken);

        var document = new ExtractionDocument(identifier);
        var pageNumber = 0;
        await foreach (var page in Conversion.ToImagesAsync(pdf.ToArray(), options: new(Dpi: dpi), cancellationToken: cancellationToken))
        {
            pageNumber++;
            using (page)
            using (var png = page.Encode(SKEncodedImageFormat.Png, 100).AsStream())
            {
                var extracted = await base.ExtractAsync(png, $"{identifier}#page={pageNumber}", "image/png", options, cancellationToken);
                foreach (var section in extracted.Sections)
                {
                    document.Sections.Add(section);
                }
            }
        }

        return document;
    }
}
