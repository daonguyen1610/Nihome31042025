namespace NihomeBackend.Models.DTOs.Responses;

public sealed record TwoFactorChallengeResponse(
    string TwoFactor, string Challenge, string? Secret = null, string? QrCode = null);
