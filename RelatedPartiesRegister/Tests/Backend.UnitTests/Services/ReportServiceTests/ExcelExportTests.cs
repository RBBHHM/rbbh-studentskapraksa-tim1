using System.Diagnostics;
using System.Text.Json;
using ClosedXML.Excel;
using FluentAssertions;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Entities.Limiti;
using RBBH.ConnectedParties.DL.Entities.Report;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;
using LegalEntityEntity = RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using RBBH.ConnectedParties.Helpers.Constants;
using Moq;
using UnitTests.Mocks.DB;

namespace UnitTests.Services.ReportServiceTests
{
    /// <summary>
    /// Testiranje Excel izvoza.
    /// Ovaj fajl:
    ///   - Export po matičnom broju / poreznom broju / FBA ID-u (ExportClientByIdAsync)
    ///   - Export svih klijenata (ExportAllClientsWithLimitsAsync)
    ///   - Tačnost podataka u Excel fajlu (čitanje generisanog .xlsx preko ClosedXML)
    ///   - Ispravnost filtera (identifikator, case-insensitive, samo aktivni, match po pravnom licu)
    ///   - Performanse exporta sa većim brojem zapisa
    ///
    /// Kolone u Excelu (RegistryExcelExporter — header red = 1, podaci od reda 2):
    ///   1 Naziv | 2 Rezidentnost | 3 FBA ID | 4 Porezni broj | 5 Matični broj | 6 Matbroj |
    ///   7 Tip limita | 8 Odobreni limit | 9 Maksimalna očekivana utilizacija |
    ///   10 Rok očekivane utilizacije | 11 Komentar | 12 Regulatorni kapital | 13 Osnovni kapital
    /// </summary>
    public class ExcelExportTests
    {
        [Fact]
        public async Task MonthlyFinrepExportUsesSavedGrossComponentsAndRegistryMatbroj()
        {
            using var db = InMemoryContextFactory.Create();
            var entity = NewEntity("Finance fixture", maticni: "0000123");
            db.LegalEntities.Add(entity);
            await db.SaveChangesAsync();
            db.Limiti.Add(NewLimit(entity.Id));
            db.Capitals.Add(new Capital
            {
                CapitalDate = new DateTime(2026, 9, 1), ValidTill = new DateTime(2026, 9, 30),
                RegulatoryCapital = 1500m, CoreCapital = 1000m, CreatedBy = "fixture"
            });
            await db.SaveChangesAsync();
            var finance = new Mock<IFinanceMonthlySource>();
            finance.SetupGet(source => source.Enabled).Returns(true);
            finance.Setup(source => source.Read(2026, 9,
                    It.Is<IReadOnlyCollection<string>>(keys => keys.SequenceEqual(new[] { "0000123" })),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new FinanceExposure("0000123", 107m, 23m) });
            var service = new ReportService(db, Mock.Of<ILogger<ReportService>>(), finance: finance.Object);

            var report = await service.GenerateMonthlyReportAsync(2026, 9, "fixture");
            using var stream = new MemoryStream(await service.ExportGeneratedReportAsync(report.Id));
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet(1);

            Assert.Equal(130m, report.TotalExposure);
            Assert.Equal("Regulatorno izvještavanje", sheet.Cell("C3").GetString());
            Assert.Equal(130m, sheet.Cell("C4").GetValue<decimal>());
            Assert.Equal("0000123", sheet.Cell("H4").GetString());
            Assert.Equal(107m, sheet.Cell("I4").GetValue<decimal>());
            Assert.Equal(23m, sheet.Cell("J4").GetValue<decimal>());
            finance.Verify(source => source.Read(2026, 9, It.IsAny<IReadOnlyCollection<string>>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DailyFinanceExportUsesSavedPartyAmountsAndChecksRegistryPermissions()
        {
        using var language = RBBH.ConnectedParties.Localization.BackendMessages.Use(RBBH.ConnectedParties.Localization.BackendMessages.All);
            using var db = InMemoryContextFactory.Create();
            var report = new Report
            {
                ReportType = "DAILY",
                ReportDate = new DateTime(2026, 12, 2),
                DataSource = "finance.daily.analitika",
                DataSnapshot = """
                    {
                      "Date": "2026-12-02T00:00:00",
                      "RegistryClients": 1,
                      "Parties": [
                        { "Type": "PL", "Customer": "0000123", "Name": "Finance fixture", "Party": "0000042", "Balance": 107, "OffBalance": 23, "Wcv": 12 },
                        { "Type": "PL", "Customer": "0000123", "Name": "Finance fixture", "Party": "0000043", "Balance": 17, "OffBalance": 3, "Wcv": null }
                      ]
                    }
                    """
            };
            db.Reports.Add(report);
            await db.SaveChangesAsync();

            var actor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
            var authorization = new Mock<IAuthorizationService>();
            authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), null,
                ApplicationPolicies.LegalPersonsRead)).ReturnsAsync(AuthorizationResult.Success());
            authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), null,
                ApplicationPolicies.PhysicalPersonsRead)).ReturnsAsync(AuthorizationResult.Failed());
            var service = new ReportService(db, Mock.Of<ILogger<ReportService>>(), actor, authorization: authorization.Object);

            await Assert.ThrowsAsync<BusinessRuleException>(() => service.ExportGeneratedReportAsync(report.Id));
            authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), null,
                ApplicationPolicies.PhysicalPersonsRead)).ReturnsAsync(AuthorizationResult.Success());

            using var stream = new MemoryStream(await service.ExportGeneratedReportAsync(report.Id));
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet("Dnevni izvještaj");
            Assert.Equal(XLAllowedValues.List, sheet.Cell("A4").GetDataValidation().AllowedValues);
            Assert.Equal("0000123", sheet.Cell("B4").GetString());
            Assert.Equal("0000042", sheet.Cell("D4").GetString());
            Assert.Equal("Amalia", sheet.Cell("D4").Style.Font.FontName);
            Assert.Equal(130m, sheet.Cell("G4").GetValue<decimal>());
            Assert.True(sheet.Cell("H3").IsEmpty());
            Assert.True(sheet.Cell("H4").IsEmpty());
            Assert.True(sheet.Cell("H5").IsEmpty());
        }

        [Theory]
        [InlineData("DAILY", "finance.daily.analitika.metrics")]
        [InlineData("DAILY", "finance.daily.analstanja")]
        [InlineData("DAILY", "finance.daily.finrep")]
        [InlineData("MONTHLY", "finance.monthly.parties")]
        public async Task InternalExportsUseTheMappingColumnOrderAndPreserveAccountIdentifiers(string type, string source)
        {
        using var language = RBBH.ConnectedParties.Localization.BackendMessages.Use(RBBH.ConnectedParties.Localization.BackendMessages.All);
            using var db = InMemoryContextFactory.Create();
            var date = new DateTime(2026, 10, 31);
            var amounts = new decimal[28];
            amounts[0] = 12.50m;
            amounts[20] = 14m;
            amounts[21] = 18m;
            var report = new Report
            {
                ReportType = type,
                ReportDate = date,
                DataSource = source,
                DataSnapshot = JsonSerializer.Serialize(new
                {
                    Date = date,
                    RegistryClients = 1,
                    Parties = new object[]
                    {
                        new { Type = "PL", Customer = "0000123", Name = "Fixture", Party = "0000042", Amounts = amounts, Wcv = 4m },
                        new { Type = "PL", Customer = "0000123", Name = "Fixture", Party = (string?)null, Amounts = amounts }
                    }
                })
            };
            db.Reports.Add(report);
            await db.SaveChangesAsync();
            var actor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
            var authorization = new Mock<IAuthorizationService>();
            authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), null, It.IsAny<string>()))
                .ReturnsAsync(AuthorizationResult.Success());
            var service = new ReportService(db, Mock.Of<ILogger<ReportService>>(), actor, authorization: authorization.Object);

            using var stream = new MemoryStream(await service.ExportGeneratedReportAsync(report.Id));
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet(1);
            Assert.Equal(sheet.Name, sheet.Cell("A1").GetString());
            Assert.Equal("Datum", sheet.Cell("A2").GetString());
            Assert.Equal("Krediti", sheet.Cell("B2").GetString());
            Assert.Equal("VB_Neiskoristeni_limiti", sheet.Cell("V2").GetString());
            Assert.Equal(18m, sheet.Cell("V3").GetValue<decimal>());
            Assert.Equal("VB_Potencijalne_obaveze", sheet.Cell("W2").GetString());
            Assert.Equal(14m, sheet.Cell("W3").GetValue<decimal>());
            Assert.Equal("Bilans_VB_Neto", sheet.Cell("AC2").GetString());
            Assert.Equal(33, sheet.LastColumnUsed()!.ColumnNumber());
            Assert.Equal(date, sheet.Cell("A3").GetDateTime());
            Assert.Equal(12.50m, sheet.Cell("B3").GetValue<decimal>());
            Assert.Equal("0000123", sheet.Cell("AE3").GetString());
            Assert.Equal("Fixture", sheet.Cell("AF3").GetString());
            Assert.Equal("0000042", sheet.Cell("AG3").GetString());
            Assert.Equal("Bez partije", sheet.Cell("AG4").GetString());
            Assert.Equal("0000123", sheet.Cell("AE4").GetString());
            Assert.Equal(12.50m, sheet.Cell("B4").GetValue<decimal>());
            Assert.Equal("Amalia", sheet.Cell("AG3").Style.Font.FontName);
        }

        [Fact]
        public async Task FbaExportUsesTheAgreedColumnNameAndTheRegistryFormHeader()
        {
            using var db = InMemoryContextFactory.Create();
            var date = new DateTime(2026, 10, 31);
            var report = new Report
            {
                ReportType = "MONTHLY",
                ReportDate = date,
                DataSource = "finance.monthly.fba",
                DataSnapshot = JsonSerializer.Serialize(new { Date = date, Rows = Array.Empty<object>() })
            };
            db.Reports.Add(report);
            await db.SaveChangesAsync();
            var actor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
            var authorization = new Mock<IAuthorizationService>();
            authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), null, It.IsAny<string>()))
                .ReturnsAsync(AuthorizationResult.Success());
            var service = new ReportService(db, Mock.Of<ILogger<ReportService>>(), actor, authorization: authorization.Object);

            using var stream = new MemoryStream(await service.ExportGeneratedReportAsync(report.Id));
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheet("31.10.2026");
            Assert.Equal(date, sheet.Cell("A2").GetDateTime());
            Assert.Equal("Regulatorno izvještavanje", sheet.Cell("E3").GetString());
            Assert.Equal("DPD", sheet.Cell("M3").GetString());
            Assert.Equal("Sadržaj referentnih članova ZoB", sheet.Cell("O3").GetString());
            Assert.Equal("Amalia", sheet.Cell("O3").Style.Font.FontName);
            Assert.Equal(XLAllowedValues.List, sheet.Cell("G4").GetDataValidation().AllowedValues);
            Assert.Equal(XLAllowedValues.List, sheet.Cell("N5003").GetDataValidation().AllowedValues);
        }

        private const int HeaderRow = 2;
        private const int FirstDataRow = 3;

        private static ReportService NewService(out ConnectedPartiesDbContext ctx)
        {
            ctx = InMemoryContextFactory.Create();
            var logger = new Mock<ILogger<ReportService>>();
            return new ReportService(ctx, logger.Object);
        }

        private static LegalEntityEntity NewEntity(string name, bool resident = true,
            string? tax = null, string? fba = null, string? matbroj = null,
            string? maticni = null, bool active = true) => new()
        {
            Name = name,
            IsResident = resident,
            TaxNumber = tax,
            FbaId = fba,
            Matbroj = matbroj,
            MaticniBroj = maticni,
            BasisOfConnection = "Vlasništvo",
            Status = "Draft",
            CreatedBy = "seed",
            CreatedAt = DateTime.UtcNow,
            IsActive = active
        };

        private static Limit NewLimit(long legalEntityId, string tip = "MM",
            decimal? odobreniLimit = 1000m, decimal? maksUtil = 200m, string? komentar = null) => new()
        {
            LegalEntityId = legalEntityId,
            TipLimita = tip,
            OdobreniLimit = odobreniLimit,
            MaksimalnaOcekivanaUtilizacija = maksUtil,
            Komentar = komentar,
            CreatedBy = "seed",
            CreatedAt = DateTime.UtcNow
        };

        private static IXLWorksheet OpenSheet(byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            var wb = new XLWorkbook(ms);
            return wb.Worksheet(1);
        }

        private static int DataRowCount(IXLWorksheet ws)
        {
            var last = ws.LastRowUsed();
            return last is null ? 0 : Math.Max(0, last.RowNumber() - HeaderRow);
        }

        // ── Export po identifikatoru — validacija / filteri ─────────────────────

        // Ispravnost filtera - prazan identifikator
        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ExportClientByIdAsync_WithEmptyIdentifier_ThrowsValidationException(string id)
        {
            var service = NewService(out _);

            var act = async () => await service.ExportClientByIdAsync(id);

            (await act.Should().ThrowAsync<ValidationException>())
                .Which.Field.Should().Be("identifier");
        }

        // Ispravnost filtera - klijent nije pronađen
        [Fact]
        public async Task ExportClientByIdAsync_WhenEntityNotFound_ThrowsValidationException()
        {
            var service = NewService(out _);

            var act = async () => await service.ExportClientByIdAsync("0000000000000");

            await act.Should().ThrowAsync<ValidationException>();
        }

        // Ispravnost filtera - klijent postoji ali nema limita
        [Fact]
        public async Task ExportClientByIdAsync_WhenEntityHasNoLimits_ThrowsValidationException()
        {
            var service = NewService(out var ctx);
            ctx.LegalEntities.Add(NewEntity("ACME", tax: "1111111111111"));
            await ctx.SaveChangesAsync();

            var act = async () => await service.ExportClientByIdAsync("1111111111111");

            await act.Should().ThrowAsync<ValidationException>();
        }

        // Export po poreznom broju
        [Fact]
        public async Task ExportClientByIdAsync_ByTaxNumber_ReturnsNonEmptyExcel()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("ACME", tax: "1111111111111");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportClientByIdAsync("1111111111111");

            bytes.Should().NotBeNullOrEmpty();
            DataRowCount(OpenSheet(bytes)).Should().Be(1);
        }

        // Export po FBA ID-u
        [Fact]
        public async Task ExportClientByIdAsync_ByFbaId_ReturnsExcel()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("NEREZ", resident: false, fba: "1234567890");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportClientByIdAsync("1234567890");

            DataRowCount(OpenSheet(bytes)).Should().Be(1);
        }

        // Export po matičnom broju (Matbroj)
        [Fact]
        public async Task ExportClientByIdAsync_ByMatbroj_ReturnsExcel()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("MATB", matbroj: "MB12345");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportClientByIdAsync("MB12345");

            DataRowCount(OpenSheet(bytes)).Should().Be(1);
        }

        // Export po matičnom broju (MaticniBroj)
        [Fact]
        public async Task ExportClientByIdAsync_ByMaticniBroj_ReturnsExcel()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("MATICNI", maticni: "4400001");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportClientByIdAsync("4400001");

            DataRowCount(OpenSheet(bytes)).Should().Be(1);
        }

        // Ispravnost filtera - case-insensitive identifikator
        [Fact]
        public async Task ExportClientByIdAsync_IsCaseInsensitive()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("CI", matbroj: "AbC123");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportClientByIdAsync("abc123");

            DataRowCount(OpenSheet(bytes)).Should().Be(1);
        }

        // Ispravnost filtera - neaktivna pravna lica se preskaču
        [Fact]
        public async Task ExportClientByIdAsync_IgnoresInactiveEntity_ThrowsNotFound()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("STARI", tax: "9999999999999", active: false);
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var act = async () => await service.ExportClientByIdAsync("9999999999999");

            await act.Should().ThrowAsync<ValidationException>();
        }

        // Ispravnost filtera - export sadrži samo limite koji pripadaju traženom klijentu
        [Fact]
        public async Task ExportClientByIdAsync_IncludesOnlyMatchingClientLimits()
        {
            var service = NewService(out var ctx);
            var acme = NewEntity("ACME", tax: "1111111111111");
            var beta = NewEntity("BETA");
            ctx.LegalEntities.AddRange(acme, beta);
            ctx.Limiti.AddRange(
                NewLimit(acme.Id, tip: "MM"),
                NewLimit(acme.Id, tip: "SATAFXs"),
                NewLimit(beta.Id)); // drugi klijent — ne smije biti u exportu
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportClientByIdAsync("1111111111111");

            var ws = OpenSheet(bytes);
            DataRowCount(ws).Should().Be(2, "samo ACME limiti");
            for (int r = FirstDataRow; r < FirstDataRow + 2; r++)
                ws.Cell(r, 1).GetString().Should().Be("ACME");
        }

        // ── Export svih klijenata ────────────────────────────────────────────────

        // Export svih klijenata - broj redova odgovara broju limita
        [Fact]
        public async Task ExportAllClientsWithLimitsAsync_ReturnsRowPerLimit()
        {
            var service = NewService(out var ctx);
            var a = NewEntity("A");
            var b = NewEntity("B");
            var c = NewEntity("C");
            ctx.LegalEntities.AddRange(a, b, c);
            ctx.Limiti.AddRange(NewLimit(a.Id), NewLimit(b.Id), NewLimit(c.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportAllClientsWithLimitsAsync();

            DataRowCount(OpenSheet(bytes)).Should().Be(3);
        }

        // Export svih klijenata - prazna baza daje Excel samo sa headerom
        [Fact]
        public async Task ExportAllClientsWithLimitsAsync_WithNoLimits_ReturnsHeaderOnly()
        {
            var service = NewService(out _);

            var bytes = await service.ExportAllClientsWithLimitsAsync();

            bytes.Should().NotBeNullOrEmpty();
            DataRowCount(OpenSheet(bytes)).Should().Be(0);
        }

        // Export svih klijenata - sortirano po nazivu
        [Fact]
        public async Task ExportAllClientsWithLimitsAsync_OrdersByNaziv()
        {
            var service = NewService(out var ctx);
            var zeta = NewEntity("Zeta");
            var alpha = NewEntity("Alpha");
            var mid = NewEntity("Mid");
            ctx.LegalEntities.AddRange(zeta, alpha, mid);
            ctx.Limiti.AddRange(NewLimit(zeta.Id), NewLimit(alpha.Id), NewLimit(mid.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportAllClientsWithLimitsAsync();

            var ws = OpenSheet(bytes);
            ws.Cell(FirstDataRow, 1).GetString().Should().Be("Alpha");
            ws.Cell(FirstDataRow + 2, 1).GetString().Should().Be("Zeta");
        }

        // ── Tačnost podataka u Excel fajlu ──────────────────────────────────────

        // Tačnost podataka - ispravni nazivi kolona (header)
        [Fact]
        public async Task ExportAllClients_ExcelHasExpectedHeaders()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("A");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var ws = OpenSheet(await service.ExportAllClientsWithLimitsAsync());

            ws.Cell(HeaderRow, 1).GetString().Should().Be("Naziv");
            ws.Cell(HeaderRow, 2).GetString().Should().Be("Rezidentnost");
            ws.Cell(HeaderRow, 7).GetString().Should().Be("Tip limita");
            ws.Cell(FirstDataRow, 2).GetDataValidation().AllowedValues.Should().Be(XLAllowedValues.List);
            ws.Cell(HeaderRow, 8).GetString().Should().Be("Odobreni limit");
            ws.Cell(HeaderRow, 12).GetString().Should().Be("Regulatorni kapital");
            ws.Cell(HeaderRow, 13).GetString().Should().Be("Osnovni kapital");
        }

        // Tačnost podataka - vrijednosti u ćelijama odgovaraju podacima iz baze
        [Fact]
        public async Task ExportAllClients_ExcelCellsMatchSourceData()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("ACME", tax: "1111111111111");
            ctx.LegalEntities.Add(entity);
            var limit = NewLimit(entity.Id, tip: "SATAFXs", odobreniLimit: 1500.50m, maksUtil: 750.25m, komentar: "Test komentar");
            limit.Capital = new() { IsActive = false, RegulatoryCapital = 5000m, CoreCapital = 4000m };
            ctx.Limiti.Add(limit);
            await ctx.SaveChangesAsync();

            var ws = OpenSheet(await service.ExportAllClientsWithLimitsAsync());

            ws.Cell(FirstDataRow, 1).GetString().Should().Be("ACME");
            ws.Cell(FirstDataRow, 2).GetString().Should().Be("Rezident");
            ws.Cell(FirstDataRow, 7).GetString().Should().Be("SATAFXs");
            ws.Cell(FirstDataRow, 8).GetValue<decimal>().Should().Be(1500.50m);
            ws.Cell(FirstDataRow, 9).GetValue<decimal>().Should().Be(750.25m);
            ws.Cell(FirstDataRow, 11).GetString().Should().Be("Test komentar");
            ws.Cell(FirstDataRow, 12).GetValue<decimal>().Should().Be(5000m);
            ws.Cell(FirstDataRow, 13).GetValue<decimal>().Should().Be(4000m);
        }

        // Tačnost podataka - produkovani fajl je validan .xlsx (može se otvoriti)
        [Fact]
        public async Task ExportAllClients_ProducesValidXlsxWorkbook()
        {
            var service = NewService(out var ctx);
            var entity = NewEntity("A");
            ctx.LegalEntities.Add(entity);
            ctx.Limiti.Add(NewLimit(entity.Id));
            await ctx.SaveChangesAsync();

            var bytes = await service.ExportAllClientsWithLimitsAsync();

            var open = () => { using var ms = new MemoryStream(bytes); _ = new XLWorkbook(ms); };
            open.Should().NotThrow("izlaz mora biti validan Excel dokument");
        }

        // ── Performanse exporta sa većim brojem zapisa ──────────────────────────

        // Performanse - export velikog broja zapisa se izvrši i sadrži sve redove
        [Fact]
        public async Task ExportAllClientsWithLimitsAsync_WithLargeDataset_ExportsAllRows()
        {
            // Arrange — 2000 limita
            var service = NewService(out var ctx);
            const int count = 2000;
            for (int i = 0; i < count; i++)
            {
                var entity = NewEntity($"Klijent {i:D5}");
                ctx.LegalEntities.Add(entity);
                ctx.Limiti.Add(NewLimit(entity.Id, maksUtil: i));
            }
            await ctx.SaveChangesAsync();

            // Act
            var sw = Stopwatch.StartNew();
            var bytes = await service.ExportAllClientsWithLimitsAsync();
            sw.Stop();

            // Assert
            DataRowCount(OpenSheet(bytes)).Should().Be(count, "svi zapisi moraju biti u exportu");
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30),
                "export ~2000 zapisa ne smije trajati nerazumno dugo");
        }
    }
}
