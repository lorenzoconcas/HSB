namespace HSB.Components.Attributes;

/// <summary>
/// The route reads its request body as it arrives, from <see cref="Request.BodyStream"/>, instead of receiving it whole.
/// Middleware, authentication and the other checks run before the body is received, so an upload can be refused without
/// downloading it. <see cref="Request.Body"/> and <see cref="Request.RawBody"/> are not available on these requests, and
/// multipart bodies are not parsed.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class StreamBody : Attribute
{
    /// <summary>Largest body this route accepts, in bytes; 0 (default) uses <see cref="HttpOptions.MaxBodySizeBytes"/>.</summary>
    public long MaxBytes { get; set; }
}
