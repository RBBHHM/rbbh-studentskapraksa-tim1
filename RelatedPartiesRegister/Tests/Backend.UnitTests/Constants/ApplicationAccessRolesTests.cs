using RBBH.ConnectedParties.Helpers.Constants;

namespace UnitTests.Constants;

public class ApplicationAccessRolesTests
{
    [Fact]
    public void All_ContainsUniqueBootstrapRoles()
    {
        Assert.Equal(ApplicationAccessRoles.All.Length, ApplicationAccessRoles.All.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(
            ["FL", "PL", "kapital", "limiti", "admin", "HR", "IT_ADMIN", "gost"],
            ApplicationAccessRoles.All);
    }
}
