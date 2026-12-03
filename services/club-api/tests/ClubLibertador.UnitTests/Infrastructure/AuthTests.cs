using System.Security.Claims;
using ClubLibertador.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.Tokens;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class AuthTests
{
    [Fact]
    public void ConfigureJwt_PinsRs256IssuerAudienceAndSkew()
    {
        var jwt = new JwtBearerOptions();

        AuthRegistration.ConfigureJwt(jwt, new Auth0Options { Domain = "tenant.example.auth0.com", Audience = "https://api.example" });

        Assert.Equal("https://tenant.example.auth0.com/", jwt.Authority);
        Assert.Equal("https://api.example", jwt.Audience);
        Assert.Equal([SecurityAlgorithms.RsaSha256], jwt.TokenValidationParameters.ValidAlgorithms);
        Assert.Equal(TimeSpan.FromSeconds(30), jwt.TokenValidationParameters.ClockSkew);
        Assert.True(jwt.TokenValidationParameters.ValidateIssuer);
        Assert.True(jwt.TokenValidationParameters.ValidateAudience);
        Assert.True(jwt.TokenValidationParameters.ValidateLifetime);
        Assert.False(jwt.MapInboundClaims);
    }

    [Fact]
    public void CurrentUser_Authenticated_ExposesTheSubject()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "auth0|42")], "Bearer")),
        };

        var user = new HttpCurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.True(user.IsAuthenticated);
        Assert.Equal("auth0|42", user.AuthSubject);
    }

    [Fact]
    public void CurrentUser_Anonymous_HasNoSubject()
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "forged")])) };

        var user = new HttpCurrentUser(new HttpContextAccessor { HttpContext = context });

        Assert.False(user.IsAuthenticated);
        Assert.Null(user.AuthSubject);
    }

    [Fact]
    public void AnonymousEndpoints_EachHasAReasonAndAPolicy() =>
        Assert.All(AnonymousEndpoints.All, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Reason));
            Assert.False(string.IsNullOrWhiteSpace(e.RateLimitPolicy));
        });
}
