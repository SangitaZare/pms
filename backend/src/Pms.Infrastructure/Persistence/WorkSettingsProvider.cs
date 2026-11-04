using Microsoft.EntityFrameworkCore;
using Pms.Application.Common;
using Pms.Domain.Rules;

namespace Pms.Infrastructure.Persistence;

public class WorkSettingsProvider(PmsDbContext db) : IWorkSettingsProvider
{
    public async Task<WorkSettings> GetAsync(CancellationToken ct = default)
    {
        var stored = await db.SystemSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        var d = WorkSettings.Default;

        // A missing or unreadable value falls back to the spec default rather than breaking attendance.
        int Read(string key, int fallback) =>
            stored.TryGetValue(key, out var raw) && int.TryParse(raw, out var value) && value > 0 ? value : fallback;

        return new WorkSettings(
            Read(SettingKeys.RequiredWorkMinutes, d.RequiredWorkMinutes),
            Read(SettingKeys.ShortDayMinutes, d.ShortDayMinutes),
            Read(SettingKeys.HalfDayMinutes, d.HalfDayMinutes),
            Read(SettingKeys.LunchLimitMinutes, d.LunchLimitMinutes),
            Read(SettingKeys.TeaLimitMinutes, d.TeaLimitMinutes),
            Read(SettingKeys.LateAfterMinutes, d.LateAfterMinutes));
    }
}
