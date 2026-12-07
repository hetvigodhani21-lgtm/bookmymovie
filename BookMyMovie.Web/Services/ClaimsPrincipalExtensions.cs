using System.Security.Claims;

namespace BookMyMovie.Web.Services;

public static class ClaimsPrincipalExtensions
{
    public static string? GetUserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>For actions behind [Authorize], where a missing id would be a programming error.</summary>
    public static string GetRequiredUserId(this ClaimsPrincipal user) =>
        user.GetUserId() ?? throw new InvalidOperationException("The current user is not signed in.");
}
