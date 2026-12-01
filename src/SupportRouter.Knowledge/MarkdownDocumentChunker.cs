using System.Text;
using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

/// <summary>Splits a markdown document into one chunk per "##" section, sub-splitting long sections on paragraph boundaries.</summary>
public sealed class MarkdownDocumentChunker(int maxChunkCharacters = 1200) : IDocumentChunker
{
    public IReadOnlyList<KnowledgeChunk> Chunk(KnowledgeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var title = document.DocumentId;
        var sections = new List<(string Name, StringBuilder Body)>();
        (string Name, StringBuilder Body)? current = null;

        foreach (var rawLine in document.Markdown.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                title = line[2..].Trim();
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                current = (line[3..].Trim(), new StringBuilder());
                sections.Add(current.Value);
            }
            else
            {
                if (current is null)
                {
                    current = ("Overview", new StringBuilder());
                    sections.Add(current.Value);
                }

                current.Value.Body.AppendLine(line);
            }
        }

        var chunks = new List<KnowledgeChunk>();
        var sectionIndex = 0;

        foreach (var (name, body) in sections)
        {
            var parts = SplitSection(body.ToString().Trim());
            for (var partIndex = 0; partIndex < parts.Count; partIndex++)
            {
                chunks.Add(new KnowledgeChunk(
                    ChunkId: $"{document.DocumentId}:{sectionIndex}:{partIndex}",
                    Scope: document.Scope,
                    DocumentId: document.DocumentId,
                    DocumentTitle: title,
                    Section: name,
                    Content: parts[partIndex]));
            }

            sectionIndex++;
        }

        return chunks;
    }

    private List<string> SplitSection(string text)
    {
        var parts = new List<string>();
        if (text.Length == 0)
        {
            return parts;
        }

        var buffer = new StringBuilder();
        foreach (var paragraph in text.Split(["\n\n", "\r\n\r\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (buffer.Length > 0 && buffer.Length + paragraph.Length + 2 > maxChunkCharacters)
            {
                parts.Add(buffer.ToString());
                buffer.Clear();
            }

            if (buffer.Length > 0)
            {
                buffer.Append("\n\n");
            }

            buffer.Append(paragraph);
        }

        if (buffer.Length > 0)
        {
            parts.Add(buffer.ToString());
        }

        return parts;
    }
}
