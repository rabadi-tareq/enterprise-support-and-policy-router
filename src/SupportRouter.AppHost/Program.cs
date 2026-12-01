var builder = DistributedApplication.CreateBuilder(args);

var sql = builder.AddSqlServer("sql")
    .WithLifetime(ContainerLifetime.Persistent);

var supportDb = sql.AddDatabase("supportdb");

// Ollama runs on the host (http://localhost:11434) by default; see the "AI" section in the API's appsettings.json.
builder.AddProject<Projects.SupportRouter_Api>("api")
    .WithReference(supportDb)
    .WaitFor(supportDb)
    .WithExternalHttpEndpoints();

builder.Build().Run();
