using System.Collections.Concurrent;
using HRManagement.ServiceDefaults.Input;

namespace HRManagement.TestSupport;

/// <summary>
/// PLAN-85 (P-6): the source of picked values a test answers by hand. A value it was not told about names nothing (<c>Missing</c>), as an
/// unknown one does; <see cref="AcceptAll"/> is for a test whose subject is not the picked value.
/// </summary>
public sealed class FakePickedValues : IPickedValueSource
{
    private readonly ConcurrentDictionary<string, PickedAnswer> _answers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What was asked, in order.</summary>
    public List<PickedQuestion> Asked { get; } = [];

    public bool AcceptAll { get; set; }

    /// <summary>An answer that hangs on more than the value: the employee a unit must be of. Null leaves it to the answers by hand.</summary>
    public Func<PickedQuestion, PickedAnswer?>? Rule { get; set; }

    /// <summary>The source is down.</summary>
    public Exception? Failure { get; set; }

    /// <summary>The source never answers.</summary>
    public bool Silent { get; set; }

    public FakePickedValues Accept(params object[] values)
    {
        foreach (var value in values)
            Answer(value, PickedVerdict.Accepted);
        return this;
    }

    public FakePickedValues Answer(object value, PickedVerdict verdict) => Answer(value, new PickedAnswer(verdict));

    public FakePickedValues Answer(object value, PickedAnswer answer)
    {
        _answers[value.ToString()!] = answer;
        return this;
    }

    public async Task<IReadOnlyDictionary<PickedQuestion, PickedAnswer>> AskAsync(
        IReadOnlyCollection<PickedQuestion> questions, CancellationToken ct = default)
    {
        lock (Asked)
            Asked.AddRange(questions);
        if (Failure is not null)
            throw Failure;
        if (Silent)
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        return questions
            .Select(q => (Question: q, Answer: Rule?.Invoke(q) ?? (AcceptAll ? PickedAnswer.Accepted : _answers.GetValueOrDefault(q.Value, PickedAnswer.Missing))))
            .Where(a => a.Answer.Verdict != PickedVerdict.Unavailable)
            .ToDictionary(a => a.Question, a => a.Answer);
    }
}
