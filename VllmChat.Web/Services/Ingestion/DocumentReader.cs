using System.Text;
using Microsoft.Extensions.DataIngestion;
using Microsoft.Extensions.DocumentExtraction;
using PDFtoImage;
using SkiaSharp;

namespace VllmChat.Web.Services.Ingestion;

#pragma warning disable CA1416 // PDFtoImage supports Windows, Linux, and macOS
internal sealed class DocumentReader(DirectoryInfo rootDirectory, DocumentExtractionClient extractionClient) : IngestionDocumentReader
{
    private readonly MarkdownReader _markdownReader = new();

    public override Task<IngestionDocument> ReadAsync(FileInfo source, string identifier, string? mediaType = null, CancellationToken cancellationToken = default)
    {
        if (Path.IsPathFullyQualified(identifier))
        {
            // Normalize the identifier to its relative path
            identifier = Path.GetRelativePath(rootDirectory.FullName, identifier);
        }

        mediaType = GetCustomMediaType(source) ?? mediaType;
        return base.ReadAsync(source, identifier, mediaType, cancellationToken);
    }

    public override Task<IngestionDocument> ReadAsync(Stream source, string identifier, string mediaType, CancellationToken cancellationToken = default)
        => mediaType switch
        {
            "application/pdf" => ReadPdfAsync(source, identifier, cancellationToken),
            "text/markdown" => _markdownReader.ReadAsync(source, identifier, mediaType, cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported media type '{mediaType}'"),
        };

    // vLLM vision models accept images, not PDFs. Render each page to PNG, let the
    // vision-language model transcribe it to Markdown, then reuse the Markdown reader.
    private async Task<IngestionDocument> ReadPdfAsync(Stream source, string identifier, CancellationToken cancellationToken)
    {
        using var pdf = new MemoryStream();
        await source.CopyToAsync(pdf, cancellationToken);

        var markdown = new StringBuilder();
        var pageNumber = 0;
        await foreach (var page in Conversion.ToImagesAsync(pdf.ToArray(), options: new(Dpi: 150), cancellationToken: cancellationToken))
        {
            pageNumber++;
            using (page)
            using (var png = page.Encode(SKEncodedImageFormat.Png, 100).AsStream())
            {
                var extracted = await extractionClient.ExtractAsync(png, $"{identifier}#page={pageNumber}", "image/png", cancellationToken: cancellationToken);
                markdown.AppendLine(ExtractionMarkdown.From(extracted)).AppendLine();
            }
        }

        using var markdownStream = new MemoryStream(Encoding.UTF8.GetBytes(markdown.ToString()));
        return await _markdownReader.ReadAsync(markdownStream, identifier, "text/markdown", cancellationToken);
    }

    private static string? GetCustomMediaType(FileInfo source)
        => source.Extension switch
        {
            ".md" => "text/markdown",
            _ => null
        };
}
