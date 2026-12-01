using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportRouter.Contracts;
using SupportRouter.Knowledge;
using SupportRouter.Persistence;
using SupportRouter.Tests.Infrastructure;

namespace SupportRouter.Tests;

public sealed class KnowledgeTests
{
    [Fact]
    public void Chunker_creates_one_chunk_per_section_with_the_document_scope()
    {
        var doc = new KnowledgeDocument(Department.Billing, "billing-test", "# Test Doc\n\nIntro text.\n\n## First\nAlpha body.\n\n## Second\nBeta body.\n");

        var chunks = new MarkdownDocumentChunker().Chunk(doc);

        Assert.Equal(["Overview", "First", "Second"], chunks.Select(c => c.Section));
        Assert.All(chunks, c =>
        {
            Assert.Equal(Department.Billing, c.Scope);
            Assert.Equal("billing-test", c.DocumentId);
            Assert.Equal("Test Doc", c.DocumentTitle);
        });
        Assert.Equal(chunks.Count, chunks.Select(c => c.ChunkId).Distinct().Count());
    }

    [Fact]
    public void Chunker_splits_oversized_sections_on_paragraph_boundaries()
    {
        var paragraphs = string.Join("\n\n", Enumerable.Range(0, 20).Select(i => $"Paragraph {i} " + new string('x', 100)));
        var doc = new KnowledgeDocument(Department.Technical, "technical-long", $"# Long\n\n## Big\n{paragraphs}\n");

        var chunks = new MarkdownDocumentChunker(maxChunkCharacters: 600).Chunk(doc);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Content.Length <= 700));
    }

    [Fact]
    public void Sample_documents_cover_every_specialist_department_and_never_the_coordinator()
    {
        var docs = new EmbeddedSampleDocumentSource().GetDocuments();

        foreach (var department in DepartmentKeywords.Specialists)
        {
            Assert.Contains(docs, d => d.Scope == department);
        }

        Assert.DoesNotContain(docs, d => d.Scope == Department.Coordinator);
        Assert.All(docs, d => Assert.StartsWith(d.Scope.ToString().ToLowerInvariant() + "-", d.DocumentId));
    }

    [Fact]
    public async Task Ingestion_reuses_cached_embeddings_on_a_second_run_and_restores_the_index_from_cache()
    {
        await using var host = await SupportTestHost.CreateAsync(ingest: false);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var first = await scope.ServiceProvider.GetRequiredService<KnowledgeIngestionService>().IngestAsync(CancellationToken.None);
            Assert.True(first.Chunks > 0);
            Assert.Equal(first.Chunks, first.EmbeddingsGenerated);
            Assert.Equal(0, first.EmbeddingsReused);
        }

        var generatedAfterFirst = host.Embeddings.GeneratedCount;

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var second = await scope.ServiceProvider.GetRequiredService<KnowledgeIngestionService>().IngestAsync(CancellationToken.None);
            Assert.Equal(0, second.EmbeddingsGenerated);
            Assert.Equal(second.Chunks, second.EmbeddingsReused);
        }

        Assert.Equal(generatedAfterFirst, host.Embeddings.GeneratedCount);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SupportDbContext>();
            Assert.True(await db.KnowledgeChunks.AnyAsync());
            var restored = await scope.ServiceProvider.GetRequiredService<KnowledgeIngestionService>().LoadFromCacheAsync(CancellationToken.None);
            Assert.True(restored > 0);
        }
    }

    [Fact]
    public async Task Vector_index_is_filtered_by_scope_before_ranking()
    {
        var index = new InMemoryVectorIndex();
        index.Replace(
        [
            Embedded(Department.Billing, "b1", [1f, 0f, 0f]),
            Embedded(Department.Compliance, "c1", [1f, 0f, 0f])
        ]);

        var results = index.Search(Department.Billing, [1f, 0f, 0f], topK: 5);

        var hit = Assert.Single(results);
        Assert.Equal("b1", hit.Chunk.ChunkId);
        await Task.CompletedTask;
    }

    private static EmbeddedChunk Embedded(Department scope, string id, float[] vector) =>
        new(new KnowledgeChunk(id, scope, id, id, "s", "content"), id, vector);
}
