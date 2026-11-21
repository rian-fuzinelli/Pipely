using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Pipely.Api.Common;
using Pipely.Domain.Users;
using Pipely.Infrastructure.Identity;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Api.Features.Users;

public sealed record UserDto(Guid Id, string Email, Role Role, DateTimeOffset CreatedAt);

public sealed record CreateUser(string Email, string Password, Role Role);

public sealed record UpdateUserRole(Role Role);

public static class UserEndpoints
{
    public static RouteGroupBuilder MapUsers(this RouteGroupBuilder api)
    {
        var users = api.MapGroup("/users").WithTags("Users").RequireAuthorization(Policies.Admin);

        users.MapGet("/", async (UserManager<AppUser> manager, CancellationToken ct) =>
            await manager.Users
                .OrderBy(u => u.Email)
                .Select(u => new UserDto(u.Id, u.Email!, u.Role, u.CreatedAt))
                .ToListAsync(ct));

        users.MapPost("/", async (CreateUser body, UserManager<AppUser> manager, TimeProvider clock) =>
        {
            var user = new AppUser { UserName = body.Email, Email = body.Email, Role = body.Role, CreatedAt = clock.GetUtcNow() };
            var result = await manager.CreateAsync(user, body.Password);
            return result.Succeeded
                ? Results.Created($"/api/v1/users/{user.Id}", new UserDto(user.Id, user.Email, user.Role, user.CreatedAt))
                : Problems.FromIdentity(result);
        });

        users.MapPut("/{id:guid}/role", async (Guid id, UpdateUserRole body, ClaimsPrincipal me, UserManager<AppUser> manager) =>
        {
            if (await manager.FindByIdAsync(id.ToString()) is not { } user)
            {
                return Problems.NotFound();
            }

            if (IsSelf(me, manager, user) && body.Role != Role.Admin)
            {
                return Problems.Conflict("Admins cannot demote themselves.");
            }

            user.Role = body.Role;
            await manager.UpdateAsync(user);
            await manager.UpdateSecurityStampAsync(user); // invalidates existing cookies with the old role
            return Results.NoContent();
        });

        users.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal me, UserManager<AppUser> manager) =>
        {
            if (await manager.FindByIdAsync(id.ToString()) is not { } user)
            {
                return Problems.NotFound();
            }

            if (IsSelf(me, manager, user))
            {
                return Problems.Conflict("Admins cannot delete themselves.");
            }

            await manager.DeleteAsync(user);
            return Results.NoContent();
        });

        return api;
    }

    private static bool IsSelf(ClaimsPrincipal me, UserManager<AppUser> manager, AppUser user) =>
        manager.GetUserId(me) == user.Id.ToString();
}
