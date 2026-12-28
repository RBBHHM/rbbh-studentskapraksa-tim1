using System.Net.Mail;

namespace RBBH.ConnectedParties.BL.Services;

public sealed class EmailSettings
{
    public string From { get; set; } = "";
    public string SendEmailWithHtmlBodyUrl { get; set; } = "";

    public bool IsConfiguredFor()
    {
        return MailAddress.TryCreate(From, out var sender) && sender.Address == From &&
            Uri.TryCreate(SendEmailWithHtmlBodyUrl, UriKind.Absolute, out var endpoint) &&
            (endpoint.Scheme == Uri.UriSchemeHttps ||
                endpoint.Scheme == Uri.UriSchemeHttp && endpoint.Host.EndsWith(".rbbh", StringComparison.OrdinalIgnoreCase)) &&
            endpoint.UserInfo.Length == 0 && endpoint.Query.Length == 0 && endpoint.Fragment.Length == 0;
    }
}
