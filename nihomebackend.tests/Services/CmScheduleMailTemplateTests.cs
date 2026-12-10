using NihomeBackend.Models;
using NihomeBackend.Services;

namespace nihomebackend.tests.Services;

public sealed class CmScheduleMailTemplateTests
{
    [Fact]
    public void DefaultTemplate_PassesServerValidation_AndRendersTheSample()
    {
        var template = ProjectScheduleEmailTemplates.Validate(
            CmScheduleMailService.DefaultSubject, CmScheduleMailService.DefaultBody);

        var rendered = CmScheduleMailService.Preview(template);

        Assert.Contains("Yêu cầu duyệt kế hoạch CM", rendered.Subject);
        Assert.Contains("PJ-2026-001", rendered.Body);
        Assert.Contains("Điều chỉnh tiến độ thi công", rendered.Body);
        Assert.DoesNotContain("{{", rendered.Body);
    }

    [Fact]
    public void Template_FallsBackToTheDefault_WhenNothingIsSaved()
    {
        var template = CmScheduleMailService.Template(new SiteSettings());

        Assert.Equal(CmScheduleMailService.DefaultSubject, template.Subject);
        Assert.Equal(CmScheduleMailService.DefaultBody, template.Body);
    }

    [Fact]
    public void Template_UpgradesOnlyThePreviousBuiltInBody()
    {
        var previous = new SiteSettings { CmScheduleEmailBodyTemplate = CmScheduleMailService.LegacyDefaultBody };
        var custom = new SiteSettings
        {
            CmScheduleEmailSubjectTemplate = "CM {{projectCode}}",
            CmScheduleEmailBodyTemplate = "<p>{{eventName}} {{recipientName}} {{projectCode}} {{projectName}} {{version}} {{changeReason}} {{changeSummary}}</p>",
        };

        Assert.Equal(CmScheduleMailService.DefaultBody, CmScheduleMailService.Template(previous).Body);
        Assert.Equal(custom.CmScheduleEmailBodyTemplate, CmScheduleMailService.Template(custom).Body);
    }

    [Fact]
    public void Validate_NamesTheMissingVariable()
    {
        var error = Assert.Throws<ArgumentException>(() => ProjectScheduleEmailTemplates.Validate(
            "CM", "<p>{{eventName}} {{recipientName}} {{projectCode}} {{projectName}} {{version}} {{changeReason}}</p>"));

        Assert.Contains("{{changeSummary}}", error.Message);
    }

    [Theory]
    [InlineData("<h2>{{eventName}}</h2>", "<h2>")]
    [InlineData("<p style=\"display:flex\">{{eventName}}</p>", "display")]
    [InlineData("<p><a href=\"x\">{{eventName}}</a></p>", "<a>")]
    [InlineData("<p>{{eventName}}", "cú pháp")]
    public void Validate_SaysWhichMarkupIsNotAllowed(string body, string expected)
    {
        var error = Assert.Throws<ArgumentException>(() => ProjectScheduleEmailTemplates.Validate("CM", body));

        Assert.Contains(expected, error.Message);
    }
}
