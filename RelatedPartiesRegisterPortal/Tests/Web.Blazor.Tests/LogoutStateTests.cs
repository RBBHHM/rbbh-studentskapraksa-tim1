using Microsoft.AspNetCore.Authentication;

namespace Web.Blazor.Tests;

public sealed class LogoutStateTests
{
    [Fact]
    public void RequestOnlyTokenHintIsNotSerializedIntoLogoutState()
    {
        var properties = new AuthenticationProperties { RedirectUri = "/app" };
        var hint = new string('x', 8000);
        properties.SetParameter("rbi:id_token_hint", hint);
        var serialized = PropertiesSerializer.Default.Serialize(properties);
        Assert.True(serialized.Length < 1024);
        var restored = PropertiesSerializer.Default.Deserialize(serialized);
        Assert.NotNull(restored);
        Assert.Equal("/app", restored.RedirectUri);
        Assert.Null(restored.GetParameter<string>("rbi:id_token_hint"));
        Assert.Equal(hint, properties.GetParameter<string>("rbi:id_token_hint"));
    }
}
