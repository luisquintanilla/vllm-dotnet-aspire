using System.Text;
using Microsoft.Extensions.DataIngestion;
using Microsoft.Extensions.DocumentExtraction;

namespace VllmChat.Web.Services.Ingestion;

// Bridges document extraction to the data ingestion pipeline.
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

    // The vision-language model transcribes each page to Markdown, which comes back as plain text.
    // Parse it with the Markdown reader so its headings and tables shape the chunks.
    private async Task<IngestionDocument> ReadPdfAsync(Stream source, string identifier, CancellationToken cancellationToken)
    {
        var extracted = await extractionClient.ExtractAsync(source, identifier, "application/pdf", cancellationToken: cancellationToken);

        using var markdown = new MemoryStream(Encoding.UTF8.GetBytes(ExtractionMarkdown.From(extracted)));
        return await _markdownReader.ReadAsync(markdown, identifier, "text/markdown", cancellationToken);
    }

    private static string? GetCustomMediaType(FileInfo source)
        => source.Extension switch
        {
            ".md" => "text/markdown",
            _ => null
        };
}
