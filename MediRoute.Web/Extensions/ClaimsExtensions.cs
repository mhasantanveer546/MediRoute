using System.Security.Claims;

namespace MediRoute.Web.Extensions;

public static class ClaimsExtensions
{
    public static int GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(value, out var id) ? id : throw new InvalidOperationException("Not signed in.");
    }
}
