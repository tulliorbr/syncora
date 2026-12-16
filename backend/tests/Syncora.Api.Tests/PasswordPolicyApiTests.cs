using System.Net;
using Shouldly;
using Syncora.Api.Tests.Infrastructure;

namespace Syncora.Api.Tests;

/// <summary>FR-AUTH-003 / BR-AUTH-003: the server enforces the password policy even when the SPA is bypassed.</summary>
[Collection(ApiCollection.Name)]
public sealed class PasswordPolicyApiTests(SyncoraFactory factory)
{
    private async Task<System.Text.Json.Nodes.JsonNode> SignupAsync(TestUser client, string password, HttpStatusCode expect)
    {
        await client.EnsureXsrfAsync();
        return await client.PostAsync("/api/auth/signup", new { displayName = "Weak", email = $"{Guid.NewGuid():N}@test.dev", password }, expect);
    }

    [Theory]
    [InlineData("short1A!", "caracteres")]
    [InlineData("alllowercase12!", "maiúscula")]
    [InlineData("ALLUPPERCASE12!", "minúscula")]
    [InlineData("OnlyOneDigit1!", "números")]
    [InlineData("NoSpecial12345", "especial")]
    public async Task Signup_rejects_a_password_that_breaks_a_rule(string password, string expectedFragment)
    {
        await using var client = new TestUser(factory);
        var problem = await SignupAsync(client, password, HttpStatusCode.UnprocessableEntity);
        problem["code"]!.GetValue<string>().ShouldBe("VALIDATION_FAILED");
        var messages = problem["errors"]!["password"]!.AsArray().Select(m => m!.GetValue<string>()).ToList();
        messages.ShouldContain(m => m.Contains(expectedFragment));
    }

    [Fact]
    public async Task Signup_rejects_a_common_password_even_if_it_meets_the_rules()
    {
        await using var client = new TestUser(factory);
        var problem = await SignupAsync(client, "Senha@123456", HttpStatusCode.UnprocessableEntity);
        problem["errors"]!["password"]!.ToJsonString().ShouldContain("comum");
    }

    [Fact]
    public async Task Password_change_applies_the_same_policy()
    {
        await using var user = await new TestUser(factory).SignupAsync();
        var problem = await user.PostAsync("/api/me/password", new { currentPassword = user.Password, newPassword = "weakpassword" }, HttpStatusCode.UnprocessableEntity);
        problem["errors"]!["newPassword"]!.AsArray().Count.ShouldBeGreaterThanOrEqualTo(3); // upper, digits, special
        await user.PostAsync("/api/me/password", new { currentPassword = user.Password, newPassword = "Novo segredo 77#" }, HttpStatusCode.NoContent);
    }
}
