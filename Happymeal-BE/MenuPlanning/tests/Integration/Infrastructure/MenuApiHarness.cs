using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Happymeal.MenuPlanning.Domain;
using Happymeal.MenuPlanning.Infrastructure.Database;
using Happymeal.Testing;
using Microsoft.EntityFrameworkCore;

namespace Happymeal.MenuPlanning.IntegrationTests.Infrastructure;

/// <summary>A member of a household as its session token states it.</summary>
internal sealed record Member(Guid HouseholdId, int HouseholdSize);

public sealed record PlannedRecipeView(
    Guid Id,
    Guid RecipeId,
    string Name,
    int Servings,
    bool ExceedsHouseholdSize,
    bool RecipeHidden);

public sealed record MealView(string MealType, IReadOnlyList<PlannedRecipeView> PlannedRecipes);

public sealed record DayView(string Day, DateOnly Date, IReadOnlyList<MealView> Meals);

public sealed record WeekView(DateOnly WeekStart, bool IsPast, int HouseholdSize, IReadOnlyList<DayView> Days)
{
    public IReadOnlyList<PlannedRecipeView> Meal(string day, string mealType)
    {
        return Days.Single(item => item.Day == day).Meals.Single(item => item.MealType == mealType).PlannedRecipes;
    }
}

/// <summary>
/// The service against a real database with the real authentication of the service (tokens signed by a fake API), a
/// clock that the test moves, and the means to seed recipe copies as the consumers of the recipe book messages would.
/// </summary>
internal sealed class MenuApiHarness(MenuPlanningDatabaseFixture database, string utcNow = "2026-12-09T10:00:00Z")
    : IAsyncDisposable
{
    private readonly ApiNetwork _network = new();
    private readonly FakeApi _api = new();
    private MenuPlanningService _service = null!;

    public TestClock Clock { get; } = new(utcNow);

    /// <summary>The spans and the logs of the service, as the shared observability setup sends them.</summary>
    public TelemetryCapture Telemetry { get; } = new();

    /// <summary>Monday of the week that <see cref="Clock"/> starts in (Wednesday 2026-12-09 in Madrid).</summary>
    public const string CurrentWeek = "2026-12-07";

    public MenuPlanningService Service => _service;

    public async Task StartAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        await database.MigrateAsync();
        await _api.StartAsync(_network);
        _service = new MenuPlanningService(database.ConnectionString, _network, settings, Clock, Telemetry);
        using var client = _service.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        await _api.DisposeAsync();
    }

    public static Member NewMember(int householdSize = 2)
    {
        return new Member(Guid.CreateVersion7(), householdSize);
    }

    public async Task<Guid> SeedRecipeAsync(Member member, string name, int? servings = 4, bool hidden = false)
    {
        var id = Guid.CreateVersion7();
        await using var context = CreateContext();
        var recipe = Recipe.CreatePublished(id, member.HouseholdId, 1, name, servings);
        if (hidden)
        {
            recipe.ApplyHidden(2);
        }

        context.Recipes.Add(recipe);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return id;
    }

    public async Task HideRecipeAsync(Guid recipeId)
    {
        await using var context = CreateContext();
        var recipe = await context.Recipes.AsTracking().SingleAsync(item => item.Id == recipeId, TestContext.Current.CancellationToken);
        recipe.ApplyHidden(recipe.Version + 1);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async Task RenameRecipeAsync(Guid recipeId, string name)
    {
        await using var context = CreateContext();
        var recipe = await context.Recipes.AsTracking().SingleAsync(item => item.Id == recipeId, TestContext.Current.CancellationToken);
        recipe.ApplyPublished(recipe.Version + 1, name, recipe.Servings);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async Task<int> CountStoredWeeksAsync(Member member)
    {
        await using var context = CreateContext();

        return await context.WeeklyMenus.CountAsync(
            week => week.HouseholdId == member.HouseholdId,
            TestContext.Current.CancellationToken);
    }

    public async Task<HttpResponseMessage> SendAsync(
        Member? member,
        HttpMethod method,
        string url,
        object? body = null,
        string? rawBody = null,
        int? tokenHouseholdSize = null,
        bool omitHouseholdSize = false,
        Action<HttpRequestMessage>? customize = null)
    {
        using var client = _service.CreateClient();
        using var request = new HttpRequestMessage(method, url);
        if (member is not null)
        {
            var size = omitHouseholdSize ? (int?)null : tokenHouseholdSize ?? member.HouseholdSize;
            var token = _api.CreateToken(size, member.HouseholdId);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (rawBody is not null)
        {
            request.Content = new StringContent(rawBody, System.Text.Encoding.UTF8, "application/json");
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        customize?.Invoke(request);

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public Task<HttpResponseMessage> GetWeekResponseAsync(Member? member, string weekStart)
    {
        return SendAsync(member, HttpMethod.Get, $"/api/menus/{weekStart}");
    }

    public async Task<WeekView> GetWeekAsync(Member member, string weekStart = "2026-12-07")
    {
        using var response = await GetWeekResponseAsync(member, weekStart);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<WeekView>(JsonSerializerOptions.Web, TestContext.Current.CancellationToken))!;
    }

    public static string MealUrl(string weekStart, string day, string mealType)
    {
        return $"/api/menus/{weekStart}/days/{day}/meals/{mealType}/recipes";
    }

    public Task<HttpResponseMessage> AddResponseAsync(
        Member member,
        Guid recipeId,
        int? servings = null,
        string weekStart = "2026-12-07",
        string day = "monday",
        string mealType = "lunch")
    {
        object body = servings is null ? new { recipeId } : new { recipeId, servings };

        return SendAsync(member, HttpMethod.Post, MealUrl(weekStart, day, mealType), body);
    }

    /// <summary>Adds a recipe and expects it to be created.</summary>
    public async Task<PlannedRecipeView> AddAsync(
        Member member,
        Guid recipeId,
        int? servings = null,
        string weekStart = "2026-12-07",
        string day = "monday",
        string mealType = "lunch")
    {
        using var response = await AddResponseAsync(member, recipeId, servings, weekStart, day, mealType);
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<PlannedRecipeView>(JsonSerializerOptions.Web, TestContext.Current.CancellationToken))!;
    }

    public Task<HttpResponseMessage> ChangeServingsResponseAsync(
        Member member,
        Guid plannedRecipeId,
        object body,
        string weekStart = "2026-12-07",
        string day = "monday",
        string mealType = "lunch")
    {
        return SendAsync(member, HttpMethod.Put, $"{MealUrl(weekStart, day, mealType)}/{plannedRecipeId}", body);
    }

    public Task<HttpResponseMessage> ReplaceResponseAsync(
        Member member,
        Guid plannedRecipeId,
        object body,
        string weekStart = "2026-12-07",
        string day = "monday",
        string mealType = "lunch")
    {
        return SendAsync(member, HttpMethod.Put, $"{MealUrl(weekStart, day, mealType)}/{plannedRecipeId}/recipe", body);
    }

    public Task<HttpResponseMessage> RemoveResponseAsync(
        Member member,
        Guid plannedRecipeId,
        string weekStart = "2026-12-07",
        string day = "monday",
        string mealType = "lunch")
    {
        return SendAsync(member, HttpMethod.Delete, $"{MealUrl(weekStart, day, mealType)}/{plannedRecipeId}");
    }

    public static async Task<JsonObject> ReadProblemAsync(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken))!;
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        return (await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web, TestContext.Current.CancellationToken))!;
    }

    private MenuPlanningDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MenuPlanningDbContext>().UseNpgsql(database.ConnectionString).Options;

        return new MenuPlanningDbContext(options);
    }
}
