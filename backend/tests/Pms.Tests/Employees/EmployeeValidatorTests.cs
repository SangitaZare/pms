using FluentValidation.TestHelper;
using Pms.Application.Employees;
using Pms.Domain.Common;
using Pms.Infrastructure.Identity;

namespace Pms.Tests.Employees;

public class EmployeeValidatorTests
{
    // 3 Nov 2026, 09:30 IST
    private static readonly TimeProvider Clock = new FixedClock(new DateTimeOffset(2026, 11, 3, 4, 0, 0, TimeSpan.Zero));
    private readonly SaveEmployeeRequestValidator _validator = new(Clock);

    private static SaveEmployeeRequest Valid() => new(
        "Aisha", "Khan", "aisha.khan@company.com", "9876543210", 1, "Product Designer",
        new DateOnly(2026, 11, 3), new DateOnly(1999, 3, 15), Roles.Employee);

    [Fact]
    public void A_fully_valid_request_passes() => _validator.TestValidate(Valid()).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("", false)]
    [InlineData("A", false)]
    [InlineData("Al", true)]
    [InlineData("Mary Ann", true)]
    [InlineData("O'Brien", true)]
    [InlineData("A. K.", true)]
    [InlineData("Rahul2", false)]
    [InlineData("Rahul@", false)]
    [InlineData("  ", false)]
    [InlineData(". .", false)]            // punctuation alone is not a name
    [InlineData("José", true)]
    public void First_name_rules(string name, bool ok)
    {
        var result = _validator.TestValidate(Valid() with { FirstName = name });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.FirstName);
        else result.ShouldHaveValidationErrorFor(x => x.FirstName);
    }

    [Fact]
    public void Names_longer_than_50_are_rejected()
    {
        _validator.TestValidate(Valid() with { LastName = new string('a', 51) }).ShouldHaveValidationErrorFor(x => x.LastName);
        _validator.TestValidate(Valid() with { LastName = new string('a', 50) }).ShouldNotHaveValidationErrorFor(x => x.LastName);
    }

    [Theory]
    [InlineData("9876543210", true)]
    [InlineData("98765 43210", true)]
    [InlineData("98765-43210", true)]
    [InlineData("6000000000", true)]
    [InlineData("5876543210", false)]   // must start 6-9
    [InlineData("987654321", false)]    // 9 digits
    [InlineData("98765432100", false)]  // 11 digits
    [InlineData("98765abcde", false)]
    [InlineData("+919876543210", false)]
    [InlineData("", false)]
    public void Mobile_rules(string mobile, bool ok)
    {
        var result = _validator.TestValidate(Valid() with { Mobile = mobile });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Mobile);
        else result.ShouldHaveValidationErrorFor(x => x.Mobile);
    }

    [Theory]
    [InlineData("a@b.co", true)]
    [InlineData("not-an-email", false)]
    [InlineData("a@", false)]
    [InlineData("", false)]
    public void Email_rules(string email, bool ok)
    {
        var result = _validator.TestValidate(Valid() with { Email = email });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Email);
        else result.ShouldHaveValidationErrorFor(x => x.Email);
    }

    [Theory]
    [InlineData("2026-12-03", true)]   // exactly 30 days ahead
    [InlineData("2026-12-04", false)]  // 31 days ahead
    [InlineData("2020-01-01", true)]   // past joining dates are fine
    [InlineData("0001-01-01", false)]  // missing
    public void Joining_date_rules(string date, bool ok)
    {
        var result = _validator.TestValidate(Valid() with { DateOfJoining = DateOnly.Parse(date) });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.DateOfJoining);
        else result.ShouldHaveValidationErrorFor(x => x.DateOfJoining);
    }

    [Theory]
    [InlineData("2008-11-03", true)]   // turns 18 today
    [InlineData("2008-11-04", false)]  // turns 18 tomorrow
    [InlineData("1926-11-03", true)]   // 100 years
    [InlineData("1900-01-01", false)]
    [InlineData("0001-01-01", false)]
    public void Birth_date_rules(string date, bool ok)
    {
        var result = _validator.TestValidate(Valid() with { DateOfBirth = DateOnly.Parse(date) });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.DateOfBirth);
        else result.ShouldHaveValidationErrorFor(x => x.DateOfBirth);
    }

    [Fact]
    public void Today_is_the_IST_date_not_the_UTC_date()
    {
        // 11:00 PM UTC on 3 Nov is already 4 Nov in India, so someone born 4 Nov 2008 is 18 there.
        var lateUtc = new SaveEmployeeRequestValidator(new FixedClock(new DateTimeOffset(2026, 11, 3, 23, 0, 0, TimeSpan.Zero)));
        lateUtc.TestValidate(Valid() with { DateOfBirth = new DateOnly(2008, 11, 4) }).ShouldNotHaveValidationErrorFor(x => x.DateOfBirth);
    }

    [Theory]
    [InlineData("Employee", true)]
    [InlineData("HR", true)]
    [InlineData("Manager", false)]
    [InlineData("employee", false)]
    [InlineData("", false)]
    public void Role_rules(string role, bool ok)
    {
        var result = _validator.TestValidate(Valid() with { Role = role });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.Role);
        else result.ShouldHaveValidationErrorFor(x => x.Role);
    }

    [Fact]
    public void Department_and_designation_are_required()
    {
        _validator.TestValidate(Valid() with { DepartmentId = 0 }).ShouldHaveValidationErrorFor(x => x.DepartmentId);
        _validator.TestValidate(Valid() with { Designation = "x" }).ShouldHaveValidationErrorFor(x => x.Designation);
        _validator.TestValidate(Valid() with { Designation = new string('d', 101) }).ShouldHaveValidationErrorFor(x => x.Designation);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(101, false)]
    public void List_query_page_size_is_bounded(int pageSize, bool ok)
    {
        var result = new EmployeeListQueryValidator().TestValidate(new EmployeeListQuery(PageSize: pageSize));
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.PageSize);
        else result.ShouldHaveValidationErrorFor(x => x.PageSize);
    }

    [Fact]
    public void Generated_temporary_passwords_always_meet_the_policy()
    {
        var policy = new PasswordRulesProbe();
        for (var i = 0; i < 500; i++)
        {
            var password = TemporaryPassword.Generate();
            Assert.True(policy.IsStrong(password), password);
            Assert.Equal(12, password.Length);
        }
        Assert.Equal(500, Enumerable.Range(0, 500).Select(_ => TemporaryPassword.Generate()).Distinct().Count());
    }

    private sealed class PasswordRulesProbe
    {
        public bool IsStrong(string p) => p.Length >= 8 && p.Any(char.IsUpper) && p.Any(char.IsLower)
            && p.Any(char.IsDigit) && p.Any(c => !char.IsLetterOrDigit(c));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
