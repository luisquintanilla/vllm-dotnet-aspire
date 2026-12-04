using CommunityToolkit.DocumentExtraction.VisionLanguageModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DocumentExtraction;
using VllmChat.Web.Components;
using VllmChat.Web.Services;
using VllmChat.Web.Services.Ingestion;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

// Chat: the vLLM client integration reads the "chat" connection string from Aspire.
builder.AddVLLMClient("chat")
    .AddChatClient()
    .UseFunctionInvocation()
    .UseOpenTelemetry(configure: c =>
        c.EnableSensitiveData = builder.Environment.IsDevelopment());

// Embeddings: vLLM speaks the OpenAI API, so any OpenAI client works.
builder.AddOpenAIClient("embeddings", settings =>
    {
        settings.Endpoint = new Uri(settings.Endpoint!, "v1");
        settings.Key ??= "unused"; // vLLM doesn't require a key unless you start it with --api-key
    })
    .AddEmbeddingGenerator();

// Document extraction: the same vision-language model reads PDF pages as images.
// vLLM accepts images but not PDF files, so middleware renders each PDF page to a PNG first.
builder.Services.AddDocumentExtractionClient(services =>
    new VisionLanguageModelDocumentExtractionClient(
        services.GetRequiredService<IChatClient>(),
        new VisionLanguageModelDocumentExtractionClientOptions
        {
            Prompt = """
                Transcribe all of the text on this page into GitHub-flavored Markdown.
                Use headings for titles, lists for lists, and Markdown tables for tables.
                Reply with the Markdown only. Do not describe the page or add commentary.
                """,
        }))
    .Use(inner => new PdfPageRenderingClient(inner));

// Container images run as a non-root user that can't write to /app, so keep the
// local vector store in the user's data folder instead of next to the binaries.
var vectorStoreDirectory = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "VllmChat"));
var vectorStorePath = Path.Combine(vectorStoreDirectory.FullName, "vector-store.db");
var vectorStoreConnectionString = $"Data Source={vectorStorePath}";
builder.Services.AddSqliteVectorStore(_ => vectorStoreConnectionString);
builder.Services.AddSqliteCollection<Guid, IngestedChunk>(IngestedChunk.CollectionName, vectorStoreConnectionString);
builder.Services.AddSingleton<DataIngestor>();
builder.Services.AddSingleton<SemanticSearch>();
builder.Services.AddKeyedSingleton("ingestion_directory", new DirectoryInfo(Path.Combine(builder.Environment.WebRootPath, "Data")));
builder.Services.AddVLLMResilienceHandler();

var app = builder.Build();

app.MapDefaultEndpoints();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();

app.UseStaticFiles();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
