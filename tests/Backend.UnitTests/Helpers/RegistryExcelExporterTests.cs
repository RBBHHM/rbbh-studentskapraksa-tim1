using ClosedXML.Excel;
using RBBH.ConnectedParties.Helpers.Excel;
using RBBH.ConnectedParties.Localization;

namespace UnitTests.Helpers
{
    public class RegistryExcelExporterTests
    {
        [Fact]
        public void Create_BooleanCell_RendersLocalizedYesNoInsteadOfFixedBosnianLiterals()
        {
            var rows = new[] { (IReadOnlyList<object?>)[true], (IReadOnlyList<object?>)[false] };
            var bytes = RegistryExcelExporter.Create("Sheet", ["Flag"], rows);
            using var workbook = new XLWorkbook(new MemoryStream(bytes));
            var sheet = workbook.Worksheet(1);
            Assert.Equal(BackendMessages.Message("common.yes"), sheet.Cell(2, 1).GetString());
            Assert.Equal(BackendMessages.Message("common.no"), sheet.Cell(3, 1).GetString());
        }
    }
}
