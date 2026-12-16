using RBBH.ConnectedParties.BL.Services;

namespace UnitTests.Operations;

public sealed class EmailConfigurationTests
{
    [Fact]
    public void MissingMailTransportIsNeverConfigured() =>
        Assert.False(new EmailSettings().IsConfiguredFor());

    [Theory]
    [InlineData("https://mail.example.test/send", true)]
    [InlineData("http://mail.test.rbbh/api/Email/SendEmailWithHtmlBody", true)]
    [InlineData("http://mail.example.test/send", false)]
    [InlineData("https://user:secret@mail.example.test/send", false)]
    [InlineData("", false)]
    public void MailTransportRequiresOnlySenderAndApprovedEndpoint(string endpoint, bool expected)
    {
        var settings = new EmailSettings { From = "outbox@example.test", SendEmailWithHtmlBodyUrl = endpoint };
        Assert.Equal(expected, settings.IsConfiguredFor());
        settings.From = "";
        Assert.False(settings.IsConfiguredFor());
    }
}
