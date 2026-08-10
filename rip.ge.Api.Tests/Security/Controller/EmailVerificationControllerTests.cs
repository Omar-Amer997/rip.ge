using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using rip.ge.Api.Security.Models.Responses;

namespace rip.ge.Api.Tests.Security.Controller;

public class EmailVerificationControllerTests(ApiWebApplicationFactory factory)
    : ControllerTestsBase(factory), IClassFixture<ApiWebApplicationFactory>
{
    [Fact]
    public async Task VerifyEmail_ReturnsSuccess()
    {
        var request = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };
        await Client.PostAsJsonAsync("/api/authentication/signup", request);

        var record = VerificationTokenSenderStub.GetRecord(request.email)!.Value;
        var response = await Client.PostAsync(
            $"/api/email-verification/verify?userId={record.userId}&token={Uri.EscapeDataString(record.token)}",
            null);

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task VerifyEmail_ReturnsBadRequest_WhenInvalidToken()
    {
        var request = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };
        await Client.PostAsJsonAsync("/api/authentication/signup", request);

        var record = VerificationTokenSenderStub.GetRecord(request.email)!.Value;
        var response = await Client.PostAsync(
            $"/api/email-verification/verify?userId={record.userId}&token=invalidToken",
            null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
    
    [Fact]
    public async Task ResendVerificationEmail_ReturnsSuccess()
    {
        var signUpRequest = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };
        await Client.PostAsJsonAsync("/api/authentication/signup", signUpRequest);

        var signInResponse = await Client.PostAsJsonAsync("/api/authentication/signin", signUpRequest);
        var jwtToken = (await signInResponse.Content.ReadFromJsonAsync<SignInResponse>())!.Token;
        
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwtToken);
        var response = await Client.PostAsync("/api/email-verification/resend", null);

        response.EnsureSuccessStatusCode();
        Assert.Equal(2, VerificationTokenSenderStub.GetCount(signUpRequest.email));
    }

    [Fact]
    public async Task ResendVerificationEmail_ReturnsConflict_WhenEmailVerified()
    {
        var signUpRequest = new
        {
            email = "testuser@rip.ge",
            userName = "testuser",
            password = "testPass1234!",
            name = "Test User"
        };
        await Client.PostAsJsonAsync("/api/authentication/signup", signUpRequest);

        var record = VerificationTokenSenderStub.GetRecord(signUpRequest.email)!.Value;
        await Client.PostAsync(
            $"/api/email-verification/verify?userId={record.userId}&token={Uri.EscapeDataString(record.token)}",
            null);
        
        var signInResponse = await Client.PostAsJsonAsync("/api/authentication/signin", signUpRequest);
        var jwtToken = (await signInResponse.Content.ReadFromJsonAsync<SignInResponse>())!.Token;
        
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwtToken);
        var response = await Client.PostAsync("/api/email-verification/resend", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, VerificationTokenSenderStub.GetCount(signUpRequest.email));
    }
}
