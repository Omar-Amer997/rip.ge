using System.Net;
using System.Net.Http.Json;

namespace rip.ge.Api.Tests.Security.Controller;

public class AuthenticationControllerTests(ApiWebApplicationFactory factory)
    : ControllerTestsBase(factory), IClassFixture<ApiWebApplicationFactory>
{
    [Fact]
    public async Task SignUp_ReturnsSuccess()
    {
        var request = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };

        var response = await Client.PostAsJsonAsync("/api/authentication/signup", request);

        response.EnsureSuccessStatusCode();
    }
    
    [Fact]
    public async Task SignUp_ReturnsConflict_WhenDuplicateUsername()
    {
        var request = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };

        await Client.PostAsJsonAsync("/api/authentication/signup", request);

        request = new
        {
            email = "differentuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };

        var response = await Client.PostAsJsonAsync("/api/authentication/signup", request);
        
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
    
    [Fact]
    public async Task SignUp_ReturnsConflict_WhenDuplicateEmail()
    {
        var request = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };

        await Client.PostAsJsonAsync("/api/authentication/signup", request);

        request = new
        {
            email = "testuser@rip.ge",
            userName = "differentuser",
            password = "testPass1234!",
            name = "Test User"
        };

        var response = await Client.PostAsJsonAsync("/api/authentication/signup", request);
        
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_ReturnsSuccess()
    {
        var signupRequest = new
        {
            email = "signinuser@rip.ge",
            userName = "signinuser",
            password = "signinPass1234!",
            name = "Signin User"
        };

        await Client.PostAsJsonAsync("/api/authentication/signup", signupRequest);

        var signinRequest = new
        {
            email = "signinuser@rip.ge",
            password = "signinPass1234!"
        };

        var response = await Client.PostAsJsonAsync("/api/authentication/signin", signinRequest);

        response.EnsureSuccessStatusCode();
    }
    
    [Fact]
    public async Task? SignIn_ReturnsUnauthorized_WhenInvalidPassword()
    {
        var signupRequest = new
        {
            email = "signinuser@rip.ge",
            userName = "signinuser",
            password = "signinPass1234!",
            name = "Signin User"
        };

        await Client.PostAsJsonAsync("/api/authentication/signup", signupRequest);

        var signinRequest = new
        {
            email = "signinuser@rip.ge",
            password = "differentPass1234!"
        };

        var response = await Client.PostAsJsonAsync("/api/authentication/signin", signinRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
