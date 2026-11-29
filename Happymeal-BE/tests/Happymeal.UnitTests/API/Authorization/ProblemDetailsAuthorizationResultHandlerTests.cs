using Happymeal.API.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;

namespace Happymeal.UnitTests.API.Authorization;

public class ProblemDetailsAuthorizationResultHandlerTests
{
    [Fact]
    public async Task HandleAsync_WhenForbidden_ShouldWriteNotMemberProblemWithoutCallingNext()
    {
        // Arrange
        var services = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();
        var nextCalled = false;
        var sut = new ProblemDetailsAuthorizationResultHandler();

        // Act
        await sut.HandleAsync(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            context,
            new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build(),
            PolicyAuthorizationResult.Forbid());

        // Assert
        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        context.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(
            context.Response.Body,
            cancellationToken: TestContext.Current.CancellationToken);
        body.RootElement.GetProperty("code").GetString().Should().Be("auth.notMember");
        body.RootElement.GetProperty("status").GetInt32().Should().Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task HandleAsync_WhenSucceeded_ShouldCallNext()
    {
        // Arrange
        var context = new DefaultHttpContext();
        var nextCalled = false;
        var sut = new ProblemDetailsAuthorizationResultHandler();

        // Act
        await sut.HandleAsync(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            context,
            new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build(),
            PolicyAuthorizationResult.Success());

        // Assert
        nextCalled.Should().BeTrue();
    }
}
