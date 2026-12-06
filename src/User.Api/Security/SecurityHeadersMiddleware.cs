namespace User.Api.Security;

public static class SecurityHeadersMiddleware
{
    /// <summary>
    /// Adds the baseline hardening headers the API promises on every response.
    /// The API only serves JSON and private image bytes, so the policy can deny
    /// everything a browser would otherwise load or frame.
    /// </summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var headers = context.Response.Headers;
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";

            await next();
        });
}
