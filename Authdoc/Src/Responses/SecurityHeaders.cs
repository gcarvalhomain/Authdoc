namespace Authdoc.Responses;

// Headers that tell the browser to be strict with this site, on every response.
public static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
    {
        return app.Use((context, next) =>
        {
            // Added when the response starts, so a response written again by the
            // exception handler (which clears the headers) still gets them.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                // Use the Content-Type that the server sends; never guess it from the bytes.
                headers.XContentTypeOptions = "nosniff";
                // Never send this site's URLs (they hold document ids) to other sites.
                headers["Referrer-Policy"] = "no-referrer";
                // No other site may show this one inside a frame (clickjacking).
                // X-Frame-Options does the same for older browsers.
                headers.ContentSecurityPolicy = "frame-ancestors 'none'";
                headers.XFrameOptions = "DENY";
                return Task.CompletedTask;
            });

            return next(context);
        });
    }
}
