using Microsoft.EntityFrameworkCore;
using FluentAssertions;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.DTO.Sifarnici;
using RBBH.ConnectedParties.DL.Entities.Sifarnici;
using RBBH.ConnectedParties.DL.Entities.Limiti;
using RBBH.ConnectedParties.DL.Persistence;
using UnitTests.Mocks.DB;

namespace UnitTests.Services.CodeListServiceTests
{
    /// <summary>
    /// Testovi za <see cref="CodeListService"/> (PL-36 / PL-37).
    /// Napomena: za Delete koristimo kategoriju različitu od "TIP_ROLA" jer
    /// "TIP_ROLA" grana poziva ExecuteSqlRaw koju EF InMemory provider ne podržava
    /// (to je integraciona, a ne unit putanja).
    /// </summary>
    public class CodeListServiceTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NormalizedKeyCannotBeDuplicatedEvenWhenExistingValueIsInactive(bool active)
        {
            using var db = InMemoryContextFactory.Create();
            db.CodeLists.Add(NewEntity("VL", "Original", active));
            await db.SaveChangesAsync();
            var result = await new CodeListService(db).Create(new CreateCodeListDTO
            {
                Kategorija = " vrste_limita ", Kod = " vl ", Naziv = "Duplicate"
            }, "fixture");
            Assert.True(result.IsValidationError);
            Assert.Single(db.CodeLists.IgnoreQueryFilters());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task UpdatingActiveFlagCannotBypassTheDeleteReferenceGuard(bool referenced)
        {
            using var db = InMemoryContextFactory.Create();
            var value = NewEntity("VL", "Original");
            db.CodeLists.Add(value);
            if (referenced) db.Limiti.Add(new Limit { TipLimita = "VL", LegalEntityId = Random.Shared.NextInt64(1L << 32, 1L << 50), CreatedBy = "fixture" });
            await db.SaveChangesAsync();
            var result = await new CodeListService(db).Update(value.ID,
                new UpdateCodeListDTO { Naziv = "Changed", Aktivan = false }, "fixture");
            Assert.Equal(referenced, result.IsValidationError);
            Assert.Equal(referenced, value.Aktivan);
            Assert.Equal(referenced ? "Original" : "Changed", value.Naziv);
            if (referenced) Assert.Null(value.IzmijenjenDatum);
        }

        private const string Kategorija = "VRSTE_LIMITA";

        private static CodeList NewEntity(string kod, string naziv, bool aktivan = true) => new()
        {
            Kategorija = Kategorija,
            Kod = kod,
            Naziv = naziv,
            Aktivan = aktivan,
            KreiranDatum = DateTime.UtcNow,
            KreiraoKorisnik = "seed"
        };

        // ─── Create ─────────────────────────────────────────────────────────────

        [Fact]
        public async Task Create_WithValidDto_ReturnsSuccessAndPersistsEntity()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);
            var dto = new CreateCodeListDTO { Kategorija = Kategorija, Kod = "vl", Naziv = "Veliki limit" };

            // Act
            var result = await service.Create(dto, "tester");

            // Assert
            result.IsSuccessful.Should().BeTrue();
            result.Value!.Kod.Should().Be("VL"); // kod se normalizuje na uppercase
            result.Value.Naziv.Should().Be("Veliki limit");
            result.Value.KreiraoKorisnik.Should().Be("tester");
            ctx.CodeLists.Should().ContainSingle();
        }

        [Theory]
        [InlineData("", "VL", "Naziv")]
        [InlineData("Kat", "", "Naziv")]
        [InlineData("Kat", "VL", "")]
        public async Task Create_WithMissingRequiredField_ReturnsValidationError(string kat, string kod, string naziv)
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);
            var dto = new CreateCodeListDTO { Kategorija = kat, Kod = kod, Naziv = naziv };

            // Act
            var result = await service.Create(dto, "tester");

            // Assert
            result.IsValidationError.Should().BeTrue();
        }

        [Fact]
        public async Task Create_WithDuplicateKodInCategory_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            ctx.CodeLists.Add(NewEntity("VL", "Postojeći"));
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);
            var dto = new CreateCodeListDTO { Kategorija = Kategorija, Kod = "VL", Naziv = "Drugi" };

            // Act
            var result = await service.Create(dto, "tester");

            // Assert
            result.IsValidationError.Should().BeTrue();
            result.ExceptionMessage.Should().Contain("već postoji");
        }

        // ─── Update ─────────────────────────────────────────────────────────────

        [Fact]
        public async Task Update_WithValidData_UpdatesNazivAndAuditFields()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var entity = NewEntity("VL", "Stari naziv");
            ctx.CodeLists.Add(entity);
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);
            var dto = new UpdateCodeListDTO { Naziv = "Novi naziv", Opis = "opis" };

            // Act
            var result = await service.Update(entity.ID, dto, "editor");

            // Assert
            result.IsSuccessful.Should().BeTrue();
            result.Value!.Naziv.Should().Be("Novi naziv");
            result.Value.IzmijenioKorisnik.Should().Be("editor");
            result.Value.IzmijenjenDatum.Should().NotBeNull();
        }

        [Fact]
        public async Task Update_WithNonExistentId_ReturnsNotFoundError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);
            var dto = new UpdateCodeListDTO { Naziv = "Naziv" };

            // Act
            var result = await service.Update(9999, dto, "editor");

            // Assert
            result.IsNotFoundError.Should().BeTrue();
        }

        [Fact]
        public async Task Update_WithInvalidId_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);
            var dto = new UpdateCodeListDTO { Naziv = "Naziv" };

            // Act
            var result = await service.Update(0, dto, "editor");

            // Assert
            result.IsValidationError.Should().BeTrue();
        }

        [Fact]
        public async Task Update_WithEmptyNaziv_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var entity = NewEntity("VL", "Stari");
            ctx.CodeLists.Add(entity);
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);
            var dto = new UpdateCodeListDTO { Naziv = "   " };

            // Act
            var result = await service.Update(entity.ID, dto, "editor");

            // Assert
            result.IsValidationError.Should().BeTrue();
        }

        // ─── Delete ────────────────────────────────────────────────

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Delete_WhenNotInUse_RemovesTheValueAndAuditsIt(bool active)
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var entity = NewEntity("VL", "Za brisanje", active);
            ctx.CodeLists.Add(entity);
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);

            // Act
            var result = await service.Delete(entity.ID, "remover");

            // Assert
            result.IsSuccessful.Should().BeTrue();
            result.Value.Should().BeTrue();

            Assert.False(await ctx.CodeLists.IgnoreQueryFilters().AnyAsync(row => row.ID == entity.ID));
            var audit = await ctx.AuditLogs.SingleAsync();
            Assert.Equal("CODELIST_DELETE", audit.Action);
            Assert.Equal("remover", audit.Username);
            Assert.Contains("Za brisanje", audit.OldValues);
        }

        [Fact]
        public async Task ProtectedLanguagesDefinitionDoesNotProtectAnUnusedCustomLanguage()
        {
            using var db = InMemoryContextFactory.Create();
            var languageBook = new CodeListDefinition { Name = "LANGUAGES", IsSystemRequired = true, CreatedBy = "seed" };
            var custom = new CodeList { Definition = languageBook, Kod = "TT", Naziv = "Test", KreiraoKorisnik = "seed" };
            var baseline = new CodeList { Definition = languageBook, Kod = "BS", Naziv = "Bosanski", KreiraoKorisnik = "seed" };
            db.CodeLists.AddRange(custom, baseline);
            await db.SaveChangesAsync();

            var service = new CodeListService(db);
            Assert.Equal(new[] { "codes.delete.default" }, await service.GetDeletionBlockers(baseline.ID, default));
            Assert.Empty((await service.GetDeletionBlockers(custom.ID, default))!);
            Assert.True((await service.Delete(custom.ID, "admin")).IsSuccessful);
            Assert.True(await db.CodeListDefinitions.AnyAsync(row => row.Id == languageBook.Id));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task DeletionBlockersProtectIndividualRowsOfSystemRequiredCategories(bool systemRequired)
        {
            using var db = InMemoryContextFactory.Create();
            var definition = new CodeListDefinition { Name = "UNLOCK_REQUEST_STATUS", IsSystemRequired = systemRequired, CreatedBy = "seed" };
            var value = new CodeList { Definition = definition, Kod = "PENDING", Naziv = "Pending", KreiraoKorisnik = "seed" };
            db.CodeLists.Add(value);
            await db.SaveChangesAsync();

            var service = new CodeListService(db);
            var blockers = await service.GetDeletionBlockers(value.ID, default);

            Assert.Equal(systemRequired, blockers!.Contains("codes.delete.system-required"));
        }

        [Fact]
        public async Task Delete_WithNonExistentId_ReturnsNotFoundError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);

            // Act
            var result = await service.Delete(9999, "remover");

            // Assert
            result.IsNotFoundError.Should().BeTrue();
        }

        [Fact]
        public async Task Delete_WithInvalidId_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);

            // Act
            var result = await service.Delete(0, "remover");

            // Assert
            result.IsValidationError.Should().BeTrue();
        }

        [Fact]
        public async Task DeleteCategory_WhenValuesAreNotInUse_RemovesDefinitionAndValues()
        {
            using var ctx = InMemoryContextFactory.Create();
            var definition = new CodeListDefinition { Name = Kategorija, CreatedBy = "seed" };
            var first = NewEntity("A", "Prva vrijednost");
            var second = NewEntity("B", "Druga vrijednost");
            ctx.CodeListDefinitions.Add(definition);
            ctx.CodeLists.AddRange(first, second);
            await ctx.SaveChangesAsync();

            var result = await new CodeListService(ctx).DeleteCategory(Kategorija, "remover");

            result.IsSuccessful.Should().BeTrue();
            ctx.CodeListDefinitions.Should().BeEmpty();
            ctx.CodeLists.IgnoreQueryFilters().Should().BeEmpty();
            ctx.AuditLogs.Should().ContainSingle(row => row.Action == "CODELIST_DELETE");
        }

        [Fact]
        public async Task DeleteCategory_WhenAValueIsReferencedByBusinessData_ReturnsValidationErrorWithoutChanges()
        {
            using var ctx = InMemoryContextFactory.Create();
            var definition = new CodeListDefinition { Name = Kategorija, CreatedBy = "seed" };
            var value = NewEntity("A", "Vrijednost u upotrebi");
            var legalEntity = new RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity
            {
                IsResident = true,
                TaxNumber = "4200000000098",
                Name = "Testno pravno lice",
                BasisOfConnection = "Test osnov",
                Status = "VERIFIED",
                CreatedBy = "seed"
            };
            ctx.CodeListDefinitions.Add(definition);
            ctx.CodeLists.Add(value);
            ctx.LegalEntities.Add(legalEntity);
            ctx.Limiti.Add(new Limit
            {
                LegalEntityId = legalEntity.Id,
                TipLimita = value.Kod,
                CreatedBy = "seed"
            });
            await ctx.SaveChangesAsync();

            var result = await new CodeListService(ctx).DeleteCategory(Kategorija, "remover");

            result.IsValidationError.Should().BeTrue();
            result.ExceptionMessage.Should().Contain("ne može obrisati");
            definition.IsActive.Should().BeTrue();
            value.Aktivan.Should().BeTrue();
        }

        // ─── Read ─────────────────────────────────────────────────────────────────

        [Fact]
        public async Task GetByID_WithExistingId_ReturnsItem()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var entity = NewEntity("VL", "Naziv");
            ctx.CodeLists.Add(entity);
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetByID(entity.ID);

            // Assert
            result.IsSuccessful.Should().BeTrue();
            result.Value!.Kod.Should().Be("VL");
        }

        [Fact]
        public async Task GetByID_WithNonExistentId_ReturnsNotFoundError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetByID(12345);

            // Assert
            result.IsNotFoundError.Should().BeTrue();
        }

        [Fact]
        public async Task GetByID_WithInvalidId_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetByID(0);

            // Assert
            result.IsValidationError.Should().BeTrue();
        }

        [Fact]
        public async Task GetDropdownByKategorija_ReturnsOnlyActiveItems()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            ctx.CodeLists.Add(NewEntity("A", "Aktivan", aktivan: true));
            ctx.CodeLists.Add(NewEntity("N", "Neaktivan", aktivan: false));
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetDropdownByKategorija(Kategorija);

            // Assert
            result.IsSuccessful.Should().BeTrue();
            result.Value.Should().ContainSingle().Which.Kod.Should().Be("A");
        }

        [Fact]
        public async Task GetDropdownByKategorija_WithEmptyKategorija_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetDropdownByKategorija("  ");

            // Assert
            result.IsValidationError.Should().BeTrue();
        }

        [Fact]
        public async Task GetAllByKategorija_ReturnsActiveAndInactiveItemsForAdministration()
        {
            // Administratorski pregled mora zadržati i soft-deaktivirane vrijednosti.
            // Padajući meniji i dalje koriste GetDropdownByKategorija i prikazuju samo aktivne.

            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            ctx.CodeLists.Add(NewEntity("A", "Aktivan", aktivan: true));
            ctx.CodeLists.Add(NewEntity("N", "Neaktivan", aktivan: false));
            await ctx.SaveChangesAsync();

            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetAllByKategorija(Kategorija);

            // Assert
            result.IsSuccessful.Should().BeTrue();
            result.Value.Should().HaveCount(2);
            result.Value.Should().Contain(item => item.Kod == "A" && item.Aktivan);
            result.Value.Should().Contain(item => item.Kod == "N" && !item.Aktivan);
        }

        [Fact]
        public async Task GetAllByKategorija_WithEmptyKategorija_ReturnsValidationError()
        {
            // Arrange
            using var ctx = InMemoryContextFactory.Create();
            var service = new CodeListService(ctx);

            // Act
            var result = await service.GetAllByKategorija("");

            // Assert
            result.IsValidationError.Should().BeTrue();
        }
    }
}
