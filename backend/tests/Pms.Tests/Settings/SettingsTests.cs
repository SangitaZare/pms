using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Pms.Application.Attendance;
using Pms.Application.Settings;
using Pms.Domain.Enums;
using Pms.Infrastructure.Attendance;
using Pms.Infrastructure.Persistence;
using Pms.Tests.Support;

namespace Pms.Tests.Settings;

public class SettingsTests : TestWorld
{
    private readonly SettingsService _settings;
    private readonly AttendanceService _attendance;

    public SettingsTests()
    {
        var provider = new WorkSettingsProvider(Db);
        _settings = new SettingsService(Db, provider, Caller, Clock, NullLogger<SettingsService>.Instance);
        _attendance = new AttendanceService(Db, Caller, provider, new NotificationPublisher(Db), Clock, NullLogger<AttendanceService>.Instance);
        As(Admin);
    }

    private static readonly WorkSettingsDto Spec = new(480, 360, 240, 45, 15);

    // ---------- read and write ----------

    [Fact]
    public async Task With_nothing_stored_the_spec_defaults_are_returned()
    {
        Assert.Equal(Spec, await _settings.GetAsync());
    }

    [Fact]
    public async Task An_update_is_saved_and_read_back()
    {
        var saved = await _settings.UpdateAsync(new WorkSettingsDto(420, 300, 180, 60, 10));

        Assert.Equal(new WorkSettingsDto(420, 300, 180, 60, 10), saved);
        Assert.Equal(saved, await _settings.GetAsync());
        Assert.Equal(5, await Db.SystemSettings.CountAsync());
    }

    [Fact]
    public async Task Updating_again_changes_the_same_rows_and_only_stamps_what_changed()
    {
        await _settings.UpdateAsync(Spec);
        var before = await Db.SystemSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.UpdatedAtUtc);

        Clock.Advance(TimeSpan.FromHours(1));
        await _settings.UpdateAsync(Spec with { LunchLimitMinutes = 50 });

        var after = await Db.SystemSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.UpdatedAtUtc);
        Assert.Equal(5, after.Count);
        Assert.True(after["LunchLimitMinutes"] > before["LunchLimitMinutes"]);
        Assert.Equal(before["TeaLimitMinutes"], after["TeaLimitMinutes"]);   // untouched rows keep their time
    }

    [Fact]
    public async Task Saving_the_same_values_twice_is_harmless()
    {
        await _settings.UpdateAsync(Spec);
        Assert.Equal(Spec, await _settings.UpdateAsync(Spec));
    }

    [Fact]
    public async Task An_unreadable_stored_value_falls_back_to_the_default_instead_of_breaking_attendance()
    {
        Db.SystemSettings.Add(new Pms.Domain.Entities.SystemSetting { Key = "RequiredWorkMinutes", Value = "eight hours" });
        Db.SystemSettings.Add(new Pms.Domain.Entities.SystemSetting { Key = "TeaLimitMinutes", Value = "-5" });
        await Db.SaveChangesAsync();

        var read = await _settings.GetAsync();
        Assert.Equal(480, read.RequiredWorkMinutes);
        Assert.Equal(15, read.TeaLimitMinutes);
    }

    // ---------- the settings really change behaviour ----------

    [Fact]
    public async Task A_shorter_working_day_changes_what_counts_as_a_Full_Day()
    {
        await _settings.UpdateAsync(new WorkSettingsDto(420, 300, 180, 45, 15));   // 7h day
        As(Rahul);
        Clock.SetIst(2026, 11, 3, 9, 30);
        await _attendance.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 16, 30);                                          // exactly 7h

        var done = await _attendance.CheckOutAsync(confirmShortDay: false);          // no confirmation needed: it is a Full Day now
        Assert.Equal(AttendanceStatus.FullDay, done.Status);
    }

    [Fact]
    public async Task Changing_the_thresholds_does_not_rewrite_days_already_closed()
    {
        As(Rahul);
        Clock.SetIst(2026, 11, 3, 9, 30);
        await _attendance.CheckInAsync();
        Clock.SetIst(2026, 11, 3, 16, 30);
        await _attendance.CheckOutAsync(confirmShortDay: true);                      // 7h under the 8h rule: Short Day

        As(Admin);
        await _settings.UpdateAsync(new WorkSettingsDto(420, 300, 180, 45, 15));
        As(Rahul);

        Assert.Equal(AttendanceStatus.ShortDay, (await _attendance.GetTodayAsync()).Status);   // history is kept
    }

    [Fact]
    public async Task New_break_limits_apply_to_the_next_break()
    {
        await _settings.UpdateAsync(Spec with { TeaLimitMinutes = 10 });
        As(Rahul);
        Clock.SetIst(2026, 11, 3, 9, 30);
        await _attendance.CheckInAsync();
        await _attendance.StartBreakAsync(BreakType.Tea);
        Clock.Advance(TimeSpan.FromMinutes(12));

        Assert.True((await _attendance.EndBreakAsync()).Breaks.Single().ExceededLimit);
    }

    // ---------- validation ----------

    private readonly WorkSettingsDtoValidator _validator = new();

    [Fact]
    public void The_spec_defaults_are_valid() => _validator.TestValidate(Spec).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(960, true)]
    [InlineData(961, false)]
    [InlineData(0, false)]
    [InlineData(-480, false)]
    public void The_required_time_is_bounded(int minutes, bool ok)
    {
        var s = new WorkSettingsDto(minutes, Math.Max(1, minutes - 120), Math.Max(1, minutes - 240), 45, 15);
        var result = _validator.TestValidate(s);
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.RequiredWorkMinutes);
        else result.ShouldHaveValidationErrorFor(x => x.RequiredWorkMinutes);
    }

    [Fact]
    public void The_thresholds_must_descend_Required_then_Short_then_Half()
    {
        _validator.TestValidate(Spec with { ShortDayMinutes = 480 }).ShouldHaveValidationErrorFor(x => x.ShortDayMinutes);   // equal to required
        _validator.TestValidate(Spec with { ShortDayMinutes = 500 }).ShouldHaveValidationErrorFor(x => x.ShortDayMinutes);   // above required
        _validator.TestValidate(Spec with { HalfDayMinutes = 360 }).ShouldHaveValidationErrorFor(x => x.HalfDayMinutes);     // equal to short
        _validator.TestValidate(Spec with { HalfDayMinutes = 400 }).ShouldHaveValidationErrorFor(x => x.HalfDayMinutes);
        _validator.TestValidate(Spec with { ShortDayMinutes = 359 }).ShouldNotHaveValidationErrorFor(x => x.ShortDayMinutes);
        _validator.TestValidate(Spec with { HalfDayMinutes = 239 }).ShouldNotHaveValidationErrorFor(x => x.HalfDayMinutes);
    }

    [Fact]
    public void Thresholds_must_be_positive()
    {
        _validator.TestValidate(Spec with { ShortDayMinutes = 0 }).ShouldHaveValidationErrorFor(x => x.ShortDayMinutes);
        _validator.TestValidate(Spec with { HalfDayMinutes = 0 }).ShouldHaveValidationErrorFor(x => x.HalfDayMinutes);
        _validator.TestValidate(Spec with { HalfDayMinutes = -1 }).ShouldHaveValidationErrorFor(x => x.HalfDayMinutes);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(240, true)]
    [InlineData(241, false)]
    public void The_lunch_limit_is_bounded(int minutes, bool ok)
    {
        var result = _validator.TestValidate(Spec with { LunchLimitMinutes = minutes });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.LunchLimitMinutes);
        else result.ShouldHaveValidationErrorFor(x => x.LunchLimitMinutes);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void The_tea_limit_is_bounded(int minutes, bool ok)
    {
        var result = _validator.TestValidate(Spec with { TeaLimitMinutes = minutes });
        if (ok) result.ShouldNotHaveValidationErrorFor(x => x.TeaLimitMinutes);
        else result.ShouldHaveValidationErrorFor(x => x.TeaLimitMinutes);
    }

    [Fact]
    public void An_empty_request_is_rejected_field_by_field()
    {
        var result = _validator.TestValidate(new WorkSettingsDto(0, 0, 0, 0, 0));
        Assert.False(result.IsValid);
        result.ShouldHaveValidationErrorFor(x => x.RequiredWorkMinutes);
        result.ShouldHaveValidationErrorFor(x => x.LunchLimitMinutes);
        result.ShouldHaveValidationErrorFor(x => x.TeaLimitMinutes);
    }
}
