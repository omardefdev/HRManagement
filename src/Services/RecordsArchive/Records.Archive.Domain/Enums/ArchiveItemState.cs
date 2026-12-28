using System.ComponentModel.DataAnnotations;

namespace Records.Archive.Domain.Enums;

/// <summary>
/// PLAN-81 (P-12): what an item is now, as the list, its filter, the item's page and the export say it. It is computed
/// (<c>ArchiveItemSearch.StateOf</c>), never stored; of two that hold, the first below wins.
/// </summary>
public enum ArchiveItemState
{
    [Display(Name = "مُتلف")]
    Disposed,

    [Display(Name = "حجز قانوني")]
    OnLegalHold,

    [Display(Name = "طلب إتلاف")]
    DisposalRequested,

    [Display(Name = "معار")]
    OnLoan,

    [Display(Name = "محفوظ")]
    Kept
}
