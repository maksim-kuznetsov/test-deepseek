namespace DiscountEngine;

public sealed class DefaultDiscountEngine : IDiscountEngine
{
    private readonly RuleRegistry _registry;
    private readonly IConflictResolver _conflictResolver;

    public DefaultDiscountEngine() : this(new RuleRegistry(), new DefaultConflictResolver())
    {
    }

    public DefaultDiscountEngine(IConflictResolver conflictResolver) : this(new RuleRegistry(), conflictResolver)
    {
    }

    public DefaultDiscountEngine(RuleRegistry registry, IConflictResolver? conflictResolver = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _conflictResolver = conflictResolver ?? new DefaultConflictResolver();
    }

    public CalculationResult Calculate(Cart cart, RuleSnapshot snapshot, DateTime asOf)
    {
        if (cart is null)
        {
            throw new ValidationException("Cart is required.");
        }

        if (snapshot is null)
        {
            throw new ValidationException("Rule snapshot is required.");
        }

        var currency = cart.Currency;
        if (currency is null)
        {
            throw new ValidationException("Cart currency is required.");
        }

        var now = UtcDateTime.Normalize(asOf);
        var lines = ValidateCart(cart, currency);
        var lineById = lines.ToDictionary(line => line.LineId, StringComparer.Ordinal);
        var initialPricing = CreatePricingState(lines);

        var appliedCodes = NormalizePromoCodes(cart.AppliedPromoCodes);
        var appliedCodeSet = new HashSet<string>(appliedCodes, StringComparer.OrdinalIgnoreCase);
        var knownCodeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var descriptor in snapshot.Rules)
        {
            if (descriptor.PromoCode is not null)
            {
                knownCodeSet.Add(descriptor.PromoCode);
            }
        }

        var diagnostics = new List<Diagnostic>();
        foreach (var code in appliedCodes)
        {
            if (!knownCodeSet.Contains(code))
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticCodes.UnknownPromoCode,
                    null,
                    null,
                    $"Promo code '{code}' is not defined by rule set version {snapshot.Version}."));
            }
        }

        var descriptorById = new Dictionary<string, RuleDescriptor>(StringComparer.Ordinal);
        foreach (var descriptor in snapshot.Rules)
        {
            descriptorById[descriptor.RuleId] = descriptor;
        }

        var rejections = new Dictionary<string, string>(StringComparer.Ordinal);
        var orderedRules = new List<(RuleDescriptor Descriptor, IDiscountRule Rule)>();

        foreach (var descriptor in snapshot.Rules.OrderBy(
                     descriptor => descriptor.RuleId,
                     StringComparer.Ordinal))
        {
            if (!_registry.TryGetFactory(descriptor.TypeKey, out _))
            {
                Reject(
                    rejections,
                    diagnostics,
                    descriptor.RuleId,
                    RejectionReasons.UnknownRuleType,
                    DiagnosticCodes.UnknownRuleType,
                    $"Rule '{descriptor.RuleId}' has unknown type '{descriptor.TypeKey}'.");
                continue;
            }

            orderedRules.Add((descriptor, _registry.CreateRule(descriptor)));
        }

        var candidates = new List<RuleCandidate>();

        foreach (var entry in orderedRules)
        {
            var descriptor = entry.Descriptor;
            var ruleId = descriptor.RuleId;

            if (!descriptor.Enabled)
            {
                Reject(rejections, diagnostics, ruleId, RejectionReasons.Disabled, DiagnosticCodes.Disabled,
                    $"Rule '{ruleId}' is disabled.");
                continue;
            }

            if (descriptor.ValidFrom.HasValue && now < descriptor.ValidFrom.Value)
            {
                Reject(rejections, diagnostics, ruleId, RejectionReasons.NotYetValid, DiagnosticCodes.NotYetValid,
                    $"Rule '{ruleId}' is not valid yet.");
                continue;
            }

            if (descriptor.ValidTo.HasValue && now >= descriptor.ValidTo.Value)
            {
                Reject(rejections, diagnostics, ruleId, RejectionReasons.Expired, DiagnosticCodes.Expired,
                    $"Rule '{ruleId}' has expired.");
                continue;
            }

            var requiredCurrency = descriptor.Config.RequiredCurrency;
            if (requiredCurrency is not null && !requiredCurrency.Equals(currency))
            {
                Reject(rejections, diagnostics, ruleId, RejectionReasons.CurrencyMismatch,
                    DiagnosticCodes.CurrencyMismatch,
                    $"Rule '{ruleId}' requires currency '{requiredCurrency.Code}'.");
                continue;
            }

            if (descriptor.PromoCode is not null && !appliedCodeSet.Contains(descriptor.PromoCode))
            {
                Reject(rejections, diagnostics, ruleId, RejectionReasons.PromoCodeNotApplied,
                    DiagnosticCodes.PromoCodeNotApplied,
                    $"Rule '{ruleId}' requires promo code '{descriptor.PromoCode}'.");
                continue;
            }

            var context = new DiscountContext(cart, now, initialPricing);
            var proposal = entry.Rule.Propose(context);
            if (proposal is null)
            {
                throw new RuleContractException($"Rule '{ruleId}' returned a null proposal.");
            }

            ValidateProposal(proposal, ruleId, lineById);

            if (GetRoundedRequest(proposal, currency) <= 0m)
            {
                Reject(rejections, diagnostics, ruleId, RejectionReasons.NotApplicable,
                    DiagnosticCodes.NotApplicable,
                    $"Rule '{ruleId}' produced no discount of at least one minor unit.");
                continue;
            }

            candidates.Add(new RuleCandidate(entry.Rule, proposal));
        }

        candidates.Sort((left, right) => CompareRules(left.RuleId, right.RuleId, descriptorById));

        var resolution = _conflictResolver.Resolve(candidates, snapshot);
        if (resolution is null)
        {
            throw new RuleContractException("The conflict resolver returned a null resolution.");
        }

        var acceptedCandidates = ApplyResolution(
            resolution,
            candidates,
            rejections,
            descriptorById);

        var appliedResults = new List<AppliedRuleResult>();

        foreach (var candidate in acceptedCandidates)
        {
            var ruleId = candidate.RuleId;
            var descriptor = descriptorById[ruleId];
            var currentPricing = CreatePricingState(lines);
            var context = new DiscountContext(cart, now, currentPricing);
            var proposal = candidate.Rule.Propose(context);

            if (proposal is null)
            {
                throw new RuleContractException($"Rule '{ruleId}' returned a null proposal.");
            }

            ValidateProposal(proposal, descriptor.RuleId, lineById);
            var outcome = ComputeApplication(proposal, currency, lineById);

            if (outcome.Applied <= 0m)
            {
                rejections[ruleId] = RejectionReasons.ZeroAppliedDiscount;
                diagnostics.Add(new Diagnostic(
                    DiagnosticCodes.ZeroAppliedDiscount,
                    ruleId,
                    null,
                    $"Rule '{ruleId}' produced no discount in the current pricing state."));
                continue;
            }

            var order = appliedResults.Count + 1;
            appliedResults.Add(new AppliedRuleResult(
                ruleId,
                order,
                outcome.Requested,
                outcome.Applied,
                outcome.Allocations));

            foreach (var allocation in outcome.Allocations)
            {
                var line = lineById[allocation.LineId];
                line.Remaining -= allocation.Amount;
                line.Allocations.Add(new LineAllocation(ruleId, allocation.Amount));
            }

            if (outcome.Capped)
            {
                diagnostics.Add(new Diagnostic(
                    DiagnosticCodes.Capped,
                    ruleId,
                    null,
                    $"Rule '{ruleId}' was capped by the available line balances."));
            }
        }

        var lineResults = new LineResult[lines.Count];
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var gross = currency.Round(line.Gross);
            var net = currency.Round(line.Remaining);
            var discount = currency.Round(gross - net);
            lineResults[index] = new LineResult(
                line.LineId,
                gross,
                discount,
                net,
                Array.AsReadOnly(line.Allocations.ToArray()));
        }

        var grossTotal = currency.Round(lineResults.Sum(line => line.Gross));
        var discountTotal = currency.Round(lineResults.Sum(line => line.Discount));
        var payableTotal = currency.Round(grossTotal - discountTotal);

        var appliedIds = new HashSet<string>(
            appliedResults.Select(result => result.RuleId),
            StringComparer.Ordinal);

        var rejectedRules = rejections
            .Where(pair => !appliedIds.Contains(pair.Key))
            .Select(pair => new RejectedRule(pair.Key, pair.Value))
            .OrderByDescending(rejection => descriptorById[rejection.RuleId].Priority)
            .ThenBy(rejection => rejection.RuleId, StringComparer.Ordinal)
            .ToArray();

        SortDiagnostics(diagnostics);

        return new CalculationResult(
            currency,
            Array.AsReadOnly(lineResults),
            Array.AsReadOnly(appliedResults.ToArray()),
            Array.AsReadOnly(rejectedRules),
            Array.AsReadOnly(diagnostics.ToArray()),
            grossTotal,
            discountTotal,
            payableTotal,
            snapshot.Version,
            now);
    }

    private List<RuleCandidate> ApplyResolution(
        Resolution resolution,
        IReadOnlyList<RuleCandidate> candidates,
        Dictionary<string, string> rejections,
        IReadOnlyDictionary<string, RuleDescriptor> descriptorById)
    {
        var candidateById = candidates.ToDictionary(candidate => candidate.RuleId, StringComparer.Ordinal);
        var acceptedIds = new HashSet<string>(StringComparer.Ordinal);
        var rejectedIds = new HashSet<string>(StringComparer.Ordinal);
        var accepted = new List<RuleCandidate>();

        foreach (var acceptedCandidate in resolution.Accepted)
        {
            if (acceptedCandidate is null || acceptedCandidate.Rule is null)
            {
                throw new RuleContractException("The conflict resolver returned an incomplete candidate.");
            }

            var ruleId = acceptedCandidate.RuleId;
            if (!candidateById.TryGetValue(ruleId, out var originalCandidate))
            {
                throw new RuleContractException(
                    $"The conflict resolver accepted unknown candidate '{ruleId}'.");
            }

            if (!acceptedIds.Add(ruleId))
            {
                throw new RuleContractException(
                    $"The conflict resolver accepted candidate '{ruleId}' more than once.");
            }

            accepted.Add(originalCandidate);
        }

        foreach (var rejected in resolution.Rejected)
        {
            if (rejected is null)
            {
                throw new RuleContractException("The conflict resolver returned a null rejection.");
            }

            var ruleId = rejected.RuleId;
            if (string.IsNullOrWhiteSpace(ruleId) || !candidateById.ContainsKey(ruleId))
            {
                throw new RuleContractException(
                    "The conflict resolver rejected a rule that is not a candidate.");
            }

            if (acceptedIds.Contains(ruleId))
            {
                throw new RuleContractException(
                    $"The conflict resolver both accepted and rejected rule '{ruleId}'.");
            }

            if (string.IsNullOrWhiteSpace(rejected.ReasonCode))
            {
                throw new RuleContractException(
                    $"The conflict resolver did not provide a reason for rejecting rule '{ruleId}'.");
            }

            if (!rejectedIds.Add(ruleId))
            {
                throw new RuleContractException(
                    $"The conflict resolver rejected rule '{ruleId}' more than once.");
            }

            rejections[ruleId] = rejected.ReasonCode;
        }

        foreach (var ruleId in candidateById.Keys)
        {
            if (!acceptedIds.Contains(ruleId) && !rejectedIds.Contains(ruleId))
            {
                rejections[ruleId] = RejectionReasons.NotSelected;
            }
        }

        accepted.Sort((left, right) => CompareRules(left.RuleId, right.RuleId, descriptorById));
        return accepted;
    }

    private static void Reject(
        IDictionary<string, string> rejections,
        ICollection<Diagnostic> diagnostics,
        string ruleId,
        string reasonCode,
        string diagnosticCode,
        string message)
    {
        rejections[ruleId] = reasonCode;
        diagnostics.Add(new Diagnostic(diagnosticCode, ruleId, null, message));
    }

    private static List<EngineLine> ValidateCart(Cart cart, Currency currency)
    {
        var items = cart.Items;
        if (items is null)
        {
            throw new ValidationException("Cart items are required.");
        }

        var seenLineIds = new HashSet<string>(StringComparer.Ordinal);
        var lines = new List<EngineLine>(items.Count);

        foreach (var item in items)
        {
            if (item is null)
            {
                throw new ValidationException("A cart item cannot be null.");
            }

            if (item.LineId is null)
            {
                throw new ValidationException("Every cart item must have a LineId.");
            }

            if (!seenLineIds.Add(item.LineId))
            {
                throw new ValidationException($"Duplicate LineId '{item.LineId}'.");
            }

            if (item.Quantity <= 0)
            {
                throw new ValidationException(
                    $"Line '{item.LineId}' must have a positive quantity.");
            }

            if (item.UnitPrice < 0m)
            {
                throw new ValidationException(
                    $"Line '{item.LineId}' cannot have a negative unit price.");
            }

            if (!currency.IsAligned(item.UnitPrice))
            {
                throw new ValidationException(
                    $"Line '{item.LineId}' unit price must be a multiple of the currency minor unit.");
            }

            decimal gross;
            try
            {
                gross = item.UnitPrice * item.Quantity;
            }
            catch (OverflowException)
            {
                throw new ValidationException(
                    $"Line '{item.LineId}' gross amount is outside the supported range.");
            }

            lines.Add(new EngineLine(item, gross));
        }

        lines.Sort((left, right) => string.CompareOrdinal(left.LineId, right.LineId));
        return lines;
    }

    private static PricingState CreatePricingState(IReadOnlyList<EngineLine> lines)
    {
        var pricingLines = new PricingLine[lines.Count];

        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            pricingLines[index] = new PricingLine(
                line.LineId,
                line.ProductId,
                line.CategoryId,
                line.UnitPrice,
                line.Quantity,
                line.Gross,
                line.Remaining);
        }

        return new PricingState(pricingLines);
    }

    private static List<string> NormalizePromoCodes(IReadOnlyList<string>? codes)
    {
        var normalized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (codes is not null)
        {
            foreach (var code in codes)
            {
                if (string.IsNullOrWhiteSpace(code))
                {
                    continue;
                }

                normalized.Add(code.Trim().ToUpperInvariant());
            }
        }

        return normalized
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToList();
    }

    private static void ValidateProposal(
        DiscountProposal proposal,
        string expectedRuleId,
        IReadOnlyDictionary<string, EngineLine> lineById)
    {
        if (proposal.Allocations is null)
        {
            throw new RuleContractException(
                $"Rule '{expectedRuleId}' returned a proposal without allocations.");
        }

        if (!string.Equals(proposal.RuleId, expectedRuleId, StringComparison.Ordinal))
        {
            throw new RuleContractException(
                $"Rule '{expectedRuleId}' returned a proposal for rule '{proposal.RuleId}'.");
        }

        foreach (var allocation in proposal.Allocations)
        {
            if (allocation is null)
            {
                throw new RuleContractException(
                    $"Rule '{expectedRuleId}' returned a null line allocation.");
            }

            if (allocation.LineId is null || !lineById.ContainsKey(allocation.LineId))
            {
                throw new RuleContractException(
                    $"Rule '{expectedRuleId}' proposed a discount for unknown line '{allocation.LineId}'.");
            }

            if (allocation.Amount < 0m)
            {
                throw new RuleContractException(
                    $"Rule '{expectedRuleId}' proposed a negative discount for line '{allocation.LineId}'.");
            }
        }
    }

    private static decimal GetRoundedRequest(DiscountProposal proposal, Currency currency)
    {
        var total = 0m;
        foreach (var allocation in proposal.Allocations)
        {
            total += allocation.Amount;
        }

        return currency.Round(total);
    }

    private static ApplicationOutcome ComputeApplication(
        DiscountProposal proposal,
        Currency currency,
        IReadOnlyDictionary<string, EngineLine> lineById)
    {
        var rawByLine = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var rawTotal = 0m;

        foreach (var allocation in proposal.Allocations)
        {
            rawTotal += allocation.Amount;
            rawByLine.TryGetValue(allocation.LineId, out var existing);
            rawByLine[allocation.LineId] = existing + allocation.Amount;
        }

        var requested = currency.Round(rawTotal);
        var none = Array.Empty<LineDiscount>();

        if (requested <= 0m)
        {
            return new ApplicationOutcome(requested, 0m, none, false);
        }

        var requestedMinor = currency.ToMinorUnits(requested);
        var weights = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var caps = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var capSum = 0m;

        foreach (var pair in rawByLine)
        {
            if (pair.Value <= 0m)
            {
                continue;
            }

            weights[pair.Key] = pair.Value;
            var cap = currency.ToMinorUnits(lineById[pair.Key].Remaining);
            caps[pair.Key] = cap;
            capSum += cap;
        }

        if (weights.Count == 0)
        {
            return new ApplicationOutcome(requested, 0m, none, false);
        }

        var targetMinor = Math.Min(requestedMinor, capSum);
        if (targetMinor <= 0m)
        {
            return new ApplicationOutcome(requested, 0m, none, false);
        }

        var allocatedMinor = AllocateMinorUnits(targetMinor, weights, caps);
        var appliedMinor = 0m;
        var allocations = new List<LineDiscount>();

        foreach (var pair in allocatedMinor)
        {
            if (pair.Value <= 0m)
            {
                continue;
            }

            appliedMinor += pair.Value;
            allocations.Add(new LineDiscount(
                pair.Key,
                currency.FromMinorUnits(pair.Value)));
        }

        if (appliedMinor <= 0m)
        {
            return new ApplicationOutcome(requested, 0m, none, false);
        }

        allocations.Sort((left, right) => string.CompareOrdinal(left.LineId, right.LineId));

        return new ApplicationOutcome(
            requested,
            currency.FromMinorUnits(appliedMinor),
            Array.AsReadOnly(allocations.ToArray()),
            appliedMinor < requestedMinor);
    }

    private static Dictionary<string, decimal> AllocateMinorUnits(
        decimal targetUnits,
        IReadOnlyDictionary<string, decimal> weights,
        IReadOnlyDictionary<string, decimal> caps)
    {
        var result = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var active = weights
            .Where(pair => pair.Value > 0m)
            .Select(pair => new ApportionmentLine(pair.Key, pair.Value, caps[pair.Key]))
            .ToList();
        var remaining = targetUnits;

        while (remaining > 0m && active.Count > 0)
        {
            var totalWeight = active.Sum(line => line.Weight);
            if (totalWeight <= 0m)
            {
                break;
            }

            var capped = new List<ApportionmentLine>();
            foreach (var line in active)
            {
                line.Quota = remaining * line.Weight / totalWeight;
                if (line.Quota > line.Cap)
                {
                    capped.Add(line);
                }
            }

            if (capped.Count > 0)
            {
                foreach (var line in capped)
                {
                    result[line.Id] = line.Cap;
                    remaining -= line.Cap;
                    active.Remove(line);
                }

                continue;
            }

            var assigned = 0m;
            foreach (var line in active)
            {
                var floor = decimal.Truncate(line.Quota);
                result[line.Id] = floor;
                assigned += floor;
            }

            var leftover = remaining - assigned;
            if (leftover > 0m)
            {
                var order = active
                    .Where(line => result[line.Id] < line.Cap)
                    .OrderByDescending(line => line.Quota - decimal.Truncate(line.Quota))
                    .ThenBy(line => line.Id, StringComparer.Ordinal)
                    .ToList();

                foreach (var line in order)
                {
                    if (leftover <= 0m)
                    {
                        break;
                    }

                    result[line.Id] += 1m;
                    leftover -= 1m;
                }
            }

            remaining = 0m;
        }

        return result;
    }

    private static int CompareRules(
        string leftRuleId,
        string rightRuleId,
        IReadOnlyDictionary<string, RuleDescriptor> descriptorById)
    {
        var left = descriptorById[leftRuleId];
        var right = descriptorById[rightRuleId];
        var byPriority = right.Priority.CompareTo(left.Priority);
        return byPriority != 0
            ? byPriority
            : string.CompareOrdinal(left.RuleId, right.RuleId);
    }

    private static void SortDiagnostics(List<Diagnostic> diagnostics)
    {
        diagnostics.Sort((left, right) =>
        {
            var comparison = string.CompareOrdinal(left.Code, right.Code);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = CompareNullableOrdinal(left.RuleId, right.RuleId);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = CompareNullableOrdinal(left.LineId, right.LineId);
            if (comparison != 0)
            {
                return comparison;
            }

            return string.CompareOrdinal(left.Message, right.Message);
        });
    }

    private static int CompareNullableOrdinal(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        if (left is null)
        {
            return -1;
        }

        if (right is null)
        {
            return 1;
        }

        return string.CompareOrdinal(left, right);
    }

    private readonly record struct ApplicationOutcome(
        decimal Requested,
        decimal Applied,
        IReadOnlyList<LineDiscount> Allocations,
        bool Capped);

    private sealed class EngineLine
    {
        public EngineLine(CartItem item, decimal gross)
        {
            LineId = item.LineId;
            ProductId = item.ProductId;
            CategoryId = item.CategoryId;
            UnitPrice = item.UnitPrice;
            Quantity = item.Quantity;
            Gross = gross;
            Remaining = gross;
        }

        public string LineId { get; }

        public string ProductId { get; }

        public string CategoryId { get; }

        public decimal UnitPrice { get; }

        public int Quantity { get; }

        public decimal Gross { get; }

        public decimal Remaining { get; set; }

        public List<LineAllocation> Allocations { get; } = new();
    }

    private sealed class ApportionmentLine
    {
        public ApportionmentLine(string id, decimal weight, decimal cap)
        {
            Id = id;
            Weight = weight;
            Cap = cap;
        }

        public string Id { get; }

        public decimal Weight { get; }

        public decimal Cap { get; }

        public decimal Quota { get; set; }
    }
}
