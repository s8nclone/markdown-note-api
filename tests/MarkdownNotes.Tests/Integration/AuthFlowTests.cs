using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MarkdownNotes.Api.Dtos.Auth;

namespace MarkdownNotes.Tests.Integration;

public sealed class AuthFlowTests : IAsyncLifetime
{
    private readonly CustomWebApplicationFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task AuthLifecycle_RegisterDuplicateLoginMeRefreshReuseDetectionAndLogout()
    {
        // Password intentionally has no uppercase character (per confirmed Identity policy)
        var registerRequest = new RegisterRequest
        {
            Email = "alice@example.com",
            Password = "password1!",
            DisplayName = "Alice"
        };

        // 1. Register returns 201 Created with user profile + token pair
        var registerResponse = await _client.PostAsJsonAsync("/api/auth/register", registerRequest);
        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        var registered = await registerResponse.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registered);
        Assert.Equal("alice@example.com", registered.User.Email);
        Assert.Equal("Alice", registered.User.DisplayName);
        Assert.False(string.IsNullOrWhiteSpace(registered.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(registered.RefreshToken));

        // 2. Duplicate email rejected with 409 Conflict
        var duplicateResponse = await _client.PostAsJsonAsync("/api/auth/register", registerRequest);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        // 3. Login with wrong password fails with 401
        var badLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "alice@example.com",
            Password = "wrongpassword1!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, badLoginResponse.StatusCode);

        // 4. Login with valid credentials returns new token pair
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "alice@example.com",
            Password = "password1!"
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var loginTokens = await loginResponse.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(loginTokens);

        // 5. Access protected /api/auth/me with Bearer token
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", loginTokens.AccessToken);

        var meResponse = await _client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var me = await meResponse.Content.ReadFromJsonAsync<UserProfileResponse>();
        Assert.NotNull(me);
        Assert.Equal("alice@example.com", me.Email);
        Assert.Equal("Alice", me.DisplayName);

        // 6. Refresh rotates refresh token
        var refreshResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = loginTokens.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);

        var rotatedTokens = await refreshResponse.Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(rotatedTokens);
        Assert.NotEqual(loginTokens.RefreshToken, rotatedTokens.RefreshToken);

        // 7. Replaying old refresh token returns 401 AND triggers reuse protection (revoking rotated token)
        var replayResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = loginTokens.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replayResponse.StatusCode);

        var compromisedCheckResponse = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = rotatedTokens.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, compromisedCheckResponse.StatusCode);

        // 8. Re-login and logout revokes refresh token
        var relogin = await (await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "alice@example.com",
            Password = "password1!"
        })).Content.ReadFromJsonAsync<AuthTokenResponse>();
        Assert.NotNull(relogin);

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", relogin.AccessToken);

        var logoutResponse = await _client.PostAsJsonAsync("/api/auth/logout", new LogoutRequest
        {
            RefreshToken = relogin.RefreshToken
        });
        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);

        var refreshAfterLogout = await _client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest
        {
            RefreshToken = relogin.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterLogout.StatusCode);
    }
}
