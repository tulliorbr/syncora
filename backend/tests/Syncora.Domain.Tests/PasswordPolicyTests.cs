using Shouldly;
using Syncora.Domain;
using Xunit;

namespace Syncora.Domain.Tests;

// BR-AUTH-003 / FR-AUTH-003. The same table lives in frontend/src/lib/passwordPolicy.test.ts.
public class PasswordPolicyTests
{
    [Theory]
    [InlineData("Demo@12345")]
    [InlineData("Correct horse 42!")]
    [InlineData("Ção-Paulo-2026")]
    public void Accepts_passwords_meeting_every_rule(string password) => PasswordPolicy.Check(password).ShouldBeEmpty();

    [Theory]
    [InlineData("Ab1!x2", "PasswordTooShort")]
    [InlineData("demo@12345", "PasswordRequiresUpper")]
    [InlineData("DEMO@12345", "PasswordRequiresLower")]
    [InlineData("Demo@abcde1", "PasswordRequiresDigit")]
    [InlineData("Demo123456", "PasswordRequiresSpecial")]
    [InlineData("Demo 123456", "PasswordRequiresSpecial")] // whitespace is not special
    public void Rejects_each_missing_rule(string password, string code) =>
        PasswordPolicy.Check(password).Select(v => v.Code).ShouldBe([code]);

    [Fact]
    public void Reports_every_violation_at_once()
    {
        PasswordPolicy.Check("").Select(v => v.Code).ShouldBe(
            ["PasswordTooShort", "PasswordRequiresUpper", "PasswordRequiresLower", "PasswordRequiresDigit", "PasswordRequiresSpecial"]);
        PasswordPolicy.Check(new string('a', 129) + "A1!2").ShouldContain(v => v.Code == "PasswordTooLong");
    }
}
