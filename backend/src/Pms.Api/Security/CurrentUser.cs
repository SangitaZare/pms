using System.Security.Claims;
using Pms.Application.Common;
using Pms.Domain.Common;

namespace Pms.Api.Security;

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public string UserId => Principal?.FindFirstValue("sub")
        ?? throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");

    public int EmployeeId => int.TryParse(Principal?.FindFirstValue(PmsClaims.EmployeeId), out var id)
        ? id
        : throw new UnauthorizedAppException("Your session has expired. Please sign in again.", "session_expired");

    public string Role => Principal?.FindFirstValue("role") ?? Roles.Employee;

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;
}
