using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pipely.Api.Common;
using Pipely.Domain.Users;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Api.Features.Auth;

public sealed record Credentials(string Email, string Password);

public sealed record SetupStatus(bool Required);

public sealed record CurrentUser(Guid Id, string Email, Role Role);

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");

        auth.MapGet("/setup", async (UserManager<AppUser> users, CancellationToken ct) =>
                new SetupStatus(!await users.Users.AnyAsync(ct)))
            .AllowAnonymous();

        auth.MapPost("/setup", SetupAsync).AllowAnonymous().RequireRateLimiting(Hosting.Hardening.AuthPolicy);
        auth.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(Hosting.Hardening.AuthPolicy);

        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        auth.MapGet("/me", async (ClaimsPrincipal principal, UserManager<AppUser> users) =>
            await users.GetUserAsync(principal) is { } user
                ? Results.Ok(new CurrentUser(user.Id, user.Email!, user.Role))
                : Results.Unauthorized());

        return api;
    }

    /// <summary>Creates the first Admin. Only works while the instance has no users.</summary>
    private static async Task<IResult> SetupAsync(
        Credentials body, UserManager<AppUser> users, SignInManager<AppUser> signIn, TimeProvider clock, CancellationToken ct)
    {
        if (await users.Users.AnyAsync(ct))
        {
            return Problems.Conflict("Setup was already completed.");
        }

        var admin = new AppUser { UserName = body.Email, Email = body.Email, Role = Role.Admin, CreatedAt = clock.GetUtcNow() };
        var result = await users.CreateAsync(admin, body.Password);
        if (!result.Succeeded)
        {
            return Problems.FromIdentity(result);
        }

        await signIn.SignInAsync(admin, isPersistent: true);
        return Results.Created("/api/v1/auth/me", new CurrentUser(admin.Id, admin.Email, admin.Role));
    }

    private static async Task<IResult> LoginAsync(Credentials body, SignInManager<AppUser> signIn)
    {
        var result = await signIn.PasswordSignInAsync(body.Email, body.Password, isPersistent: true, lockoutOnFailure: true);
        return result.Succeeded ? Results.NoContent() : Problems.Unauthorized("Invalid email or password.");
    }
}
