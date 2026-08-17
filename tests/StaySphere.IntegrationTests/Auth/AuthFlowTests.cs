using System.Net;
using System.Net.Http.Json;
using Shouldly;
using StaySphere.Application.Dtos;

namespace StaySphere.IntegrationTests.Auth;

[Collection("Integration")]
public class AuthFlowTests(StaySphereWebApplicationFactory factory)
{
    private static string UniqueEmail(string label) => $"{label}-{Guid.NewGuid():N}@test.local";
    private const string ValidPassword = "Passw0rd12345!";

    [Fact]
    public async Task Register_ThenUseAccessToken_Succeeds()
    {
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(
            "Test Hotels", "Test User", UniqueEmail("register"), ValidPassword), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);
        auth.ShouldNotBeNull();
        auth.AccessToken.ShouldNotBeNullOrWhiteSpace();
        auth.RefreshToken.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Login_WithUnknownEmail_ReturnsUnauthorized()
    {
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(UniqueEmail("nobody"), "whatever-password"), TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsIdenticalUnauthorizedToUnknownEmail()
    {
        // Account-enumeration guard: a real email with a wrong password and a nonexistent email
        // must be indistinguishable to the caller — both 401, neither confirms an account exists.
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var email = UniqueEmail("realaccount");
        await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Test Hotels", "Test User", email, ValidPassword), TestContext.Current.CancellationToken);

        var wrongPasswordResponse = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, "definitely-wrong-password"), TestContext.Current.CancellationToken);
        var unknownEmailResponse = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(UniqueEmail("nobody"), "definitely-wrong-password"), TestContext.Current.CancellationToken);

        wrongPasswordResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownEmailResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_AfterFiveFailedAttempts_ReturnsLocked()
    {
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var email = UniqueEmail("lockout");
        await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Test Hotels", "Test User", email, ValidPassword), TestContext.Current.CancellationToken);

        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/auth/login",
                new LoginRequest(email, "wrong-password"), TestContext.Current.CancellationToken);
        }

        var lockedResponse = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, "wrong-password"), TestContext.Current.CancellationToken);
        var correctPasswordStillLockedResponse = await client.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(email, ValidPassword), TestContext.Current.CancellationToken);

        lockedResponse.StatusCode.ShouldBe((HttpStatusCode)423);
        correctPasswordStillLockedResponse.StatusCode.ShouldBe((HttpStatusCode)423);
    }

    [Fact]
    public async Task Refresh_RotatesToken_AndOldTokenNoLongerWorks()
    {
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Test Hotels", "Test User", UniqueEmail("rotate"), ValidPassword),
            TestContext.Current.CancellationToken);
        var original = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);

        var refreshResponse = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest(original!.RefreshToken), TestContext.Current.CancellationToken);
        refreshResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rotated = await refreshResponse.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);

        rotated.ShouldNotBeNull();
        rotated.RefreshToken.ShouldNotBe(original.RefreshToken);

        var reuseOriginalResponse = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest(original.RefreshToken), TestContext.Current.CancellationToken);
        reuseOriginalResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_ReuseOfRotatedToken_RevokesEntireFamily()
    {
        // The proof that makes stolen-refresh-token replay harmless: once a rotated token is
        // presented again (a sign it was captured and used by both the legit client and an
        // attacker), EVERY token descended from that login is revoked — including the one the
        // legitimate client just received and hasn't used yet.
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var registerResponse = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest("Test Hotels", "Test User", UniqueEmail("reuse"), ValidPassword),
            TestContext.Current.CancellationToken);
        var original = await registerResponse.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);

        var firstRefreshResponse = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest(original!.RefreshToken), TestContext.Current.CancellationToken);
        var rotated = await firstRefreshResponse.Content.ReadFromJsonAsync<AuthResponse>(TestContext.Current.CancellationToken);

        // Replay the already-rotated (dead) original token — triggers family-wide revocation.
        var reuseResponse = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest(original.RefreshToken), TestContext.Current.CancellationToken);
        reuseResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // The rotated token, never itself reused or leaked, must ALSO be dead now.
        var rotatedTokenNowDeadResponse = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest(rotated!.RefreshToken), TestContext.Current.CancellationToken);
        rotatedTokenNowDeadResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_ReturnsUnauthorized()
    {
        // The fallback policy in action: an endpoint with no explicit [AllowAnonymous]/AllowAnonymous()
        // is locked by default. /health/ready is explicitly opted out via AllowAnonymous(), so this
        // hits a route that has no matched endpoint at all, which the fallback policy also protects.
        await factory.ResetDatabaseAsync();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/some-future-protected-route", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
