using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NihomeBackend.Data;
using NihomeBackend.Models;
using NihomeBackend.Models.Rbac;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>
/// The default quote approval flow (NICON approval matrix, 05/12/2026), run as the real actors:
/// <c>SALE</c> sends, <c>DEPT_HEAD:CRM</c> checks (step 1), <c>BGD</c> approves (step 2). The quote
/// must belong to <c>SALE</c>. <c>DEPT_HEAD:PROCUREMENT</c> is the outsider of the flow.
/// </summary>
internal static class QuoteApprovalTestHelper
{
    public const string Sender = "SALE";

    /// <summary>The approver of each default step, in order.</summary>
    public static readonly string[] DefaultApprovers = ["DEPT_HEAD:CRM", "BGD"];

    /// <summary>
    /// Whoever made a quote never approves it, so a quote the Kinh doanh head entered for the salesperson
    /// cannot be checked by them. Records the owner as the maker, as when the salesperson enters it.
    /// </summary>
    public static async Task MakeOwnerTheCreatorAsync(AppDbContext db, int quoteId)
    {
        var quote = await db.Quotes.SingleAsync(item => item.Id == quoteId);
        quote.CreatedByUserId = quote.OwnerUserId;
        await db.SaveChangesAsync();
    }

    /// <summary>Sends the quote as <see cref="Sender"/> to the default approvers, picked from the approval chain.</summary>
    public static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, int quoteId, string rowVersion)
    {
        var prior = client.DefaultRequestHeaders.Authorization;
        try
        {
            await AuthTestHelper.AuthenticateAsync(client, actor => AuthTestHelper.LoginAsRoleAsync(actor, Sender));
            return await SubmitToAsync(client, quoteId, rowVersion, await ApproverIdsAsync(client, quoteId, DefaultApprovers));
        }
        finally { client.DefaultRequestHeaders.Authorization = prior; }
    }

    /// <summary>Previews and sends the quote as the signed-in user, one chosen person per step.</summary>
    public static async Task<HttpResponseMessage> SubmitToAsync(
        HttpClient client, int quoteId, string rowVersion, params int[] approverUserIds)
    {
        var preview = await client.PostAsJsonAsync($"/api/quotes/{quoteId}/approval-email-preview",
            new { approverUserIds, rowVersion });
        if (!preview.IsSuccessStatusCode) return preview;
        using var previewBody = JsonDocument.Parse(await preview.Content.ReadAsStringAsync());
        return await client.PostAsJsonAsync($"/api/quotes/{quoteId}/submit", new
        {
            approverUserIds,
            rowVersion,
            previewToken = previewBody.RootElement.GetProperty("previewToken").GetString(),
        });
    }

    /// <summary>
    /// The seeded holder of each role, found among the candidates of the matching step of the chain the
    /// signed-in user would send. Fails with the chain when a holder is not offered.
    /// </summary>
    public static async Task<int[]> ApproverIdsAsync(HttpClient client, int quoteId, params string[] roleReferences)
    {
        using var response = await client.GetAsync($"/api/quotes/{quoteId}/approval-chain");
        var json = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(json);
        using var chain = JsonDocument.Parse(json);
        var steps = chain.RootElement.EnumerateArray().ToList();
        steps.Should().HaveCount(roleReferences.Length, json);
        return roleReferences.Select((role, index) =>
        {
            var email = TestDataSeeder.BusinessRoleEmail(role);
            var candidate = steps[index].GetProperty("candidates").EnumerateArray()
                .FirstOrDefault(item => item.GetProperty("email").GetString() == email);
            return candidate.ValueKind == JsonValueKind.Object
                ? candidate.GetProperty("id").GetInt32()
                : throw new InvalidOperationException($"{role} is not a candidate of step {index + 1}: {json}");
        }).ToArray();
    }

    /// <summary>
    /// Approves both default steps in turn, as <c>DEPT_HEAD:CRM</c> and then <c>BGD</c>. Returns the
    /// response of the last step, or the first refusal.
    /// </summary>
    public static async Task<HttpResponseMessage> ApproveAsync(
        HttpClient client, int quoteId, string rowVersion, string? note = null)
    {
        var prior = client.DefaultRequestHeaders.Authorization;
        try
        {
            HttpResponseMessage? response = null;
            foreach (var role in DefaultApprovers)
            {
                await AuthTestHelper.AuthenticateAsync(client, actor => AuthTestHelper.LoginAsRoleAsync(actor, role));
                response = await client.PostAsJsonAsync($"/api/quotes/{quoteId}/approve", new { rowVersion, note });
                if (!response.IsSuccessStatusCode) return response;
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                rowVersion = body.RootElement.GetProperty("rowVersion").GetString()!;
            }
            return response!;
        }
        finally { client.DefaultRequestHeaders.Authorization = prior; }
    }

    /// <summary>Gives <c>SALE</c> the approval permission, or takes it back, for a test about staff who may check.</summary>
    public static async Task SetSaleMayApproveAsync(AppDbContext db, bool granted)
    {
        var roleId = await db.Roles.Where(role => role.Code == Sender).Select(role => role.Id).SingleAsync();
        // Approving a quote takes the right to decide, and the sender's role listed at the first step.
        var permissionId = await db.Permissions
            .Where(item => item.Module == "crm.quotes" && item.Action == "approve").Select(item => item.Id).SingleAsync();
        var grants = await db.RolePermissions
            .Where(item => item.RoleId == roleId && item.PermissionId == permissionId).ToListAsync();
        if (granted && grants.Count == 0)
            db.RolePermissions.Add(new RolePermission { RoleId = roleId, PermissionId = permissionId });
        else if (!granted)
            db.RolePermissions.RemoveRange(grants);

        var workflow = await db.WorkflowConfigs.SingleOrDefaultAsync(item => item.Module == "quotes" && item.Action == "approve");
        if (workflow is null)
        {
            // No row yet: the code default is the two default steps, so write exactly those.
            workflow = new WorkflowConfig
            {
                Module = "quotes",
                Action = "approve",
                Name = "Duyệt báo giá",
                IsActive = true,
                StepsJson = """[{"order":1,"name":"Phòng Kinh doanh kiểm tra","approverRoles":["DEPT_HEAD:CRM"],"slaHours":24},{"order":2,"name":"Ban Giám đốc phê duyệt","approverRoles":["BGD"],"slaHours":48}]""",
            };
            db.WorkflowConfigs.Add(workflow);
        }
        var steps = System.Text.Json.Nodes.JsonNode.Parse(workflow.StepsJson)!.AsArray();
        var roles = steps[0]!["approverRoles"]!.AsArray();
        var listed = roles.Any(role => role!.GetValue<string>() == Sender);
        if (granted && !listed) roles.Add(Sender);
        else if (!granted && listed) roles.Remove(roles.First(role => role!.GetValue<string>() == Sender));
        workflow.StepsJson = steps.ToJsonString();
        await db.SaveChangesAsync();
    }
}
