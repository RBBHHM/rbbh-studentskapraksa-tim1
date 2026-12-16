using System.Security.Claims;
using System.Text.Json;
using RBBH.ConnectedParties.BL.Services;
using FluentAssertions;
using RBBH.ConnectedParties.API.Controllers;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Report;
using RBBH.ConnectedParties.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;

namespace UnitTests.Controllers
{
    /// <summary>
    /// Testiranje endpointa za izvještaje i izvoz.
    /// Ovaj fajl: ReportController — validacija ulaza, HTTP odgovori i Excel file odgovori.
    /// IReportService se mockira (Moq); ne dira se prava baza.
    /// </summary>
    public class ReportControllerTests
    {
        [Fact]
        public async Task AbortedReportRequestsFinishWithoutRetryingOrMaskingOtherCancellations()
        {
            var service = new Mock<IReportService>();
            service.Setup(x => x.GenerateRegulatoryMonthlyAsync(2020, 6, "tester")).ThrowsAsync(new TaskCanceledException());
            var controller = CreateController(service);
            await Assert.ThrowsAsync<TaskCanceledException>(() => controller.GenerateMonthlyReport(2020, 6, regulatory: true));
            var cancelled = new CancellationToken(true);
            controller.HttpContext.RequestAborted = cancelled;
            var result = await controller.GenerateMonthlyReport(2020, 6, regulatory: true);
            Assert.Equal(499, Assert.IsType<StatusCodeResult>(result).StatusCode);
            service.Verify(x => x.GenerateRegulatoryMonthlyAsync(2020, 6, "tester"), Times.Exactly(2));
            var finance = new Mock<IFinanceMonthlySource>();
            finance.SetupGet(x => x.IsConfigured).Returns(true);
            finance.Setup(x => x.ListPeriods(cancelled)).ThrowsAsync(new TaskCanceledException());
            Assert.Equal(499, Assert.IsType<StatusCodeResult>(await controller.GetFbaPeriods(finance.Object, cancelled)).StatusCode);
        }

        private const string XlsxContentType =
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

        private static ReportController CreateController(Mock<IReportService> service)
        {
            var identity = new ClaimsIdentity(new[] { new Claim("sub", "fixture:tester"), new Claim(ClaimTypes.Name, "tester"), new Claim(ClaimTypes.Email, "tester") }, "TestAuth");
            return new ReportController(service.Object, new Mock<IAuditService>().Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
                }
            };
        }

        // ── Mjesečni izvještaj - validacija ─────────────────────────────────────

        // Mjesečni izvještaj - neispravan mjesec vraća 400
        [Theory]
        [InlineData(0)]
        [InlineData(13)]
        [InlineData(-1)]
        public async Task GenerateMonthlyReport_WithInvalidMonth_Returns400(int month)
        {
            // Arrange
            var service = new Mock<IReportService>();
            var controller = CreateController(service);

            // Act
            var result = await controller.GenerateMonthlyReport(2026, month);

            // Assert
            result.Should().BeOfType<BadRequestObjectResult>();
            service.Verify(s => s.GenerateMonthlyReportAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
                Times.Never, "servis se ne smije pozvati za nevalidan mjesec");
        }

        // Mjesečni izvještaj - neispravna godina vraća 400
        [Theory]
        [InlineData(1999)]
        [InlineData(3000)]
        public async Task GenerateMonthlyReport_WithInvalidYear_Returns400(int year)
        {
            // Arrange
            var service = new Mock<IReportService>();
            var controller = CreateController(service);

            // Act
            var result = await controller.GenerateMonthlyReport(year, 6);

            // Assert
            result.Should().BeOfType<BadRequestObjectResult>();
        }

        // Mjesečni izvještaj - validan ulaz vraća 201 Created
        [Fact]
        public async Task GenerateMonthlyReport_WithValidInput_ReturnsCreated()
        {
            // Arrange
            var service = new Mock<IReportService>();
            service.Setup(s => s.GenerateMonthlyReportAsync(2026, 6, "tester"))
                   .ReturnsAsync(new ReportDTO { ReportType = "MONTHLY" });
            var controller = CreateController(service);

            // Act
            var result = await controller.GenerateMonthlyReport(2026, 6);

            // Assert
            result.Should().BeOfType<CreatedAtActionResult>();
            service.Verify(s => s.GenerateMonthlyReportAsync(2026, 6, "tester"), Times.Once);
        }

        [Fact]
        public async Task GenerateMonthlyReport_WithCurrentFbaPeriod_ReturnsCoded400WithoutCallingService()
        {
            var service = new Mock<IReportService>(MockBehavior.Strict);
            var controller = CreateController(service);
            var today = DateTime.UtcNow;

            var result = await controller.GenerateMonthlyReport(today.Year, today.Month, "fba");

            var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Which;
            var problem = badRequest.Value.Should().BeOfType<ProblemDetails>().Which;
            problem.Status.Should().Be(StatusCodes.Status400BadRequest);
            problem.Extensions["code"].Should().Be("report.invalid_period");
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GenerateMonthlyReport_WithCompletedFbaPeriod_CallsFbaService()
        {
            var previousMonth = DateTime.UtcNow.AddMonths(-1);
            var service = new Mock<IReportService>(MockBehavior.Strict);
            service.Setup(s => s.GenerateFbaMonthlyAsync(previousMonth.Year, previousMonth.Month, "tester"))
                .ReturnsAsync(new ReportDTO { ReportType = "MONTHLY" });
            var controller = CreateController(service);

            var result = await controller.GenerateMonthlyReport(previousMonth.Year, previousMonth.Month, "fba");

            result.Should().BeOfType<CreatedAtActionResult>();
            service.Verify(s => s.GenerateFbaMonthlyAsync(previousMonth.Year, previousMonth.Month, "tester"), Times.Once);
            service.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GenerateMonthlyReport_WithUnconfiguredFbaSource_ReturnsCoded503()
        {
            var service = new Mock<IReportService>(MockBehavior.Strict);
            service.Setup(s => s.GenerateFbaMonthlyAsync(2000, 1, "tester"))
                .ThrowsAsync(new BusinessRuleException(StatusCodes.Status503ServiceUnavailable, "finance.source_not_configured"));
            var controller = CreateController(service);

            var result = await controller.GenerateMonthlyReport(2000, 1, "fba");

            var response = result.Should().BeOfType<ObjectResult>().Which;
            response.StatusCode.Should().Be(StatusCodes.Status503ServiceUnavailable);
            var problem = response.Value.Should().BeOfType<ProblemDetails>().Which;
            problem.Extensions["code"].Should().Be("finance.source_not_configured");
            problem.Extensions.Should().ContainKey("traceId");
            controller.HttpContext.Items["ReportFailureCode"].Should().Be("finance.source_not_configured");
            controller.HttpContext.Items["ReportKind"].Should().Be("FBA");
            controller.HttpContext.Items["ReportPeriod"].Should().Be("2000-01");
        }

        [Fact]
        public async Task GetFbaPeriods_ReturnsThePeriodsDiscoveredByTheSource()
        {
            var source = new Mock<IFinanceMonthlySource>(MockBehavior.Strict);
            source.SetupGet(finance => finance.IsConfigured).Returns(true);
            source.Setup(finance => finance.ListPeriods(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { "2000-02", "2000-01" });
            var controller = CreateController(new Mock<IReportService>(MockBehavior.Strict));

            var result = (await controller.GetFbaPeriods(source.Object, default)).Should().BeOfType<OkObjectResult>().Which;
            var body = JsonSerializer.SerializeToElement(result.Value);
            body.GetProperty("configured").GetBoolean().Should().BeTrue();
            body.GetProperty("periods").Deserialize<string[]>().Should().Equal("2000-02", "2000-01");
        }

        // ── Dnevni izvještaj ────────────────────────────────────────────────────

        // Dnevni izvještaj - kreiranje vraća 201 Created
        [Fact]
        public async Task GenerateDailyReport_ReturnsCreated()
        {
            // Arrange
            var service = new Mock<IReportService>();
            service.Setup(s => s.GenerateDailyReportAsync("tester"))
                   .ReturnsAsync(new ReportDTO { ReportType = "DAILY" });
            var controller = CreateController(service);

            // Act
            var result = await controller.GenerateDailyReport();

            // Assert
            result.Should().BeOfType<CreatedAtActionResult>();
        }

        // Dnevni izvještaj - lista vraća 200 OK
        [Fact]
        public async Task GetDailyReports_ReturnsOk()
        {
            // Arrange
            var service = new Mock<IReportService>();
            service.Setup(s => s.GetDailyReportsAsync(1, 20))
                   .ReturnsAsync(new ReportListDTO { Total = 0 });
            var controller = CreateController(service);

            // Act
            var result = await controller.GetDailyReports();

            // Assert
            result.Should().BeOfType<OkObjectResult>();
        }

        // ── Excel export - file odgovori ────────────────────────────────────────

        // Export po identifikatoru - vraća .xlsx file s ispravnim content-type i imenom
        [Fact]
        public async Task ExportClient_ReturnsXlsxFile()
        {
            // Arrange
            var content = new byte[] { 1, 2, 3, 4 };
            var service = new Mock<IReportService>();
            service.Setup(s => s.ExportClientByIdAsync("1111111111111")).ReturnsAsync(content);
            var controller = CreateController(service);

            // Act
            var result = await controller.ExportClient("1111111111111");

            // Assert
            var file = result.Should().BeOfType<FileContentResult>().Subject;
            file.ContentType.Should().Be(XlsxContentType);
            file.FileContents.Should().BeEquivalentTo(content);
            file.FileDownloadName.Should().Contain("1111111111111").And.EndWith(".xlsx");
        }

        // Export svih klijenata - vraća .xlsx file
        [Fact]
        public async Task ExportAllClients_ReturnsXlsxFile()
        {
            // Arrange
            var content = new byte[] { 9, 8, 7 };
            var service = new Mock<IReportService>();
            service.Setup(s => s.ExportAllClientsWithLimitsAsync()).ReturnsAsync(content);
            var controller = CreateController(service);

            // Act
            var result = await controller.ExportAllClients();

            // Assert
            var file = result.Should().BeOfType<FileContentResult>().Subject;
            file.ContentType.Should().Be(XlsxContentType);
            file.FileContents.Should().BeEquivalentTo(content);
            file.FileDownloadName.Should().EndWith(".xlsx");
        }
    }
}
