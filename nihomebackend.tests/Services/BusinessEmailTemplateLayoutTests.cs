using System.Net;
using System.Xml.Linq;
using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class BusinessEmailTemplateLayoutTests
{
    [Fact]
    public void BusinessDefaults_UseTheSameNiconLayout()
    {
        var bodies = new[]
        {
            EmailTemplateFormatter.DefaultQuoteBody,
            ContractReminderTemplates.RenewalBody,
            ContractReminderTemplates.EndBody,
        }.Concat(ApprovalEmailCatalog.All.Select(definition => definition.DefaultBody));

        foreach (var body in bodies)
        {
            AssertLayout(body);
            Assert.True(EmailTemplateFormatter.IsSafeQuoteHtml(body.Replace("<a href=\"{{link}}\">", "<span>")
                .Replace("</a>", "</span>")));
        }
    }

    [Fact]
    public void Baseline_WrapsEachEmailContentWithoutAnEditableLayoutSetting()
    {
        var settings = new SiteSettings();

        var contract = ContractReminderTemplates.Get(settings);

        Assert.All(new[] { contract.RenewalBody, contract.EndBody }, AssertLayout);
        Assert.Contains("{{contractNumber}}", contract.RenewalBody);

        var otp = EmailTemplateFormatter.BuildOtpEmail(null, null, "NICON", "123456");
        var application = EmailTemplateFormatter.BuildNewApplicationEmail(null, null, "NICON",
            "Kỹ sư MEP", "Thiết kế", "Nguyễn Văn An", "an@example.test", null, null, null,
            new DateTime(2026, 11, 5));
        AssertLayout(otp.body);
        Assert.Contains("123456", otp.body);
        AssertLayout(application.body);
        Assert.Contains("Kỹ sư MEP", application.body);

        var quote = EmailTemplateFormatter.BuildQuoteEmail(null, null,
            new Dictionary<string, string>
            {
                ["customerName"] = "Nhà máy An Phú",
                ["quoteCode"] = "BG-2026-01",
                ["opportunityName"] = "Thiết kế MEP",
                ["quoteLines"] = "Hạng mục MEP",
                ["discountPercent"] = "0",
                ["vatPercent"] = "8",
                ["grandTotal"] = "100,000,000",
                ["validUntil"] = "30/11/2026"
            });
        AssertLayout(quote.body);
        Assert.Contains("BG-2026-01", quote.body);
        Assert.Contains("Hạng mục MEP", quote.body);
    }

    [Theory]
    [InlineData("Renewal")]
    [InlineData("End")]
    public void ContractTemplates_RenderBrandedSafeHtmlWithEncodedCustomerAndContract(string kind)
    {
        var templates = ContractReminderTemplates.Get(null);
        var template = kind == "Renewal" ? templates.RenewalBody : templates.EndBody;
        Assert.Equal(template, ContractReminderTemplates.Validate(template, true));
        var contract = new Contract
        {
            ContractNumber = "HD-ANPHU-2026<&>",
            Customer = new Customer { Name = "Nhà máy An Phú <script>alert(1)</script> & NICON" },
            EndDate = new DateTime(2026, 11, 30)
        };

        var rendered = ContractReminderTemplates.Render(templates, kind, contract);

        AssertLayout(rendered.Body);
        Assert.Contains(WebUtility.HtmlEncode(contract.Customer.Name), rendered.Body);
        Assert.Contains(WebUtility.HtmlEncode(contract.ContractNumber), rendered.Body);
        Assert.Contains("30/11/2026", rendered.Body);
        Assert.Contains("Ngày kết thúc dự kiến", rendered.Body);
        Assert.DoesNotContain("<script>", rendered.Body);
        Assert.DoesNotContain("{{", rendered.Body);
        Assert.True(EmailTemplateFormatter.IsSafeQuoteHtml(rendered.Body));
    }

    [Fact]
    public void Apply_MovesAStoredCopyOfAnEarlierLayoutIntoTheCurrentOne()
    {
        const string stored = """
            <div><table role="presentation">
              <tr><td style="background:#e5394a"><div>NICON</div><div>NHẮC GIA HẠN</div></td></tr>
              <tr><td><p>Nội dung đã soạn</p></td></tr>
              <tr><td>Chân thư</td></tr>
            </table></div>
            """;

        var once = EmailTemplateBaseline.Apply(stored, "", "");

        AssertLayout(once);
        Assert.DoesNotContain("#e5394a", once);
        Assert.Contains("NHẮC GIA HẠN", once);
        Assert.Contains("Nội dung đã soạn", once);
        // The footer is HTML-encoded like every shell value, which turns "â" into an entity.
        Assert.Contains(System.Net.WebUtility.HtmlEncode("Chân thư"), once);
        var twice = XDocument.Parse(EmailTemplateBaseline.Apply(once, "", ""));
        Assert.True(XNode.DeepEquals(XDocument.Parse(once), twice));
    }

    private static void AssertLayout(string html)
    {
        var root = XDocument.Parse(html).Root!;
        Assert.Contains("font-family:Arial,sans-serif", root.Attribute("style")!.Value);
        var table = Assert.Single(root.Elements("table"));
        Assert.Equal("presentation", table.Attribute("role")!.Value);
        Assert.Equal("100%", table.Attribute("width")!.Value);
        Assert.Contains("max-width:600px", table.Attribute("style")!.Value);
        var rows = table.Elements("tr").ToList();
        Assert.Contains(rows[0].Element("td")!.Elements("div"),
            div => div.Attribute("style")!.Value.Contains("background:#d91e36", StringComparison.Ordinal));
        Assert.Contains("NICON", rows[0].Value);
        Assert.False(string.IsNullOrWhiteSpace(rows[^1].Value));
    }
}
