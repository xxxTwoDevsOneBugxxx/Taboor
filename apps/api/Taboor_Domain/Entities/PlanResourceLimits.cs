namespace Taboor_Domain.Entities;

/// <summary>
/// Strongly typed representation of the nine resource limits for a plan or subscription snapshot.
/// Semantics: null = unlimited, 0 = not permitted, positive integer = finite maximum.
/// </summary>
public record PlanResourceLimits(
    int? MaxBranches,
    int? MaxStaff,
    int? MaxStaffPerBranch,
    int? MaxServices,
    int? MaxServicesPerBranch,
    int? MaxCounters,
    int? MaxCountersPerBranch,
    int? MaxMonthlyTickets,
    int? MaxMonthlyAppointments)
{
    public static PlanResourceLimits UnlimitedAll() =>
        new(null, null, null, null, null, null, null, null, null);

    public bool HasAnyNegativeLimit() =>
        MaxBranches < 0 ||
        MaxStaff < 0 ||
        MaxStaffPerBranch < 0 ||
        MaxServices < 0 ||
        MaxServicesPerBranch < 0 ||
        MaxCounters < 0 ||
        MaxCountersPerBranch < 0 ||
        MaxMonthlyTickets < 0 ||
        MaxMonthlyAppointments < 0;
}
