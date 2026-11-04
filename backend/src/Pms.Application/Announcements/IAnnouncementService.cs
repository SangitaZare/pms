namespace Pms.Application.Announcements;

public interface IAnnouncementService
{
    /// <summary>Current announcements, pinned first and then newest first. HR and Admin can also ask for expired ones.</summary>
    Task<IReadOnlyList<AnnouncementDto>> GetAsync(AnnouncementQuery query, CancellationToken ct = default);

    /// <summary>Posts an announcement and tells everyone else.</summary>
    Task<AnnouncementDto> CreateAsync(SaveAnnouncementRequest request, CancellationToken ct = default);

    /// <summary>Changes an announcement. People are not notified again.</summary>
    Task<AnnouncementDto> UpdateAsync(int id, SaveAnnouncementRequest request, CancellationToken ct = default);

    Task DeleteAsync(int id, CancellationToken ct = default);
}
