using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FastEndpoints;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TaxMate.Modules.Platform.Infrastructure.Auth;

namespace TaxMate.Modules.Platform.Endpoints.Auth;

public sealed class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}

public sealed class LoginResponse
{
    public string Token { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class LoginEndpoint : Endpoint<LoginRequest, LoginResponse>
{
    private readonly AuthOptions _auth;

    public LoginEndpoint(IOptions<AuthOptions> auth) => _auth = auth.Value;

    public override void Configure()
    {
        Post("login");
        Group<AuthGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(LoginRequest req, CancellationToken ct)
    {
        if (!CredentialsMatch(req.Username, req.Password))
        {
            await SendUnauthorizedAsync(ct);
            return;
        }

        var days = Math.Clamp(_auth.JwtExpiresDays <= 0 ? 7 : _auth.JwtExpiresDays, 1, 7);
        var expiresAt = DateTimeOffset.UtcNow.AddDays(days);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_auth.JwtKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, "taxmate"),
                new Claim(JwtRegisteredClaimNames.UniqueName, _auth.Username)
            ],
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        await SendAsync(new LoginResponse
        {
            Token = new JwtSecurityTokenHandler().WriteToken(token),
            ExpiresAt = expiresAt
        }, cancellation: ct);
    }

    private bool CredentialsMatch(string? username, string? password)
    {
        if (string.IsNullOrWhiteSpace(_auth.Username) || string.IsNullOrWhiteSpace(_auth.Password))
            return false;

        return FixedEquals(username, _auth.Username) && FixedEquals(password, _auth.Password);
    }

    private static bool FixedEquals(string? left, string right)
    {
        var leftHash = SHA256.HashData(Encoding.UTF8.GetBytes(left ?? ""));
        var rightHash = SHA256.HashData(Encoding.UTF8.GetBytes(right));
        return CryptographicOperations.FixedTimeEquals(leftHash, rightHash);
    }
}
