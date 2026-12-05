using NihomeBackend.Models.Rbac;
using Xunit;

namespace nihomebackend.tests.Services;

/// <summary>How an approval step's role text is read: a role, a department role, or "any member of a department".</summary>
public class RoleReferenceTests
{
    [Theory]
    [InlineData("BGD", "BGD", null, true)]
    [InlineData("BGD", "BGD", "CRM", true)]
    [InlineData("BGD", "SALE", "CRM", false)]
    [InlineData("DEPT_HEAD:PROCUREMENT", "DEPT_HEAD", "PROCUREMENT", true)]
    [InlineData("DEPT_HEAD:PROCUREMENT", "DEPT_HEAD", "CRM", false)]
    [InlineData("DEPT_HEAD:PROCUREMENT", "SALE", "PROCUREMENT", false)]
    public void Matches_KeepsTheMeaningOfRoleAndDepartmentRole(string text, string roleCode, string? departmentCode, bool expected) =>
        Assert.Equal(expected, RoleReference.Parse(text).Matches(roleCode, departmentCode));

    [Theory]
    [InlineData("SALE", "CRM", true)]
    [InlineData("DEPT_HEAD", "CRM", true)]
    [InlineData("sale", "crm", true)]
    [InlineData("SALE", "PROCUREMENT", false)]
    [InlineData("BGD", null, false)]
    public void Matches_AnyRoleOfADepartment_NeedsOnlyThatDepartment(string roleCode, string? departmentCode, bool expected)
    {
        var reference = RoleReference.Parse("*:CRM");

        Assert.True(reference.IsAnyRole);
        Assert.Equal(expected, reference.Matches(roleCode, departmentCode));
    }

    [Theory]
    [InlineData("SALE", "CRM")]
    [InlineData("*", "CRM")]
    [InlineData("*", null)]
    public void Matches_ABareStar_NamesNobody(string roleCode, string? departmentCode)
    {
        var reference = RoleReference.Parse("*");

        Assert.False(reference.IsAnyRole);
        Assert.False(reference.Matches(roleCode, departmentCode));
    }

    [Fact]
    public void Format_RoundTripsTheAnyRoleForm() =>
        Assert.Equal("*:CRM", RoleReference.Format(RoleReference.AnyRole, RoleGroupCodes.Crm));
}
