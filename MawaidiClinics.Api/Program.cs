using MawaidiClinics.Api.Configuration;
using MawaidiClinics.Api.Data;
using MawaidiClinics.Api.Json;
using MawaidiClinics.Api.Middleware;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "MawaidiClinics.Api", Version = "v1" });
    c.CustomSchemaIds(type => type.FullName?.Replace("+", "."));
});

builder.Services.AddMawaidiForwardedHeaders(builder.Configuration);
builder.Services.AddMawaidiAuthenticationAndAuthorization(builder.Configuration);
builder.Services.AddMawaidiRateLimiting(builder.Configuration);
builder.Services.AddMawaidiPersistenceAndServices(builder.Configuration, builder.Environment);
builder.Services.AddMawaidiCors(builder.Configuration, builder.Environment);

var app = builder.Build();

await app.InitializeMawaidiDatabaseAsync();

app.UseMawaidiExceptionHandling();
app.UseForwardedHeaders();
app.UseMawaidiSecurityHeaders();

app.MapGet("/api/v1/health/db", async (AppDbContext db, CancellationToken ct) =>
{
    var canConnect = await db.Database.CanConnectAsync(ct);
    return canConnect
        ? Results.Ok(new { status = "healthy" })
        : Results.Json(new { status = "unhealthy" }, statusCode: StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();
app.UseCors("MawaidiCors");
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var ext = Path.GetExtension(ctx.File.Name);
        if (ext.Equals(".html", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".js", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".css", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers["Pragma"] = "no-cache";
            ctx.Context.Response.Headers["Expires"] = "0";
        }
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program
{
}
