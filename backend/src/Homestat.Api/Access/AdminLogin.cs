using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Access;

public record LoginRequest(string? Username, string? Password);

public record Session(string Username);

public static class AdminLogin
{
    /// <summary>Puts the whole API behind one admin login, whose credential comes from Admin:Username (default "admin")
    /// and Admin:Password. Endpoints are closed unless they opt out with AllowAnonymous.</summary>
    public static IHostApplicationBuilder AddAdminLogin(this IHostApplicationBuilder builder, bool requireCredential)
    {
        var username = builder.Configuration["Admin:Username"] is { Length: > 0 } configured ? configured : "admin";
        var password = builder.Configuration["Admin:Password"];
        if (requireCredential && string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Admin:Password is not set; the dashboard has no login without it.");
        builder.Services.AddSingleton(new AdminCredential(username, password ?? ""));

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(o =>
            {
                o.Cookie.Name = "homestat-session";
                o.Cookie.HttpOnly = true;
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                o.Cookie.SameSite = SameSiteMode.Strict;
                o.ExpireTimeSpan = TimeSpan.FromDays(30);
                o.SlidingExpiration = true;
                // Tests move the app's clock weeks ahead, which would otherwise end the session mid-test.
                o.TimeProvider = TimeProvider.System;
                // An API answers 401, not a redirect to a login page: the dashboard shows its own.
                o.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                o.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        return builder;
    }

    public static IEndpointRouteBuilder MapAdminLoginEndpoints(this IEndpointRouteBuilder app)
    {
        var access = app.MapGroup("/api").WithTags("Access");

        access.MapPost("/login", async Task<Results<NoContent, UnauthorizedHttpResult>> (LoginRequest request, AdminCredential admin, HttpContext http) =>
            {
                if (!admin.Matches(request.Username, request.Password))
                    return TypedResults.Unauthorized();
                var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, admin.Username)], CookieAuthenticationDefaults.AuthenticationScheme);
                await http.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
                return TypedResults.NoContent();
            })
            .Produces(StatusCodes.Status401Unauthorized)
            .AllowAnonymous()
            .WithName("LogIn")
            .WithSummary("Logs in as the admin. The session is an HTTP-only cookie, sent only over HTTPS (or to localhost).");

        access.MapPost("/logout", async (HttpContext http) =>
            {
                await http.SignOutAsync();
                return TypedResults.NoContent();
            })
            .AllowAnonymous()
            .WithName("LogOut")
            .WithSummary("Ends the session.");

        access.MapGet("/session", (ClaimsPrincipal user) => new Session(user.Identity!.Name!))
            .WithName("GetSession")
            .WithSummary("Says who is logged in; 401 when nobody is. Every other API call, and the event stream, also answer 401 then.")
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }
}

public sealed class AdminCredential(string username, string password)
{
    public string Username => username;

    // Compares hashes in fixed time, so the time taken says nothing about how much of a guess was right.
    public bool Matches(string? candidateUsername, string? candidatePassword) =>
        password.Length > 0
        & Same(candidateUsername ?? "", username)
        & Same(candidatePassword ?? "", password);

    private static bool Same(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(a)), SHA256.HashData(Encoding.UTF8.GetBytes(b)));
}
