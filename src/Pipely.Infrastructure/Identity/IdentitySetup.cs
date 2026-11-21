using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pipely.Domain.Users;
using Pipely.Infrastructure.Persistence;

namespace Pipely.Infrastructure.Identity;

public static class Policies
{
    public const string Read = "pipely.read";
    public const string Edit = "pipely.edit";
    public const string Admin = "pipely.admin";
}

public static class IdentitySetup
{
    public static IServiceCollection AddPipelyIdentity(this IServiceCollection services)
    {
        services
            .AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
            })
            .AddEntityFrameworkStores<PipelyDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<RoleClaimsPrincipalFactory>();

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();

        // An API answers 401/403; it never redirects to a login page.
        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "pipely.auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict;
            o.SlidingExpiration = true;
            o.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; },
                OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; },
            };
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Read, p => p.RequireRole(nameof(Role.Viewer), nameof(Role.Editor), nameof(Role.Admin)))
            .AddPolicy(Policies.Edit, p => p.RequireRole(nameof(Role.Editor), nameof(Role.Admin)))
            .AddPolicy(Policies.Admin, p => p.RequireRole(nameof(Role.Admin)))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }
}

/// <summary>Turns the single <see cref="AppUser.Role"/> column into a role claim.</summary>
internal sealed class RoleClaimsPrincipalFactory(UserManager<AppUser> userManager, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(userManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));
        return identity;
    }
}
