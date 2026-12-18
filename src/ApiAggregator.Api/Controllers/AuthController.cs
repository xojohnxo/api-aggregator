using ApiAggregator.Api.Auth;
using ApiAggregator.Api.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Api.Controllers;

public sealed record LoginRequest(string Username, string Password);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(ITokenService tokens, IOptions<JwtOptions> options) : ControllerBase
{
    /// <summary>Exchanges the demo credentials for a JWT bearer token.</summary>
    [HttpPost("token")]
    public IActionResult Token([FromBody] LoginRequest request)
    {
        var o = options.Value;
        if (request.Username != o.DemoUsername || request.Password != o.DemoPassword)
            return Unauthorized(new { error = "Invalid credentials" });
        return Ok(new { accessToken = tokens.CreateToken(request.Username), expiresInMinutes = o.ExpiryMinutes });
    }
}
