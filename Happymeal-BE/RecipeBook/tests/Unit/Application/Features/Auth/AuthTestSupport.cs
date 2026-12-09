using Happymeal.Application.Common.Interfaces;
using Happymeal.Common.Results;
using Happymeal.Domain;
using Happymeal.Domain.Params;

namespace Happymeal.UnitTests.Application.Features.Auth;

/// <summary>Shared fakes and setup for the session handler tests.</summary>
internal sealed class AuthTestSupport
{
    public static readonly DateTimeOffset Now = new(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(90);

    public FakeTimeProvider TimeProvider { get; } = new(Now);
    public InMemoryRefreshTokenRepository RefreshTokens { get; } = new();
    public IHouseholdMemberRepository Members { get; } = Substitute.For<IHouseholdMemberRepository>();
    public IAccessTokenIssuer AccessTokenIssuer { get; } = Substitute.For<IAccessTokenIssuer>();
    public IRefreshTokenSettings RefreshTokenSettings { get; } = Substitute.For<IRefreshTokenSettings>();
    public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();

    public AuthTestSupport()
    {
        RefreshTokenSettings.Lifetime.Returns(RefreshLifetime);
        AccessTokenIssuer.Issue(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<int>())
            .Returns(call => new AccessToken("access-token", Now.AddMinutes(15)));
        Members.CountByHouseholdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(3);
        UnitOfWork.RefreshTokenRepository.Returns(RefreshTokens);
        UnitOfWork.TrySaveEntitiesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(true));
    }

    public HouseholdMember AddMember(string email = "ana@example.com")
    {
        var member = HouseholdMember.Create(Guid.CreateVersion7(), Happymeal.Domain.Household.DefaultId, new HouseholdMemberParams(email)).Value;
        Members.GetByEmailAsync(email, Arg.Any<CancellationToken>()).Returns(member);
        Members.GetByIdAsync(member.Id, Arg.Any<CancellationToken>()).Returns(member);
        return member;
    }

    public RefreshToken AddRefreshToken(
        string rawToken,
        Guid memberId,
        string? displayName = "Ana",
        TimeSpan? lifetime = null)
    {
        var token = RefreshToken.Issue(
            Guid.CreateVersion7(),
            memberId,
            Happymeal.Application.Features.Auth.RefreshTokenSecret.Hash(rawToken),
            displayName,
            Now.Add(lifetime ?? RefreshLifetime));
        RefreshTokens.Add(token);
        return token;
    }
}

internal sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class InMemoryRefreshTokenRepository : IRefreshTokenRepository
{
    private readonly List<RefreshToken> _tokens = [];

    public IReadOnlyList<RefreshToken> Tokens => _tokens;

    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_tokens.FirstOrDefault(token => token.TokenHash == tokenHash));
    }

    public void Add(RefreshToken refreshToken)
    {
        _tokens.Add(refreshToken);
    }
}
