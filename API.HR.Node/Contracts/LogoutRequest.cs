namespace API.HR.Node.Contracts;

/// <summary>Body of POST /api/auth/logout (P0-04). The refresh token is optional when an access token is sent.</summary>
public sealed record LogoutRequest(
    string? RefreshToken);
