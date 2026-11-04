using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Pms.Application.Common;
using Pms.Application.Settings;
using Pms.Domain.Entities;
using Pms.Domain.Rules;

namespace Pms.Infrastructure.Persistence;

public class SettingsService(PmsDbContext db, IWorkSettingsProvider provider, ICurrentUser caller, TimeProvider clock, ILogger<SettingsService> log) : ISettingsService
{
    public async Task<WorkSettingsDto> GetAsync(CancellationToken ct = default) => ToDto(await provider.GetAsync(ct));

    public async Task<WorkSettingsDto> UpdateAsync(WorkSettingsDto settings, CancellationToken ct = default)
    {
        var values = new Dictionary<string, int>
        {
            [SettingKeys.RequiredWorkMinutes] = settings.RequiredWorkMinutes,
            [SettingKeys.ShortDayMinutes] = settings.ShortDayMinutes,
            [SettingKeys.HalfDayMinutes] = settings.HalfDayMinutes,
            [SettingKeys.LunchLimitMinutes] = settings.LunchLimitMinutes,
            [SettingKeys.TeaLimitMinutes] = settings.TeaLimitMinutes,
            [SettingKeys.LateAfterMinutes] = settings.LateAfterMinutes
        };

        var stored = await db.SystemSettings.Where(s => values.Keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var (key, value) in values)
        {
            var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (stored.TryGetValue(key, out var row))
            {
                if (row.Value == text)
                    continue;
                row.Value = text;
                row.UpdatedAtUtc = now;
            }
            else
            {
                db.SystemSettings.Add(new SystemSetting { Key = key, Value = text, UpdatedAtUtc = now });
            }
        }

        await db.SaveChangesAsync(ct);
        log.LogInformation("Work settings updated by {CallerEmployeeId}: {@Settings}", caller.EmployeeId, settings);
        return await GetAsync(ct);
    }

    private static WorkSettingsDto ToDto(WorkSettings s) =>
        new(s.RequiredWorkMinutes, s.ShortDayMinutes, s.HalfDayMinutes, s.LunchLimitMinutes, s.TeaLimitMinutes, s.LateAfterMinutes);
}
