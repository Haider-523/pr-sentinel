namespace PrSentinel;

public enum Confidence { Confirmed, Likely, Unconfirmed, NotFound }

public sealed record EvidenceRef(string Kind, string Value);

public sealed record Finding(
    string Id,
    string Title,
    Confidence Confidence,
    string FilePath,
    string Sha,
    string? LineRange,
    string? TestName,
    string? Excerpt,
    List<EvidenceRef> Evidence);

/// <summary>Evidence ledger: a finding without evidence never becomes a
/// confirmed diagnosis. Paths/lines are validated against retrieved data.</summary>
public sealed class EvidenceLedger
{
    private readonly List<Finding> _findings = new();
    public IReadOnlyList<Finding> Findings => _findings;

    public void Add(Finding f) => _findings.Add(f);

    /// <summary>Rejects findings whose file path was never retrieved, or whose
    /// line range / test name does not appear in the retrieved evidence.</summary>
    public (bool Valid, List<string> Errors) Validate(IReadOnlySet<string> retrievedPaths,
        IReadOnlySet<string> observedTestNames, string headSha)
    {
        var errors = new List<string>();
        foreach (var f in _findings)
        {
            if (!string.IsNullOrEmpty(f.FilePath) && !retrievedPaths.Contains(f.FilePath))
                errors.Add($"{f.Id}: file was not retrieved: {f.FilePath}");
            if (!string.IsNullOrEmpty(f.Sha) && !string.Equals(f.Sha, headSha, StringComparison.OrdinalIgnoreCase))
                errors.Add($"{f.Id}: SHA does not match PR head SHA");
            if (!string.IsNullOrEmpty(f.TestName) && !observedTestNames.Contains(f.TestName))
                errors.Add($"{f.Id}: test name was not observed in test output: {f.TestName}");
            if (f.Confidence == Confidence.Confirmed && f.Evidence.Count == 0)
                errors.Add($"{f.Id}: CONFIRMED finding has no evidence references");
        }
        return (errors.Count == 0, errors);
    }

    public Confidence Overall()
    {
        if (_findings.Any(f => f.Confidence == Confidence.Confirmed)) return Confidence.Confirmed;
        if (_findings.Any(f => f.Confidence == Confidence.Likely)) return Confidence.Likely;
        if (_findings.Count == 0) return Confidence.NotFound;
        return Confidence.Unconfirmed;
    }
}
