using Happymeal.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace Happymeal.Infrastructure.Authentication;

internal sealed class JwtRefreshTokenSettings(IOptions<JwtOptions> options) : IRefreshTokenSettings
{
    public TimeSpan Lifetime => TimeSpan.FromDays(options.Value.RefreshTokenDays);
}
