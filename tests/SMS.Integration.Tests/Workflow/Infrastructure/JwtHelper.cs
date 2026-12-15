using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace SMS.Integration.Tests.Workflow.Infrastructure;

internal static class JwtHelper
{
    internal static string GenerateToken(int userId, string secret)
    {
        var key         = new SymmetricSecurityKey(Encoding.ASCII.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            // The lifecycle tests drive the raw submit / cancel / reissue API, which needs WORKFLOW_ADMIN.
            claims: [new Claim("sub", userId.ToString()), new Claim("permission", "WORKFLOW_ADMIN")],
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
