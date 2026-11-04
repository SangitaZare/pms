namespace Pms.Application.Announcements;

/// <summary>Take is how many to return (newest first, pinned first). IncludeExpired is honoured for HR and Admin only; an Employee always gets current ones.</summary>
public record AnnouncementQuery(int Take = 50, bool IncludeExpired = false);

/// <summary>ExpiresOn is the last day it is shown (IST); leave it empty to show it until it is deleted.</summary>
public record SaveAnnouncementRequest(string Title, string Body, bool IsPinned, DateOnly? ExpiresOn);

public record AnnouncementDto(
    int Id,
    string Title,
    string Body,
    bool IsPinned,
    DateOnly? ExpiresOn,
    bool IsExpired,
    string CreatedBy,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);
