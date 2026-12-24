namespace NihomeBackend.Models.DTOs.Requests.Auth;

public class RefreshRequest
{
    // Browsers send the HttpOnly cookie instead; other clients send the token here.
    public string? RefreshToken { get; set; }
}
