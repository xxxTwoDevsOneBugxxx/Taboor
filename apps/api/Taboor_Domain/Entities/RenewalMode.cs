namespace Taboor_Domain.Entities;

/// <summary>
/// Controls how commercial terms are handled during manual subscription renewal.
/// </summary>
public enum RenewalMode
{
    /// <summary>
    /// Retain the subscription's previously agreed price, currency, billing cycle, and resource limits.
    /// </summary>
    KeepExistingTerms = 1,

    /// <summary>
    /// Capture the plan's current active pricing option and resource limits, preserving prior terms in history.
    /// </summary>
    ApplyCurrentPlanTerms = 2
}
