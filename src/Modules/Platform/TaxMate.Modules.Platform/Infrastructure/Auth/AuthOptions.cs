namespace TaxMate.Modules.Platform.Infrastructure.Auth;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string JwtKey { get; set; } = "";
    public int JwtExpiresDays { get; set; } = 7;
}
