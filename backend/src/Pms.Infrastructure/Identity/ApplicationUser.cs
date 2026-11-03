using Microsoft.AspNetCore.Identity;

namespace Pms.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    /// <summary>True after HR creates the account or resets the password; the user must change it before using the app.</summary>
    public bool MustChangePassword { get; set; }
}
