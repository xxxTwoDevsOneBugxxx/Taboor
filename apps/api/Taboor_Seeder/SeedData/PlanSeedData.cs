using Taboor_Domain.Entities;

namespace Taboor_Seeder.SeedData;

public static class PlanSeedData
{
    public record PlanDefinition(
        string Name,
        string Description,
        decimal MonthlyPrice,
        decimal YearlyPrice,
        string Currency,
        PlanResourceLimits Limits);

    public static IReadOnlyList<PlanDefinition> Plans => new List<PlanDefinition>
    {
        new(
            Name: "Starter",
            Description: "باقة البداية للعيادات الفردية وصالونات الحلاقة والورش المستقلة.",
            MonthlyPrice: 199.00m,
            YearlyPrice: 1990.00m,
            Currency: "EGP",
            Limits: new PlanResourceLimits(
                MaxBranches: 1,
                MaxStaff: 5,
                MaxStaffPerBranch: 5,
                MaxServices: 5,
                MaxServicesPerBranch: 5,
                MaxCounters: 2,
                MaxCountersPerBranch: 2,
                MaxMonthlyTickets: 500,
                MaxMonthlyAppointments: 200)
        ),
        new(
            Name: "Pro",
            Description: "باقة المحترفين للمراكز الطبية التخصصية، ومراكز التجميل وصيانة السيارات.",
            MonthlyPrice: 499.00m,
            YearlyPrice: 4990.00m,
            Currency: "EGP",
            Limits: new PlanResourceLimits(
                MaxBranches: 3,
                MaxStaff: 15,
                MaxStaffPerBranch: 15,
                MaxServices: 15,
                MaxServicesPerBranch: 15,
                MaxCounters: 6,
                MaxCountersPerBranch: 6,
                MaxMonthlyTickets: 2500,
                MaxMonthlyAppointments: 1000)
        ),
        new(
            Name: "Enterprise",
            Description: "باقة المؤسسات والشركات الكبرى، سلاسل المستشفيات ومعامل التحاليل ومراكز الخدمة.",
            MonthlyPrice: 1499.00m,
            YearlyPrice: 14990.00m,
            Currency: "EGP",
            Limits: new PlanResourceLimits(
                MaxBranches: 10,
                MaxStaff: 50,
                MaxStaffPerBranch: 50,
                MaxServices: 50,
                MaxServicesPerBranch: 50,
                MaxCounters: 20,
                MaxCountersPerBranch: 20,
                MaxMonthlyTickets: null,
                MaxMonthlyAppointments: null)
        )
    };
}
