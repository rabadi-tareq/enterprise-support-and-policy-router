using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using SupportRouter.Agents.Configuration;
using SupportRouter.Api;
using SupportRouter.Knowledge;
using SupportRouter.Orchestration;
using SupportRouter.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

if (string.Equals(builder.Configuration["Persistence:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase))
{
    // Docker-free dev mode: `Persistence__Provider=Sqlite dotnet run --project src/SupportRouter.Api`
    var sqlite = builder.Configuration.GetConnectionString("supportdb") ?? "Data Source=supportrouter.db";
    builder.Services.AddDbContext<SupportDbContext>(o => o.UseSqlite(sqlite));
}
else
{
    builder.AddSqlServerDbContext<SupportDbContext>("supportdb");
}

builder.Services
    .AddSupportAi(builder.Configuration)
    .AddSupportKnowledge()
    .AddSupportPersistence()
    .AddSupportAgents()
    .AddSupportOrchestration();

builder.Services.AddHostedService<StartupInitializer>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
}

app.MapDefaultEndpoints();
app.MapSupportEndpoints();

app.Run();

public partial class Program;

