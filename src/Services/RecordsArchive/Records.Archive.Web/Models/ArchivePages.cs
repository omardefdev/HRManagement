using HRManagement.SharedKernel.Entities;
using HRManagement.SharedKernel.ViewModels;
using Records.Archive.Domain.Entities;
using Records.Archive.Domain.Enums;
using Records.Archive.Infrastructure.Services;

namespace Records.Archive.Web.Models;

// PLAN-81 (P-12): what the archive's pages show.

/// <summary>The item list: the filters as asked, and one page of what they found.</summary>
public sealed record ArchiveItemListPage(ArchiveItemFilter Filter, PaginatedList<ArchiveItemRow> Items);

/// <summary>«ملف الموظف الأرشيفي»: an employee's items, newest first, and how many each class holds. No employee: the page asks for one.</summary>
public sealed record ArchiveEmployeeFilePage(Guid? EmployeeId, PaginatedList<ArchiveItemRow> Items, IReadOnlyList<ArchiveClassCount> Classes);

public sealed record ArchiveClassCount(string? ClassNameAr, int Count);

/// <summary>«تصدير الجرد»: a page of the user's jobs, and what each was asked for.</summary>
public sealed record ArchiveExportListPage(PaginatedList<ExportJob> Jobs, IReadOnlyDictionary<Guid, ArchiveItemFilter> Filters);

/// <summary>All an item holds.</summary>
public sealed record ArchiveItemPage(
    ArchiveItem Item, ArchiveItemState State, string? UnitNameAr, IReadOnlyList<ArchiveChecklist> Checklist, IReadOnlyList<DisposalRecord> Disposals,
    IReadOnlyList<ArchiveEmployeeLinkRequest> LinkRequests);

/// <summary>An item that needs its employee named (P-13), and whether somebody has already asked.</summary>
public sealed record ArchiveUnlinkedRow(Guid Id, string ReferenceNumber, string Title, string? SourceType, DateTime CreatedAt, bool IsAsked);
