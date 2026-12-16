using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using IntegrationTests.Tests.Users;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;

namespace IntegrationTests.Tests.LegalEntity;

public sealed class BankReferenceSqlTests : IAsyncLifetime
{
    private ConnectedPartiesDbContext _db = null!;
    private BankReferenceOptions _options = null!;
    private IConfiguration _configuration = null!;
    public async Task InitializeAsync()
    {
        var baseConnection = Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable);
        if (string.IsNullOrEmpty(baseConnection)) return;
        var connection = new SqlConnectionStringBuilder(baseConnection) { InitialCatalog = "RBBH_BANK_ADAPTER_" + Guid.NewGuid().ToString("N") };
        _db = new(new DbContextOptionsBuilder<ConnectedPartiesDbContext>().UseSqlServer(connection.ConnectionString).Options);
        await _db.Database.EnsureCreatedAsync();
        await _db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE FixtureCustomers (Tax varchar(13),Matbroj varchar(50),Name nvarchar(200) COLLATE Latin1_General_100_CS_AS);
            CREATE TABLE FixtureGroups (Number varchar(50),Name nvarchar(200) COLLATE Latin1_General_100_CS_AS);
            INSERT FixtureCustomers VALUES ('1234567890123','001',N'Customer Mixed Case'),('2222222222222','002',N'Literal % sign');
            INSERT FixtureGroups VALUES ('123',N'Group Mixed Case'),('124',N'Second'),('125',N'Third');
            """);
        _options = new()
        {
            Enabled = true,
            ServerName = connection.DataSource,
            Database = connection.InitialCatalog,
            Customers = new() { Table = "dbo.FixtureCustomers", Columns = new() { TaxNumber = "Tax", RegistrationNumber = "Matbroj", Name = "Name" } },
            Gcc = new() { Table = "dbo.FixtureGroups", Columns = new() { Number = "Number", Name = "Name" } }
        };
        _configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:IntegratedSecurity"] = connection.IntegratedSecurity.ToString(),
            ["Database:User"] = connection.UserID,
            ["Database:Password"] = connection.Password,
            ["ASPNETCORE_ENVIRONMENT"] = connection.TrustServerCertificate ? "Development" : "Production"
        }).Build();
    }

    private SqlBankReferenceSource Source() =>
        new(Options.Create(_options), _configuration, NullLogger<SqlBankReferenceSource>.Instance);

    [SqlServerFact]
    public async Task RealParameterizedQuerySupportsCaseInsensitiveSearchLiteralWildcardsAndPaging()
    {
        var customers = await Source().Customers("mixed case", 1, 20, default); Assert.Single(customers.Items); Assert.Equal("001", customers.Items[0].Matbroj);
        var literal = await Source().Customers("%", 1, 20, default); Assert.Single(literal.Items); Assert.Equal("2222222222222", literal.Items[0].TaxNumber);
        var page = await Source().Groups(null, 2, 2, default); Assert.Equal(3, page.Total); Assert.Single(page.Items); Assert.Equal("125", page.Items[0].Number);
        Assert.Empty((await Source().Customers("' OR 1=1;--", 1, 20, default)).Items);
    }
    [SqlServerFact]
    public async Task GccSearchPaginatesDistinctNumberAndNamePairs()
    {
        await _db.Database.ExecuteSqlRawAsync("""
            INSERT FixtureGroups VALUES
                ('001436', N'GROUP VOKEL'), ('001436', N' GROUP VOKEL '), ('001436', N'GROUP VOKEL'),
                ('001437', N'GROUP VOKEL');
            """);

        var source = Source();
        var first = await source.Groups("vokel", 1, 1, default);
        var second = await source.Groups("vokel", 2, 1, default);
        var beyondLast = await source.Groups("vokel", 3, 1, default);
        Assert.Equal(2, first.Total);
        Assert.Equal(new BankGroup("001436", "GROUP VOKEL"), Assert.Single(first.Items));
        Assert.Equal(new BankGroup("001437", "GROUP VOKEL"), Assert.Single(second.Items));
        Assert.Equal(2, beyondLast.Total);
        Assert.Empty(beyondLast.Items);
    }
    [SqlServerFact]
    public async Task ExactLookupsAcceptRepeatedMappedValuesAndPreserveLeadingZeros()
    {
        await _db.Database.ExecuteSqlRawAsync("""
            INSERT FixtureCustomers VALUES ('1234567890123','001',N' Customer Mixed Case '), ('1234567890123','001',N'Customer Mixed Case');
            INSERT FixtureGroups VALUES ('000004',N'Fixture group'), ('000004',N' Fixture group '), ('4',N'Other group');
            """);

        var source = Source();
        var expectedCustomer = new BankCustomer("1234567890123", "001", "Customer Mixed Case");
        Assert.Equal(expectedCustomer, await source.Customer("001", true, default));
        Assert.Equal(expectedCustomer, await source.Customer("1234567890123", false, default));
        Assert.Equal(new BankGroup("000004", "Fixture group"), await source.Group("000004", default));
        Assert.Equal(new BankGroup("4", "Other group"), await source.Group("4", default));

        await _db.Database.ExecuteSqlRawAsync("INSERT FixtureCustomers VALUES ('9876543210123','001',N'Another customer')");
        Assert.Equal("bank_reference.ambiguous",
            (await Assert.ThrowsAsync<BusinessRuleException>(() => source.Customer("001", true, default))).Code);
    }
    [SqlServerFact]
    public async Task ExactGccLookupRejectsAmbiguousSourceAndUnsafeIdentifierConfiguration()
    {
        Assert.Equal("Group Mixed Case", (await Source().Group("123", default))!.Name);
        await _db.Database.ExecuteSqlRawAsync("INSERT FixtureGroups VALUES ('123',N'Conflicting group')");
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Group("123", default))).Status);
        _options.Gcc.Table = "FixtureGroups; DROP TABLE FixtureCustomers";
        Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Group("123", default))).Status);
        await using var command = _db.Database.GetDbConnection().CreateCommand(); command.CommandText = "SELECT COUNT(*) FROM FixtureCustomers";
        await command.Connection!.OpenAsync(); Assert.Equal(2, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }
    [SqlServerFact]
    public async Task MissingMappingAndUnconfiguredSourceFailSafelyRatherThanSupplyingFakeValues()
    {
        _options.Customers.Columns.TaxNumber = "";
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Customers(null, 1, 20, default)); Assert.Equal(503, error.Status); Assert.DoesNotContain(_options.ServerName, error.Message);
        _options.Enabled = false; Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Groups(null, 1, 20, default))).Status);
    }
    [SqlServerFact]
    public async Task SuggestionsUseLegacyPagingRespectLiteralWildcardsAndLimitResults()
    {
        await _db.Database.ExecuteSqlRawAsync("INSERT FixtureCustomers VALUES ('1111111111111','1001',N'Earlier 001')");
        var source = Source();
        var page = await source.SuggestCustomers("001", 1, default);
        Assert.Equal("1001", Assert.Single(page.Items).Matbroj);
        Assert.Equal(1, page.Total);
        Assert.Equal("001", (await source.Customers("001", 2, 1, default)).Items.Single().Matbroj);
        Assert.Equal("002", Assert.Single((await source.SuggestCustomers("%", 20, default)).Items).Matbroj);
        Assert.Equal(2, (await source.Customers("001", 1, 1, default)).Total);
        var groups = await source.Groups(null, 1, 2, default);
        Assert.Equal(3, groups.Total);
        Assert.Equal(2, groups.Items.Count);
    }

    [SqlServerFact]
    public async Task LegalImportLookupIncludesInactiveMatchesAndExcludesUnrelatedRecords()
    {
        var historical = new RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity
        { Name = "Historical fixture", FbaId = "000001", IsResident = false, IsActive = false, BasisOfConnection = "VL", CreatedBy = "fixture" };
        var unrelated = new RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity
        { Name = "Unrelated fixture", FbaId = "000002", IsResident = false, IsActive = true, BasisOfConnection = "VL", CreatedBy = "fixture" };
        _db.LegalEntities.AddRange(historical, unrelated);
        await _db.SaveChangesAsync();
        var source = _db.LegalEntities.IgnoreQueryFilters().AsNoTracking();
        var matches = await LegalEntityService.ImportIdentifierLookup(source, [], ["000001"]).ToListAsync();
        Assert.Equal(historical.Id, Assert.Single(matches).Id);
        Assert.False(matches[0].IsActive);
        Assert.Empty(await LegalEntityService.ImportIdentifierLookup(source, [], []).ToListAsync());
        Assert.Equal(2, await LegalEntityService.ImportIdentifierLookup(source, [], ["non-ascii-ž"]).CountAsync());
    }

    public async Task DisposeAsync() { if (_db is not null) { await _db.Database.EnsureDeletedAsync(); await _db.DisposeAsync(); } }
}
