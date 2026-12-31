using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NihomeBackend.Data;
using NihomeBackend.Models;

namespace NihomeBackend.IntegrationTests.Controllers;

public class MaterialRateCatalogsControllerTests : IntegrationTestBase
{
    public MaterialRateCatalogsControllerTests(NihomeWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task List_WithoutAuthentication_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/material-rate-catalogs")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_AsRoleWithoutPermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));

        var response = await Client.GetAsync("/api/material-rate-catalogs");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Approve_AsSaleWithoutApprovePermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "SALE"));

        var response = await Client.PostAsJsonAsync(
            "/api/material-rate-catalogs/1/revisions/1/approve",
            new { note = "Không có quyền" });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_WithoutAuthentication_ReturnsUnauthorized()
    {
        (await Client.DeleteAsync("/api/material-rate-catalogs/1"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_AsRoleWithoutManagePermission_ReturnsForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));

        (await Client.DeleteAsync("/api/material-rate-catalogs/1"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Delete_UnreferencedCatalog_RemovesAggregateAndReturnsNoContent()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "DELETE-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var createResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            code,
            name = "Danh mục cần xoá",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(createResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2026-09-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();

        var response = await Client.DeleteAsync($"/api/material-rate-catalogs/{catalogId}");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await Client.GetAsync($"/api/material-rate-catalogs/{catalogId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        await WithDbAsync(async db =>
        {
            (await db.MaterialRateRevisions.AnyAsync(item => item.Id == revisionId)).Should().BeFalse();
            (await db.MaterialRateLines.AnyAsync(item => item.RevisionId == revisionId)).Should().BeFalse();
        });
    }

    [Fact]
    public async Task Delete_MissingCatalog_ReturnsNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));

        (await Client.DeleteAsync("/api/material-rate-catalogs/2147483647"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_CatalogUsedByQuote_ReturnsLocalizedConflictAndPreservesCatalog()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "DELETE-BLOCK-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var createResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            code,
            name = "Danh mục đang được sử dụng",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(createResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2026-09-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();
        await WithDbAsync(async db =>
        {
            db.Quotes.Add(new NihomeBackend.Models.Quote
            {
                Code = "QT-DELETE-BLOCK-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(),
                OpportunityId = 1,
                MaterialRateRevisionId = revisionId,
            });
            await db.SaveChangesAsync();
        });

        var response = await Client.DeleteAsync($"/api/material-rate-catalogs/{catalogId}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadJsonAsync(response)).GetProperty("messageKey").GetString()
            .Should().Be("materialRates.catalog.deleteBlocked");
        (await Client.GetAsync($"/api/material-rate-catalogs/{catalogId}"))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task List_WithCatalogType_ReturnsOnlyMatchingCatalogsAndSerializesType()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var investmentCode = $"INV-{suffix}";
        var boqCode = $"BOQ-{suffix}";

        (await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "InvestmentRate",
            code = investmentCode,
            name = "Suất đầu tư kiểm thử",
            currency = "VND",
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var createBoqResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "Boq",
            code = boqCode,
            name = "BOQ kiểm thử",
            currency = "VND",
        });
        createBoqResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadJsonAsync(createBoqResponse)).GetProperty("catalogType").GetString().Should().Be("Boq");

        var response = await Client.GetAsync("/api/material-rate-catalogs?catalogType=Boq");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var catalogs = await ReadJsonAsync(response);
        catalogs.EnumerateArray().Should().OnlyContain(catalog =>
            catalog.GetProperty("catalogType").GetString() == "Boq");
        catalogs.EnumerateArray().Should().Contain(catalog =>
            catalog.GetProperty("code").GetString() == boqCode);
        catalogs.EnumerateArray().Should().NotContain(catalog =>
            catalog.GetProperty("code").GetString() == investmentCode);
    }

    [Fact]
    public async Task CsvTemplate_ForBoq_ReturnsBoqHeaders()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));

        var response = await Client.GetAsync("/api/material-rate-catalogs/csv-template?catalogType=Boq");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentDisposition?.FileNameStar.Should().Be("boq-rate-template.csv");
        (await response.Content.ReadAsStringAsync()).TrimStart('\uFEFF').Should()
            .Be("ItemCode,ItemName,Unit,Quantity,UnitPrice\r\n");
    }

    [Fact]
    public async Task Create_WithUnsupportedCatalogType_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));

        var response = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = 99,
            code = "INVALID-TYPE",
            name = "Danh mục sai loại",
            currency = "VND",
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BoqLifecycle_ImportsApprovesAndReturnsTypedEffectiveRevision()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "BOQ-LIFE-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "Boq",
            code,
            name = "Danh mục BOQ kiểm thử",
            currency = "VND",
        });
        catalogResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();

        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2026-09-01",
            effectiveTo = "2026-12-31",
        });
        revisionResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var revision = await ReadJsonAsync(revisionResponse);
        revision.GetProperty("catalogType").GetString().Should().Be("Boq");
        var revisionId = revision.GetProperty("id").GetInt32();

        const string csv = "ItemCode,ItemName,Unit,Quantity,UnitPrice\r\nBOQ-01,Concrete,m3,2.5,160\r\n";
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent(csv, Encoding.UTF8, "text/csv"), "file", "boq-rates.csv");
        var importResponse = await Client.PostAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/import",
            multipart);
        importResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(importResponse)).GetProperty("importedCount").GetInt32().Should().Be(1);

        (await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/approve",
            new { note = "Đã kiểm tra BOQ" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var effectiveResponse = await Client.GetAsync(
            $"/api/material-rate-catalogs/{catalogId}/effective?onDate=2026-09-01");
        effectiveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var effective = await ReadJsonAsync(effectiveResponse);
        effective.GetProperty("catalogType").GetString().Should().Be("Boq");
        effective.GetProperty("status").GetString().Should().Be("Approved");
        ReadDecimalString(effective.GetProperty("totalAmount")).Should().Be(400m);
        ReadDecimalString(effective.GetProperty("lines")[0].GetProperty("quantity")).Should().Be(2.5m);
        ReadDecimalString(effective.GetProperty("lines")[0].GetProperty("amountPerSqm")).Should().Be(400m);
    }

    [Fact]
    public async Task BoqLines_CreateUpdateDelete_RoundTripsAuthoritativeRevision()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "Boq",
            code = "BOQ-LINES-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            name = "BOQ thi công móng nhà phố",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2027-01-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();
        var lineUrl = $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/lines";

        var createConcreteResponse = await Client.PostAsJsonAsync(lineUrl, new
        {
            itemCode = "BT-MONG-M300",
            itemName = "Bê tông móng đá 1x2 mác 300",
            unit = "m3",
            quantity = "12.3456",
            unitPrice = "1500000.25",
        });
        createConcreteResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createConcreteResponse);
        ReadDecimalString(created.GetProperty("totalAmount")).Should().Be(18_518_403.0864m);
        var concreteLineId = created.GetProperty("lines")[0].GetProperty("id").GetInt32();
        var createSteelResponse = await Client.PostAsJsonAsync(lineUrl, new
        {
            itemCode = "CT-THEP-MONG",
            itemName = "Gia công, lắp dựng cốt thép móng",
            unit = "kg",
            quantity = 850.25m,
            unitPrice = 18_750.50m,
        });
        createSteelResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var updateResponse = await Client.PutAsJsonAsync($"{lineUrl}/{concreteLineId}", new
        {
            itemCode = "BT-MONG-M300",
            itemName = "Bê tông móng đá 1x2 mác 300, bơm cần",
            unit = "m3",
            quantity = 12.5m,
            unitPrice = 1_520_000m,
        });
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await ReadJsonAsync(updateResponse);
        updated.GetProperty("lines")[0].GetProperty("sortOrder").GetInt32().Should().Be(1);
        ReadDecimalString(updated.GetProperty("lines")[0].GetProperty("amountPerSqm")).Should().Be(19_000_000m);

        var deleteResponse = await Client.DeleteAsync($"{lineUrl}/{concreteLineId}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var afterDelete = await ReadJsonAsync(deleteResponse);
        afterDelete.GetProperty("lines").GetArrayLength().Should().Be(1);
        afterDelete.GetProperty("lines")[0].GetProperty("materialCode").GetString().Should().Be("CT-THEP-MONG");
        afterDelete.GetProperty("lines")[0].GetProperty("sortOrder").GetInt32().Should().Be(1);
        ReadDecimalString(afterDelete.GetProperty("totalAmount")).Should().Be(15_942_612.625m);
        await WithDbAsync(async db =>
        {
            var persisted = await db.MaterialRateLines.SingleAsync(item => item.RevisionId == revisionId);
            persisted.MaterialCode.Should().Be("CT-THEP-MONG");
            persisted.SortOrder.Should().Be(1);
            (await db.MaterialRateLines.AnyAsync(item => item.Id == concreteLineId)).Should().BeFalse();
        });

        var expectedActions = new[] { "material-rate-line.create", "material-rate-line.update", "material-rate-line.delete" };
        IReadOnlyList<AuditLog> auditRows = [];
        for (var attempt = 0; attempt < 20 && !expectedActions.All(action => auditRows.Any(item => item.Action == action)); attempt++)
        {
            await Task.Delay(250);
            await WithDbAsync(async db =>
            {
                auditRows = await db.AuditLogs.AsNoTracking()
                    .Where(item => item.ResourceId == revisionId.ToString() && expectedActions.Contains(item.Action))
                    .ToListAsync();
            });
        }
        foreach (var expectedAction in expectedActions)
        {
            auditRows.Should().Contain(item => item.Action == expectedAction);
        }
        auditRows.Should().OnlyContain(item => item.ActorUserId.HasValue && item.ResourceType == "MaterialRateRevision");
        auditRows.Should().OnlyContain(item => !string.IsNullOrWhiteSpace(item.NewValueJson));
    }

    [Fact]
    public async Task InvestmentLines_CreateUpdateDelete_RoundTripDecimalStringsAndAudit()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "InvestmentRate",
            code = "INV-LINES-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            name = "Suất đầu tư nhà phố",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2027-01-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();
        var lineUrl = $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/investment-lines";

        var createResponse = await Client.PostAsJsonAsync(lineUrl, new
        {
            materialCode = "VL-XM-PC40",
            materialName = "Xi măng Portland PCB40",
            unit = "kg",
            normPerSqm = "2.500001",
            unitRate = "15000.2501",
            wastePercent = "5.1250",
        });

        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var created = await ReadJsonAsync(createResponse);
        var lineId = created.GetProperty("lines")[0].GetProperty("id").GetInt32();
        ReadDecimalString(created.GetProperty("lines")[0].GetProperty("normPerSqm")).Should().Be(2.500001m);
        ReadDecimalString(created.GetProperty("lines")[0].GetProperty("unitRate")).Should().Be(15000.2501m);
        ReadDecimalString(created.GetProperty("lines")[0].GetProperty("wastePercent")).Should().Be(5.125m);
        ReadDecimalString(created.GetProperty("lines")[0].GetProperty("amountPerSqm")).Should().Be(39422.5481m);

        var updateResponse = await Client.PutAsJsonAsync($"{lineUrl}/{lineId}", new
        {
            materialCode = "VL-XM-PC40",
            materialName = "Xi măng PCB40 cập nhật",
            unit = "kg",
            normPerSqm = "3",
            unitRate = "20000.125",
            wastePercent = "2.5",
        });
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await ReadJsonAsync(updateResponse);
        ReadDecimalString(updated.GetProperty("totalRatePerSqm")).Should().Be(61500.3844m);

        var deleteResponse = await Client.DeleteAsync($"{lineUrl}/{lineId}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(deleteResponse)).GetProperty("lines").GetArrayLength().Should().Be(0);

        var expectedActions = new[] { "material-rate-line.create", "material-rate-line.update", "material-rate-line.delete" };
        IReadOnlyList<AuditLog> auditRows = [];
        for (var attempt = 0; attempt < 20 && auditRows.Count < expectedActions.Length; attempt++)
        {
            await Task.Delay(250);
            await WithDbAsync(async db =>
            {
                auditRows = await db.AuditLogs.AsNoTracking()
                    .Where(item => item.ResourceId == revisionId.ToString() && expectedActions.Contains(item.Action))
                    .ToListAsync();
            });
        }
        foreach (var expectedAction in expectedActions)
        {
            auditRows.Should().Contain(item => item.Action == expectedAction);
        }
    }

    [Fact]
    public async Task InvestmentLineMutations_AsRoleWithoutManagePermission_ReturnForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));
        var request = new
        {
            materialCode = "VL-01",
            materialName = "Vật liệu",
            unit = "kg",
            normPerSqm = 1,
            unitRate = 1,
            wastePercent = 0,
        };

        (await Client.PostAsJsonAsync("/api/material-rate-catalogs/1/revisions/1/investment-lines", request))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PutAsJsonAsync("/api/material-rate-catalogs/1/revisions/1/investment-lines/1", request))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.DeleteAsync("/api/material-rate-catalogs/1/revisions/1/investment-lines/1"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task BoqLineMutations_AsRoleWithoutManagePermission_ReturnForbidden()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));

        var request = new
        {
            itemCode = "BT-MONG",
            itemName = "Bê tông móng",
            unit = "m3",
            quantity = 1,
            unitPrice = 1,
        };

        (await Client.PostAsJsonAsync("/api/material-rate-catalogs/1/revisions/1/lines", request))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.PutAsJsonAsync("/api/material-rate-catalogs/1/revisions/1/lines/1", request))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.DeleteAsync("/api/material-rate-catalogs/1/revisions/1/lines/1"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateBoqLine_OnApprovedRevision_ReturnsLocalizedBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "Boq",
            code = "BOQ-LOCK-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            name = "BOQ đã chốt",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2027-02-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();
        var lineUrl = $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/lines";
        (await Client.PostAsJsonAsync(lineUrl, new
        {
            itemCode = "CT-DAT",
            itemName = "Đào đất móng bằng máy",
            unit = "m3",
            quantity = 25.5m,
            unitPrice = 85_000m,
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/approve",
            new { note = "Khóa BOQ sau kiểm tra" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await Client.PostAsJsonAsync(lineUrl, new
        {
            itemCode = "BT-LOT",
            itemName = "Bê tông lót móng",
            unit = "m3",
            quantity = 2,
            unitPrice = 1_100_000m,
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("messageKey").GetString()
            .Should().Be("materialRates.line.draftOnly");
    }

    [Fact]
    public async Task CreateBoqLine_WithMissingField_ReturnsLocalizedBusinessKey()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "Boq",
            code = "BOQ-VALIDATION-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            name = "BOQ kiểm tra dữ liệu",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2027-03-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();

        var response = await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/lines",
            new { itemName = "Bê tông móng", unit = "m3", quantity = 1, unitPrice = 1 });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("messageKey").GetString()
            .Should().Be("materialRates.line.validation.code");
    }

    [Fact]
    public async Task BoqLineMutations_WithMismatchedNestedIds_ReturnNotFound()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            catalogType = "Boq",
            code = "BOQ-IDS-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            name = "BOQ kiểm tra định danh",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var firstRevisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2027-04-01",
        });
        var firstRevisionId = (await ReadJsonAsync(firstRevisionResponse)).GetProperty("id").GetInt32();
        var request = new
        {
            itemCode = "BT-MONG",
            itemName = "Bê tông móng",
            unit = "m3",
            quantity = 1,
            unitPrice = 1_000_000,
        };
        var createLineResponse = await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{firstRevisionId}/lines", request);
        var lineId = (await ReadJsonAsync(createLineResponse)).GetProperty("lines")[0].GetProperty("id").GetInt32();
        var secondRevisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2028-04-01",
        });
        var secondRevisionId = (await ReadJsonAsync(secondRevisionResponse)).GetProperty("id").GetInt32();

        (await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{int.MaxValue}/revisions/{firstRevisionId}/lines", request))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.PutAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{secondRevisionId}/lines/{lineId}", request))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await Client.DeleteAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{secondRevisionId}/lines/{lineId}"))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Lifecycle_ImportsApprovesAndReturnsEffectiveRevision()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "RATE-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            code,
            name = "Đơn giá kiểm thử",
            currency = "VND",
            isActive = true,
        });
        catalogResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();

        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2026-09-01",
            effectiveTo = "2026-12-31",
        });
        revisionResponse.StatusCode.Should().Be(HttpStatusCode.Created);
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();

        const string csv = "MaterialCode,MaterialName,Unit,NormPerSqm,UnitRate,WastePercent\r\nVL-1,Keo dán gạch,kg,2.5,15000,5\r\n";
        using var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        multipart.Add(file, "file", "rates.csv");
        var importResponse = await Client.PostAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/import",
            multipart);
        importResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(importResponse)).GetProperty("importedCount").GetInt32().Should().Be(1);

        var approveResponse = await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/approve",
            new { note = "Đã kiểm tra" });
        approveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var effectiveResponse = await Client.GetAsync(
            $"/api/material-rate-catalogs/{catalogId}/effective?onDate=2026-12-31");
        effectiveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var effective = await ReadJsonAsync(effectiveResponse);
        effective.GetProperty("status").GetString().Should().Be("Approved");
        ReadDecimalString(effective.GetProperty("lines")[0].GetProperty("amountPerSqm")).Should().Be(39375m);
    }

    [Theory]
    [InlineData("vi", "Nhập liệu", "BIỂU MẪU ĐỊNH MỨC VÀ ĐƠN GIÁ VẬT LIỆU", "NICON-Bieu-mau-dinh-muc-don-gia.xlsx")]
    [InlineData("en", "Entry", "MATERIAL NORM AND RATE FORM", "NICON-Material-Rate-Form.xlsx")]
    [InlineData("zh", "录入", "材料定额与单价表", "NICON-材料定额单价表.xlsx")]
    [InlineData("ja", "入力", "材料基準量・単価フォーム", "NICON-材料基準単価表.xlsx")]
    public async Task ExcelTemplate_IsLocalizedFormattedAndImportable(
        string language,
        string entrySheetName,
        string title,
        string fileName)
    {
        using (var scope = Factory.Services.CreateScope())
        {
            TranslationSeeder.Seed(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        }
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));

        var templateResponse = await Client.GetAsync($"/api/material-rate-catalogs/excel-template?language={language}");
        templateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        templateResponse.Content.Headers.ContentType?.MediaType.Should()
            .Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        templateResponse.Content.Headers.ContentDisposition?.FileNameStar.Should().Be(fileName);

        await using var templateStream = await templateResponse.Content.ReadAsStreamAsync();
        using var workbook = new XLWorkbook(templateStream);
        var entrySheet = workbook.Worksheet(entrySheetName);
        entrySheet.Cell("A1").GetString().Should().Be(title);
        entrySheet.Cell("A4").GetString().Should().NotContain("MaterialCode");
        entrySheet.Cell("A4").Style.Fill.BackgroundColor.ColorType.Should().NotBe(XLColorType.Indexed);
        entrySheet.Column(2).Width.Should().BeGreaterThan(30);
        workbook.Worksheets.Should().Contain(sheet => sheet.Name != entrySheetName && sheet.Visibility == XLWorksheetVisibility.Visible);
        workbook.Worksheet("_NICON").Visibility.Should().Be(XLWorksheetVisibility.VeryHidden);

        entrySheet.Cell("A5").Value = "VL-FORM-01";
        entrySheet.Cell("B5").Value = "Vật liệu từ biểu mẫu";
        entrySheet.Cell("C5").Value = "kg";
        entrySheet.Cell("D5").Value = 2.5;
        entrySheet.Cell("E5").Value = 15000;
        entrySheet.Cell("F5").Value = 5;
        await using var completedForm = new MemoryStream();
        workbook.SaveAs(completedForm);
        var workbookBytes = completedForm.ToArray();

        var code = "PACKAGE-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            code,
            name = "Đơn giá từ gói mẫu",
            currency = "VND",
            isActive = true,
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2026-09-01",
            effectiveTo = "2026-12-31",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();

        using var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent(workbookBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        multipart.Add(file, "file", fileName);
        var importResponse = await Client.PostAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/import",
            multipart);
        importResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadJsonAsync(importResponse)).GetProperty("importedCount").GetInt32().Should().Be(1);

        (await Client.PostAsJsonAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/approve",
            new { note = "Đã kiểm tra gói dữ liệu khách hàng" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var effectiveResponse = await Client.GetAsync(
            $"/api/material-rate-catalogs/{catalogId}/effective?onDate=2026-09-01");
        effectiveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var effective = await ReadJsonAsync(effectiveResponse);
        effective.GetProperty("lines").GetArrayLength().Should().Be(1);
        ReadDecimalString(effective.GetProperty("lines")[0].GetProperty("amountPerSqm")).Should().Be(39375m);
    }

    [Fact]
    public async Task ExcelTemplate_WithoutAuthentication_ReturnsUnauthorized()
    {
        (await Client.GetAsync("/api/material-rate-catalogs/excel-template?language=vi"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("csv-template?catalogType=InvestmentRate")]
    [InlineData("excel-template?language=en")]
    [InlineData("template-package?language=en")]
    public async Task TemplateDownloads_WithoutViewPermission_ReturnForbidden(string template)
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "ARCHITECT"));

        (await Client.GetAsync($"/api/material-rate-catalogs/{template}"))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ExcelTemplate_WithUnsupportedLanguage_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));

        (await Client.GetAsync("/api/material-rate-catalogs/excel-template?language=fr"))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Import_WithEmptyFile_ReturnsLocalizedValidationKey()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new ByteArrayContent([]), "file", "empty.csv");

        var response = await Client.PostAsync("/api/material-rate-catalogs/1/revisions/1/import", multipart);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response)).GetProperty("errors")[0].GetProperty("messageKey").GetString()
            .Should().Be("materialRates.validation.csvEmpty");
    }

    [Fact]
    public async Task Import_WithOversizedFile_ReturnsLocalizedValidationArguments()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new ByteArrayContent(new byte[5 * 1024 * 1024 + 1]), "file", "oversized.xlsx");

        var response = await Client.PostAsync("/api/material-rate-catalogs/1/revisions/1/import", multipart);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var error = (await ReadJsonAsync(response)).GetProperty("errors")[0];
        error.GetProperty("messageKey").GetString().Should().Be("materialRates.validation.maxBytes");
        error.GetProperty("messageArgs").GetProperty("max").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task Import_WithAnyInvalidRow_ReturnsBadRequestWithoutPersistingLines()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "ATOMIC-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalogResponse = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new
        {
            code,
            name = "Kiểm thử nguyên tử",
            currency = "VND",
        });
        var catalogId = (await ReadJsonAsync(catalogResponse)).GetProperty("id").GetInt32();
        var revisionResponse = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new
        {
            effectiveFrom = "2026-09-01",
        });
        var revisionId = (await ReadJsonAsync(revisionResponse)).GetProperty("id").GetInt32();

        const string csv = "MaterialCode,MaterialName,Unit,NormPerSqm,UnitRate,WastePercent\nOK,Hợp lệ,kg,1,100,0\nBAD,Sai,kg,1,12,5,0";
        using var multipart = new MultipartFormDataContent();
        multipart.Add(new StringContent(csv, Encoding.UTF8, "text/csv"), "file", "invalid.csv");
        var response = await Client.PostAsync(
            $"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/import",
            multipart);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var detail = await Client.GetAsync($"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}");
        detail.EnsureSuccessStatusCode();
        (await ReadJsonAsync(detail)).GetProperty("lines").GetArrayLength().Should().Be(0);
    }

    private static decimal ReadDecimalString(JsonElement element)
    {
        element.ValueKind.Should().Be(JsonValueKind.String);
        return decimal.Parse(element.GetString()!, CultureInfo.InvariantCulture);
    }

    [Fact]
    public async Task BoqWorkbook_PreviewAndImport_ReplacesDraftLinesAndKeepsProvenance()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "BOQ-WB-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalog = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new { catalogType = "Boq", code, name = "BOQ nhà xưởng mẫu", currency = "VND", isActive = true });
        catalog.EnsureSuccessStatusCode();
        var catalogId = (await ReadJsonAsync(catalog)).GetProperty("id").GetInt32();
        var revision = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new { effectiveFrom = "2026-10-01" });
        revision.EnsureSuccessStatusCode();
        var revisionId = (await ReadJsonAsync(revision)).GetProperty("id").GetInt32();

        var bytes = CreateMultiSheetBoq();
        using var previewContent = WorkbookContent(bytes, "BOQ-nha-xuong.xlsx");
        var previewResponse = await Client.PostAsync($"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/boq-workbook/preview", previewContent);
        previewResponse.EnsureSuccessStatusCode();
        var preview = await ReadJsonAsync(previewResponse);
        preview.GetProperty("sheets").GetArrayLength().Should().Be(2);
        preview.GetProperty("sheets")[1].GetProperty("descriptionColumn").GetInt32().Should().Be(2);
        preview.GetProperty("sheets")[1].GetProperty("candidateCount").GetInt32().Should().Be(2);
        preview.GetProperty("sheets")[1].GetProperty("columns")[1].GetProperty("label").GetString().Should().Contain("Description");
        preview.GetProperty("sheets")[1].GetProperty("previewRows")[0].GetProperty("cells").GetProperty("2").GetString().Should().Be("PHẦN MÓNG");

        var mappings = new[]
        {
            new { sheetName = "Tổng hợp", include = false, headerRow = 1, itemCodeColumn = (int?)null, descriptionColumn = 1, unitColumn = 2, quantityColumn = 3, unitPriceColumn = 4 },
            new { sheetName = "Nhà xưởng", include = true, headerRow = 3, itemCodeColumn = (int?)1, descriptionColumn = 2, unitColumn = 3, quantityColumn = 4, unitPriceColumn = 5 },
        };
        using var importContent = WorkbookContent(bytes, "BOQ-nha-xuong.xlsx");
        importContent.Add(new StringContent(preview.GetProperty("sourceHash").GetString()!), "sourceHash");
        importContent.Add(new StringContent(JsonSerializer.Serialize(mappings)), "mappingsJson");
        var importResponse = await Client.PostAsync($"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/boq-workbook/import", importContent);
        importResponse.EnsureSuccessStatusCode();
        var imported = await ReadJsonAsync(importResponse);
        imported.GetProperty("lines").GetArrayLength().Should().Be(2);
        imported.GetProperty("importSourceFileName").GetString().Should().Be("BOQ-nha-xuong.xlsx");
        imported.GetProperty("importSourceHash").GetString().Should().Be(preview.GetProperty("sourceHash").GetString());
    }

    [Fact]
    public async Task BoqWorkbook_ImportChangedFile_ReturnsBadRequestAndKeepsDraftEmpty()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "BOQ-HASH-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalog = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new { catalogType = "Boq", code, name = "BOQ kiểm tra file", currency = "VND", isActive = true });
        var catalogId = (await ReadJsonAsync(catalog)).GetProperty("id").GetInt32();
        var revision = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new { effectiveFrom = "2026-10-01" });
        var revisionId = (await ReadJsonAsync(revision)).GetProperty("id").GetInt32();
        using var content = WorkbookContent(CreateMultiSheetBoq(), "changed.xlsx");
        content.Add(new StringContent(new string('0', 64)), "sourceHash");
        content.Add(new StringContent("[]"), "mappingsJson");

        (await Client.PostAsync($"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/boq-workbook/import", content)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var detail = await Client.GetAsync($"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}");
        (await ReadJsonAsync(detail)).GetProperty("lines").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task BoqWorkbook_PreviewWithExternalLink_ReturnsBadRequest()
    {
        await AuthTestHelper.AuthenticateAsync(Client, client => AuthTestHelper.LoginAsRoleAsync(client, "DEPT_HEAD:CRM"));
        var code = "BOQ-SAFE-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var catalog = await Client.PostAsJsonAsync("/api/material-rate-catalogs", new { catalogType = "Boq", code, name = "BOQ kiểm tra an toàn", currency = "VND", isActive = true });
        var catalogId = (await ReadJsonAsync(catalog)).GetProperty("id").GetInt32();
        var revision = await Client.PostAsJsonAsync($"/api/material-rate-catalogs/{catalogId}/revisions", new { effectiveFrom = "2026-10-01" });
        var revisionId = (await ReadJsonAsync(revision)).GetProperty("id").GetInt32();
        var bytes = CreateMultiSheetBoq();
        using (var stream = new MemoryStream())
        {
            stream.Write(bytes);
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
                archive.CreateEntry("xl/externalLinks/externalLink1.xml");
            bytes = stream.ToArray();
        }
        using var content = WorkbookContent(bytes, "external-link.xlsx");

        var response = await Client.PostAsync($"/api/material-rate-catalogs/{catalogId}/revisions/{revisionId}/boq-workbook/preview", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static MultipartFormDataContent WorkbookContent(byte[] bytes, string name)
    {
        var multipart = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        multipart.Add(file, "file", name);
        return multipart;
    }

    private static byte[] CreateMultiSheetBoq()
    {
        using var workbook = new XLWorkbook();
        workbook.Worksheets.Add("Tổng hợp").Cell("A1").Value = "TỔNG GIÁ TRỊ";
        var detail = workbook.Worksheets.Add("Nhà xưởng");
        detail.Cell("A3").Value = "Item code"; detail.Cell("B3").Value = "Description"; detail.Cell("C3").Value = "Unit"; detail.Cell("D3").Value = "Quantity"; detail.Cell("E3").Value = "Unit price";
        detail.Cell("A4").Value = "I"; detail.Cell("B4").Value = "PHẦN MÓNG";
        detail.Cell("A5").Value = "NX-01"; detail.Cell("B5").Value = "Bê tông móng"; detail.Cell("C5").Value = "m3"; detail.Cell("D5").Value = 10; detail.Cell("E5").Value = 1500000;
        detail.Cell("A6").Value = "NX-02"; detail.Cell("B6").Value = "Kết cấu thép"; detail.Cell("C6").Value = "kg"; detail.Cell("D6").Value = 20; detail.Cell("E6").Value = 25000;
        detail.Cell("B7").Value = "TỔNG CỘNG"; detail.Cell("E7").FormulaA1 = "SUM(E5:E6)";
        using var stream = new MemoryStream(); workbook.SaveAs(stream); return stream.ToArray();
    }
}
