using Happymeal.API.Dtos;
using Happymeal.Application.Features.Auth.Commands.ExchangeGoogleToken;
using Happymeal.Application.Features.Auth.Commands.RefreshSession;
using Happymeal.Application.Features.Auth.Commands.SignOut;

namespace Happymeal.API.Mappers;

public static class AuthMapper
{
    public static ExchangeGoogleTokenFeature.Command MapToCommand(GoogleSignInRequestDto request)
    {
        return new ExchangeGoogleTokenFeature.Command(IdToken: request.IdToken);
    }

    public static RefreshSessionFeature.Command MapToCommand(RefreshSessionRequestDto request)
    {
        return new RefreshSessionFeature.Command(RefreshToken: request.RefreshToken);
    }

    public static SignOutFeature.Command MapToCommand(SignOutRequestDto request)
    {
        return new SignOutFeature.Command(RefreshToken: request.RefreshToken);
    }
}
