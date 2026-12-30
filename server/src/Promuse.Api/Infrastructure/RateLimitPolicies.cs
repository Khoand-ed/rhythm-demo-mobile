namespace Promuse.Api.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>
    /// Applied to the whole /v1/auth group. Two of those endpoints run Argon2 at
    /// 19 MiB per call, so without a limit an attacker can spend the server's
    /// memory budget for the price of an HTTP request - and brute-force a
    /// password while doing it.
    /// </summary>
    public const string Auth = "auth";

    /// <summary>
    /// The one anonymous question every launch asks, answered from the database. Far looser than
    /// <see cref="Auth"/>: a class of testers behind one address opens the game at once.
    /// </summary>
    public const string Content = "content";
}
