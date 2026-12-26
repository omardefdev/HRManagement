namespace HR.Training.Domain.Entities;

/// <summary>
/// PLAN-80 (P-10, G-TBH-07): an item of the catalogue that is archived instead of deleted — a classroom course, an e-learning course, a
/// qualification code, a provider. An archived item stays in its list, takes no edit and is offered in no pick-list of something new; what
/// it already has (enrollments, results, certificates) stays as it is. An archive can be undone.
/// </summary>
public interface IArchivable
{
    DateTime? ArchivedAt { get; set; }

    Guid? ArchivedBy { get; set; }
}
