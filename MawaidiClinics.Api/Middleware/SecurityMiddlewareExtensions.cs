namespace MawaidiClinics.Api.Middleware;

public static class SecurityMiddlewareExtensions
{
    public static WebApplication UseMawaidiExceptionHandling(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler(errApp =>
            {
                errApp.Run(async ctx =>
                {
                    ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
                    ctx.Response.ContentType = "application/json; charset=utf-8";
                    await ctx.Response.WriteAsJsonAsync(new
                    {
                        error = "INTERNAL_ERROR",
                        message = "حدث خطأ غير متوقع في الخادم",
                        correlationId = ctx.TraceIdentifier
                    });
                });
            });
            app.UseHsts();
        }

        if (app.Environment.IsProduction())
        {
            app.UseHttpsRedirection();
        }

        return app;
    }

    public static IApplicationBuilder UseMawaidiSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            ctx.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
            ctx.Response.Headers["Content-Security-Policy"] =
                "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: https:; connect-src 'self'; font-src 'self' data:; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";

            var path = ctx.Request.Path.Value ?? string.Empty;
            if (path.StartsWith("/api/v1/auth", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/v1/admin", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/v1/portal", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/v1/patient", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/v1/integration", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("/api/v1/appointments", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
                ctx.Response.Headers["Pragma"] = "no-cache";
            }

            await next();
        });
    }
}
