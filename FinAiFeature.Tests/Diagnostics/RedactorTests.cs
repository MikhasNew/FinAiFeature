using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using EfcToXamarinAndroid.Core.Diagnostics;
using FluentAssertions;
using Xunit;

namespace FinAiFeature.Tests.Diagnostics;

public class RedactorTests
{
    [Fact]
    public void DiagnosticMode_KeepsFinancialFields()
    {
        var redactor = new Redactor(PrivacyMode.Diagnostic);
        var record = new LogRecord
        {
            Message = "Payment processed",
            Context = new Dictionary<string, object?>
            {
                ["amount"] = 1234.56m,
                ["sum"] = 99,
                ["mcc"] = 5411,
                ["bank"] = "Test Bank"
            }
        };

        var result = redactor.Apply(record);

        result.Context!["amount"].Should().Be(1234.56m);
        result.Context["sum"].Should().Be(99);
        result.Context["mcc"].Should().Be(5411);
        result.Context["bank"].Should().Be("Test Bank");
    }

    [Fact]
    public void StrictMode_RemovesFinancialFields()
    {
        var redactor = new Redactor(PrivacyMode.Strict);
        var record = new LogRecord
        {
            Message = "Payment processed",
            Context = new Dictionary<string, object?>
            {
                ["amount"] = 1234.56m,
                ["sum"] = 99,
                ["mcc"] = 5411,
                ["bank"] = "Test Bank"
            }
        };

        var result = redactor.Apply(record);

        result.Context!["amount"].Should().Be(Redactor.Placeholder);
        result.Context["sum"].Should().Be(Redactor.Placeholder);
        result.Context["mcc"].Should().Be(Redactor.Placeholder);
        result.Context["bank"].Should().Be(Redactor.Placeholder);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("access_token")]
    [InlineData("refreshToken")]
    [InlineData("client_secret")]
    [InlineData("email")]
    [InlineData("phone")]
    [InlineData("cardNumber")]
    [InlineData("iban")]
    public void CredentialsAndPiiKeys_AreAlwaysRedacted(string key)
    {
        foreach (var mode in new[] { PrivacyMode.Diagnostic, PrivacyMode.Strict })
        {
            var redactor = new Redactor(mode);
            var record = new LogRecord
            {
                Message = "test",
                Context = new Dictionary<string, object?> { [key] = "secret-value" }
            };

            var result = redactor.Apply(record);

            result.Context![key].Should().Be(Redactor.Placeholder);
        }
    }

    [Fact]
    public void RedactText_RemovesEmailsCardsPhonesAndIbans()
    {
        var redactor = new Redactor();
        const string text =
            "user@example.com card 4111 1111 1111 1111 phone +7 (999) 123-45-67 iban DE89 3704 0044 0532 0130 00";

        var result = redactor.RedactText(text);

        result.Should().NotContain("user@example.com");
        result.Should().NotContain("4111 1111 1111 1111");
        result.Should().NotContain("+7 (999) 123-45-67");
        result.Should().NotContain("DE89 3704 0044 0532 0130 00");
        result.Should().Contain(Redactor.Placeholder);
    }

    [Fact]
    public void RedactText_DoesNotDestroyIsoDates()
    {
        var redactor = new Redactor();
        const string text = "Started 2026-11-30 12:34:56 and finished 2026-12-01";

        var result = redactor.RedactText(text);

        result.Should().Be(text);
    }

    [Fact]
    public void RedactText_RemovesQuotedJsonSecrets()
    {
        var redactor = new Redactor();
        var result = redactor.RedactText("{\"token\":\"abc-secret-123\",\"password\":\"hunter2-secret\"}");

        result.Should().NotContain("abc-secret-123");
        result.Should().NotContain("hunter2-secret");
    }

    [Theory]
    [InlineData("cvv=123")]
    [InlineData("cvc: 456")]
    [InlineData("\"pin\":\"7890\"")]
    [InlineData("otp=4321")]
    [InlineData("\"jwt\":\"eyJhbGciOi.test\"")]
    public void RedactText_RemovesCvvPinOtpJwtSecrets(string text)
    {
        var redactor = new Redactor();
        var result = redactor.RedactText(text);

        result.Should().Contain(Redactor.Placeholder);
        result.Should().NotContain("123");
        result.Should().NotContain("456");
        result.Should().NotContain("7890");
        result.Should().NotContain("4321");
        result.Should().NotContain("eyJhbGciOi.test");
    }

    [Fact]
    public void RedactDictionary_RemovesCvvPinOtpJwtKeys()
    {
        var redactor = new Redactor();
        var record = new LogRecord
        {
            Message = "test",
            Context = new Dictionary<string, object?>
            {
                ["cvv"] = "123",
                ["cvc"] = "456",
                ["pin"] = "7890",
                ["otp"] = "4321",
                ["jwt"] = "token-value",
                ["note"] = "keep me"
            }
        };

        var result = redactor.Apply(record);

        result.Context!["cvv"].Should().Be(Redactor.Placeholder);
        result.Context["cvc"].Should().Be(Redactor.Placeholder);
        result.Context["pin"].Should().Be(Redactor.Placeholder);
        result.Context["otp"].Should().Be(Redactor.Placeholder);
        result.Context["jwt"].Should().Be(Redactor.Placeholder);
        result.Context["note"].Should().Be("keep me");
    }

    [Fact]
    public void RedactText_RemovesLowercaseIbanAndSpacedAmex()
    {
        var redactor = new Redactor();
        var result = redactor.RedactText("iban de89 3704 0044 0532 0130 00 card 3782 822463 10005");

        result.Should().NotContain("de89");
        result.Should().NotContain("3782 822463 10005");
        result.Should().Contain(Redactor.Placeholder);
    }

    [Theory]
    [InlineData("diagnostic", PrivacyMode.Diagnostic)]
    [InlineData("DIAGNOSTIC", PrivacyMode.Diagnostic)]
    [InlineData("strict", PrivacyMode.Strict)]
    [InlineData("weird-unknown", PrivacyMode.Strict)]
    [InlineData(null, PrivacyMode.Strict)]
    [InlineData("", PrivacyMode.Strict)]
    public void Settings_UnknownPrivacyMode_FallsBackToStrict(string? mode, PrivacyMode expected)
    {
        new DiagnosticsSettings { PrivacyMode = mode! }.ToPrivacyMode().Should().Be(expected);
    }

    [Fact]
    public void RedactText_RemovesBearerAndOAuthTokens()
    {
        var redactor = new Redactor();
        const string text =
            "Authorization: Bearer abc.def.ghi and https://example.test/cb?code=secret-code&state=1";

        var result = redactor.RedactText(text);

        result.Should().NotContain("abc.def.ghi");
        result.Should().NotContain("secret-code");
        result.Should().Contain("Authorization: " + Redactor.Placeholder);
    }

    [Fact]
    public void RedactJson_CleansNestedDiagnosticDataUsingCurrentPrivacyMode()
    {
        const string json =
            "{\"screen\":\"/settings?access_token=test-token&user=user@example.com\",\"breadcrumbs\":[{\"data\":{\"amount\":123,\"password\":\"synthetic-secret\"}}]}";

        var redactor = new Redactor(PrivacyMode.Strict);

        var result = redactor.RedactJson(json);

        result.Should().NotContain("test-token");
        result.Should().NotContain("user@example.com");
        result.Should().NotContain("synthetic-secret");
        result.Should().Contain($"\"amount\": \"{Redactor.Placeholder}\"");
    }

    [Fact]
    public void RedactJson_PreservesBoundedRecentLogArrays()
    {
        var json = "{\"recentLogs\":[" +
                   string.Join(",", Enumerable.Repeat("{\"level\":\"Error\"}", 75)) +
                   "]}";

        using var document = JsonDocument.Parse(new Redactor().RedactJson(json));

        document.RootElement.GetProperty("recentLogs").GetArrayLength().Should().Be(75);
    }

    [Fact]
    public void Apply_RedactsNestedContextAndExceptionMessages()
    {
        var redactor = new Redactor();
        var record = new LogRecord
        {
            Message = "Failed for user@example.com",
            Exception = new ExceptionInfo
            {
                Type = "System.Exception",
                Message = "token=abc123",
                Inner = new ExceptionInfo
                {
                    Type = "System.InvalidOperationException",
                    Message = "phone +7 999 123 45 67"
                }
            },
            Context = new Dictionary<string, object?>
            {
                ["nested"] = new Dictionary<string, object?>
                {
                    ["password"] = "p@ss",
                    ["note"] = "mail me at a@b.co"
                }
            }
        };

        var result = redactor.Apply(record);

        result.Message.Should().NotContain("user@example.com");
        result.Exception!.Message.Should().NotContain("abc123");
        result.Exception.Inner!.Message.Should().NotContain("+7 999 123 45 67");

        var nested = (Dictionary<string, object?>)result.Context!["nested"]!;
        nested["password"].Should().Be(Redactor.Placeholder);
        nested["note"].Should().Be("mail me at " + Redactor.Placeholder);
    }
}
