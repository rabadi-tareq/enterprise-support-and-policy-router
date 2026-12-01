using System.Reflection;
using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

/// <summary>Reads the sample markdown policies embedded in this assembly (SampleDocs/{Department}/{file}.md).</summary>
public sealed class EmbeddedSampleDocumentSource : IKnowledgeDocumentSource
{
    private const string Marker = ".SampleDocs.";

    public IReadOnlyList<KnowledgeDocument> GetDocuments()
    {
        var assembly = typeof(EmbeddedSampleDocumentSource).Assembly;
        var documents = new List<KnowledgeDocument>();

        foreach (var resourceName in assembly.GetManifestResourceNames().Order(StringComparer.Ordinal))
        {
            var markerIndex = resourceName.IndexOf(Marker, StringComparison.Ordinal);
            if (markerIndex < 0 || !resourceName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var relative = resourceName[(markerIndex + Marker.Length)..^3];
            var separator = relative.IndexOf('.');
            if (separator < 0 || !Enum.TryParse<Department>(relative[..separator], ignoreCase: true, out var scope)
                || scope == Department.Coordinator)
            {
                continue;
            }

            var documentId = $"{scope.ToString().ToLowerInvariant()}-{relative[(separator + 1)..].Replace('_', '-')}";
            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new StreamReader(stream);
            documents.Add(new KnowledgeDocument(scope, documentId, reader.ReadToEnd()));
        }

        return documents;
    }
}
