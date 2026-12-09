using Happymeal.API.Dtos;
using Happymeal.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Happymeal.IntegrationTests.Recipes;

public class IngredientRecognitionEndpointsTests(HappymealApiFactory factory) : TestBase(factory)
{
    private const string RecognitionRoute = "api/recipes/ingredients/recognition";

    private const string TwoLines = "200 g de harina\n2-3 dientes de ajo";

    private const string RecognizerAnswer = """
        {"lines":[
          {"text":"200 g de harina","quantity":200.0,"unit":"g","name":"harina","remark":null,"mark":null},
          {"text":"2-3 dientes de ajo","quantity":null,"unit":"diente","name":"ajo","remark":null,"mark":"range"}
        ]}
        """;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public override async ValueTask InitializeAsync()
    {
        Factory.Recognizer.Stop();
        await base.InitializeAsync();
    }

    public override ValueTask DisposeAsync()
    {
        Factory.Recognizer.Stop();
        return base.DisposeAsync();
    }

    private Task<HttpResponseMessage> RecognizeAsync(string? text)
    {
        return Client.PostAsJsonAsync(RecognitionRoute, new RecognizeIngredientsRequestDto(text), CancellationToken);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        return await response.Content.ReadFromJsonAsync<JsonElement>(CancellationToken);
    }

    private static async Task<JsonElement> AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await ReadJsonAsync(response);
        body.GetProperty("code").GetString().Should().Be(code);
        body.GetProperty("status").GetInt32().Should().Be((int)status);
        return body;
    }

    [Fact]
    public async Task RecognizeAsync_WhenRecognizerAnswers_ShouldReturnItsLinesAndStoreNothing()
    {
        // Arrange
        Factory.Recognizer.Answer(RecognizerAnswer);

        // Act
        var response = await RecognizeAsync(TwoLines);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadJsonAsync(response);
        var expected = JsonSerializer.Deserialize<JsonElement>(RecognizerAnswer);
        JsonElement.DeepEquals(body, expected).Should().BeTrue($"the response was {body}");
        var sent = Factory.Recognizer.ReceivedBodies.Should().ContainSingle().Subject;
        JsonSerializer.Deserialize<JsonElement>(sent).GetProperty("text").GetString().Should().Be(TwoLines);
        (await QueryAsync(db => db.Recipes.CountAsync(CancellationToken))).Should().Be(0);
        (await QueryAsync(db => db.OutboxMessages.CountAsync(CancellationToken))).Should().Be(0);
    }

    [Fact]
    public async Task RecognizeAsync_WhenRecognizerIsStopped_ShouldReturnUnavailableAndRecipesStillWork()
    {
        // Act
        var response = await RecognizeAsync(TwoLines);
        var recipesResponse = await Client.GetAsync("api/recipes", CancellationToken);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "recognition.unavailable");
        recipesResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task RecognizeAsync_WhenRecognizerIsSlow_ShouldReturnUnavailable()
    {
        // Arrange
        Factory.Recognizer.Hang();

        // Act
        var response = await RecognizeAsync(TwoLines);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "recognition.unavailable");
    }

    [Theory]
    [InlineData("""{"lines":[]}""", HttpStatusCode.OK)]
    [InlineData("not json", HttpStatusCode.OK)]
    [InlineData(RecognizerAnswer, HttpStatusCode.InternalServerError)]
    public async Task RecognizeAsync_WhenRecognizerAnswerIsNotUsable_ShouldReturnUnavailable(
        string answer,
        HttpStatusCode status)
    {
        // Arrange
        Factory.Recognizer.Answer(answer, status);

        // Act
        var response = await RecognizeAsync(TwoLines);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "recognition.unavailable");
    }

    [Theory]
    [InlineData(null, 0, "validation.required", null)]
    [InlineData(" \n ", 1, "validation.required", null)]
    [InlineData("sal\n", 101, "validation.maxItems", 100)]
    [InlineData("a", 20_001, "validation.maxLength", 20_000)]
    public async Task RecognizeAsync_WhenTextBreaksALimit_ShouldReturnValidationErrorWithoutCallingTheRecognizer(
        string? fragment,
        int repetitions,
        string expectedCode,
        int? expectedMax)
    {
        // Arrange
        var text = fragment is null ? null : string.Concat(Enumerable.Repeat(fragment, repetitions));

        // Act
        var response = await RecognizeAsync(text);

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.failed");
        var failure = problem
            .GetProperty("validationErrors")
            .GetProperty("text")
            .EnumerateArray()
            .Single();
        failure.GetProperty("code").GetString().Should().Be(expectedCode);
        var parameters = failure.GetProperty("parameters").EnumerateObject()
            .ToDictionary(parameter => parameter.Name, parameter => parameter.Value.GetInt32());
        parameters.Should().BeEquivalentTo(expectedMax is null
            ? []
            : new Dictionary<string, int> { ["max"] = expectedMax.Value });
        Factory.Recognizer.ReceivedBodies.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized, "auth.unauthenticated")]
    [InlineData("stranger@example.com", HttpStatusCode.Forbidden, "auth.notMember")]
    public async Task RecognizeAsync_WhenCallerIsNotAHouseholdMember_ShouldBeRejectedWithoutCallingTheRecognizer(
        string? email,
        HttpStatusCode status,
        string expectedCode)
    {
        // Arrange
        Factory.Recognizer.Answer(RecognizerAnswer);
        if (email is null)
        {
            Client.DefaultRequestHeaders.Authorization = null;
        }
        else
        {
            Authenticate(Client, email);
        }

        // Act
        var response = await RecognizeAsync(TwoLines);

        // Assert
        await AssertProblemAsync(response, status, expectedCode);
        Factory.Recognizer.ReceivedBodies.Should().BeEmpty();
    }
}
