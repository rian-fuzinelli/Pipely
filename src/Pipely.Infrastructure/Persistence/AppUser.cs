using Microsoft.AspNetCore.Identity;
using Pipely.Domain.Users;

namespace Pipely.Infrastructure.Persistence;

/// <summary>Identity user with a single application role (Admin/Editor/Viewer).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    public Role Role { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
