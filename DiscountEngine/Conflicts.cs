namespace DiscountEngine;

public sealed record RuleCandidate
{
    public IDiscountRule Rule { get; }

    public DiscountProposal Proposal { get; }

    public RuleCandidate(IDiscountRule rule, DiscountProposal proposal)
    {
        Rule = rule;
        Proposal = proposal;
    }

    public string RuleId => Rule.Descriptor.RuleId;
}

public sealed record Resolution
{
    public IReadOnlyList<RuleCandidate> Accepted { get; }

    public IReadOnlyList<RejectedRule> Rejected { get; }

    public Resolution(IEnumerable<RuleCandidate> accepted, IEnumerable<RejectedRule> rejected)
    {
        if (accepted is null)
        {
            throw new ArgumentNullException(nameof(accepted));
        }

        if (rejected is null)
        {
            throw new ArgumentNullException(nameof(rejected));
        }

        Accepted = Array.AsReadOnly(accepted.ToArray());
        Rejected = Array.AsReadOnly(rejected.ToArray());
    }
}

public interface IConflictResolver
{
    Resolution Resolve(IReadOnlyList<RuleCandidate> candidates, RuleSnapshot snapshot);
}

/// <summary>
/// The default policy: higher priority is resolved first, then RuleId in ordinal order.
/// A rule is accepted only if its exclusive group is free and it conflicts with no accepted rule.
/// </summary>
public sealed class DefaultConflictResolver : IConflictResolver
{
    public Resolution Resolve(IReadOnlyList<RuleCandidate> candidates, RuleSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(snapshot);

        var descriptorById = new Dictionary<string, RuleDescriptor>(StringComparer.Ordinal);
        foreach (var descriptor in snapshot.Rules)
        {
            descriptorById[descriptor.RuleId] = descriptor;
        }

        var ordered = new List<RuleCandidate>(candidates.Count);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var candidate in candidates)
        {
            if (candidate is null || candidate.Rule is null)
            {
                throw new RuleContractException("A conflict candidate is incomplete.");
            }

            var ruleId = candidate.Rule.Descriptor.RuleId;
            if (!descriptorById.ContainsKey(ruleId))
            {
                throw new RuleContractException(
                    $"Candidate rule '{ruleId}' is not part of the snapshot.");
            }

            if (!seenIds.Add(ruleId))
            {
                throw new RuleContractException($"Candidate rule '{ruleId}' appears more than once.");
            }

            ordered.Add(candidate);
        }

        ordered.Sort((left, right) =>
        {
            var leftDescriptor = descriptorById[left.RuleId];
            var rightDescriptor = descriptorById[right.RuleId];
            var byPriority = rightDescriptor.Priority.CompareTo(leftDescriptor.Priority);
            return byPriority != 0
                ? byPriority
                : string.CompareOrdinal(leftDescriptor.RuleId, rightDescriptor.RuleId);
        });

        var accepted = new List<RuleCandidate>();
        var rejected = new List<RejectedRule>();

        foreach (var candidate in ordered)
        {
            var descriptor = descriptorById[candidate.RuleId];
            string? reason = null;

            if (descriptor.ExclusiveGroup is not null)
            {
                foreach (var acceptedCandidate in accepted)
                {
                    var acceptedDescriptor = descriptorById[acceptedCandidate.RuleId];
                    if (string.Equals(
                            acceptedDescriptor.ExclusiveGroup,
                            descriptor.ExclusiveGroup,
                            StringComparison.Ordinal))
                    {
                        reason = RejectionReasons.ExclusiveGroupOccupied;
                        break;
                    }
                }
            }

            if (reason is null)
            {
                foreach (var acceptedCandidate in accepted)
                {
                    var acceptedDescriptor = descriptorById[acceptedCandidate.RuleId];
                    var conflicts = acceptedDescriptor.ConflictsWith.Contains(
                                        descriptor.RuleId,
                                        StringComparer.Ordinal) ||
                                    descriptor.ConflictsWith.Contains(
                                        acceptedDescriptor.RuleId,
                                        StringComparer.Ordinal);

                    if (conflicts)
                    {
                        reason = RejectionReasons.ConflictsWith(acceptedDescriptor.RuleId);
                        break;
                    }
                }
            }

            if (reason is null)
            {
                accepted.Add(candidate);
            }
            else
            {
                rejected.Add(new RejectedRule(descriptor.RuleId, reason));
            }
        }

        return new Resolution(accepted, rejected);
    }
}
