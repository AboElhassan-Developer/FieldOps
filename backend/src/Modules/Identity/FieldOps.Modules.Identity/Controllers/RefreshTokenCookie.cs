using FieldOps.Modules.Identity.Application.Authentication;
using FieldOps.SharedKernel.Web;
using Microsoft.AspNetCore.Http;

namespace FieldOps.Modules.Identity.Controllers;

/// <summary>
/// The refresh token travels only in this cookie: not readable by scripts (HttpOnly), HTTPS only (Secure),
/// never sent by other sites (SameSite=Strict) and only to the authentication endpoints (Path).
/// </summary>
internal static class RefreshTokenCookie
{
    public const string Name = "refresh_token";
    public const string Path = "/" + ApiRoutes.V1 + "/auth";

    public static string? Read(HttpRequest request) => request.Cookies[Name];

    public static void Write(HttpResponse response, IssuedRefreshToken token) =>
        response.Cookies.Append(Name, token.Value, CreateOptions(token.ExpiresAt));

    public static void Delete(HttpResponse response) => response.Cookies.Delete(Name, CreateOptions(expires: null));

    private static CookieOptions CreateOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = Path,
        Expires = expires,
        IsEssential = true,
    };
}
