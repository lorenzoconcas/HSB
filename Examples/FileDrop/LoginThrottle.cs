using System.Collections.Concurrent;
using HSB;
using HSB.Constants;

namespace FileDrop;

/// <summary>Marks the routes where somebody could try one password after another.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ThrottledAttribute : Attribute;

/// <summary>
/// A middleware that allows each client address a few calls per minute to the <see cref="ThrottledAttribute"/> routes.
/// HSB's own rate limiter (<c>config.Security.RateLimit</c>) counts every request of the server instead.
/// </summary>
public static class LoginThrottle
{
    public static RequestMiddleware Create(int attemptsPerMinute)
    {
        var attempts = new ConcurrentDictionary<string, (long Minute, int Count)>();

        return async (context, next) =>
        {
            if (context.Handler?.IsDefined(typeof(ThrottledAttribute), false) == true)
            {
                var minute = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute;
                var now = attempts.AddOrUpdate(context.Request.ClientIp, (minute, 1),
                    (_, last) => last.Minute == minute ? (minute, last.Count + 1) : (minute, 1));

                if (now.Count > attemptsPerMinute)
                {
                    context.Response.Json(new {error = "too many attempts, try again in a minute"}, HttpCodes.TOO_MANY_REQUESTS);
                    return; // not calling next() ends the request here
                }
            }

            await next();
        };
    }
}
