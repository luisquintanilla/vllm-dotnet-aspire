using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Documents;

namespace VllmChat.Web.Services.Ingestion;

// Turns an extracted document back into Markdown so the ingestion pipeline can chunk it.
internal static class ExtractionMarkdown
{
    public static string From(ExtractionDocument document)
    {
        var markdown = new StringBuilder();
        foreach (var section in document.Sections)
        {
            foreach (var element in section.Elements)
            {
                switch (element)
                {
                    case ExtractionDocumentTextElement { HeadingLevel: int level } heading when level > 0:
                        markdown.Append('#', level).Append(' ').AppendLine(TextOf(heading.Content));
                        break;
                    case ExtractionDocumentTableElement table:
                        AppendTable(markdown, table);
                        break;
                    case ExtractionDocumentImageElement image:
                        markdown.AppendLine(image.Text ?? image.AlternativeText);
                        break;
                    default:
                        markdown.AppendLine(TextOf(element.Content));
                        break;
                }

                markdown.AppendLine();
            }
        }

        return markdown.ToString().Trim();
    }

    private static string? TextOf(AIContent? content) => content switch
    {
        TextContent text => text.Text,
        null => null,
        _ => content.ToString(),
    };

    private static void AppendTable(StringBuilder markdown, ExtractionDocumentTableElement table)
    {
        var cells = table.Cells;
        for (var row = 0; row < cells.RowCount; row++)
        {
            markdown.Append('|');
            for (var column = 0; column < cells.ColumnCount; column++)
            {
                var text = cells[row, column]?.Content is { } cell ? TextOf(cell.Content) : null;
                markdown.Append(' ').Append(text?.ReplaceLineEndings(" ").Replace("|", "\\|")).Append(" |");
            }

            markdown.AppendLine();
            if (row == 0)
            {
                markdown.Append('|').Append(string.Concat(Enumerable.Repeat(" --- |", cells.ColumnCount))).AppendLine();
            }
        }
    }
}
